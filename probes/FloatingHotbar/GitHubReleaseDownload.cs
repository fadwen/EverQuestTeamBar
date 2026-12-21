using System.Net;
using System.Net.Http;
using System.Text;

namespace TeamBar;

internal sealed class UpdateCacheAccessException(string operation, Exception cause)
    : IOException($"Windows could not {operation} because access was denied or the file is in use.", cause);

internal sealed partial class GitHubReleaseNotices
{
    internal async Task<string> Stage(GitHubReleaseNotice notice, string cacheDirectory, CancellationToken cancellationToken = default)
    {
        ValidateInstaller(notice);
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(TimeSpan.FromMinutes(10));
        var token = deadline.Token;
        string directory = Path.Combine(Path.GetFullPath(cacheDirectory), "github");
        // Setup from an earlier release can still be open or locked by Windows.
        string destination = Path.Combine(directory, notice.InstallerName);
        bool cached = await Task.Run(() => CacheAccess("check the installer cache", () =>
        {
            RequireOrdinaryPath(destination);
            Directory.CreateDirectory(directory);
            return File.Exists(destination) && CacheMatches(destination, notice);
        }, token), token).ConfigureAwait(false);
        if (cached)
            return destination;

        string partial = Path.Combine(directory, Guid.NewGuid().ToString("N") + ".partial");
        bool created = false;
        try
        {
            using var response = await DownloadResponse(notice.DownloadUri, token).ConfigureAwait(false);
            await using (var output = await CacheAccess("create the temporary download", () =>
            {
                RequireOrdinaryPath(partial);
                return new FileStream(partial, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, useAsync: true);
            }, token).ConfigureAwait(false))
            {
                created = true;
                try { await ReleaseInstallerFile.WriteVerified(response.Content, output, notice.Bytes, notice.Sha256, token).ConfigureAwait(false); }
                catch (Exception error) when (AccessBlocked(error)) { throw new UpdateCacheAccessException("write the temporary download", error); }
            }
            await CacheAccess("mark the download with its Windows security zone", () =>
            {
                RequireOrdinaryPath(partial);
                MarkInternetDownload(partial);
                return true;
            }, token).ConfigureAwait(false);
            await CacheAccess("save the verified installer", () =>
            {
                RequireOrdinaryPath(partial);
                RequireOrdinaryPath(destination);
                File.Move(partial, destination, overwrite: true);
                return true;
            }, token).ConfigureAwait(false);
            created = false;
            RemoveOldInstallers(directory, notice);
            return destination;
        }
        finally { if (created) TryRemove(partial); }
    }

    // Retry only the local file operation. Never repeat the HTTP request or launch Setup twice.
    private static async Task<T> CacheAccess<T>(string operation, Func<T> access, CancellationToken token)
    {
        for (int attempt = 0; ; attempt++)
        {
            token.ThrowIfCancellationRequested();
            try { return access(); }
            catch (Exception error) when (AccessBlocked(error))
            {
                if (attempt == 3) throw new UpdateCacheAccessException(operation, error);
                await Task.Delay(150 << attempt, token).ConfigureAwait(false);
            }
        }
    }

    private static bool AccessBlocked(Exception error) => error is UnauthorizedAccessException ||
        error is IOException { HResult: unchecked((int)0x80070020) or unchecked((int)0x80070021) }; // Sharing or lock violation.

    private static void TryRemove(string path)
    {
        // A locked file must never hide the original failure or prevent a later update.
        try { RequireOrdinaryPath(path); File.Delete(path); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
    }

    private static void RemoveOldInstallers(string directory, GitHubReleaseNotice notice)
    {
        TryRemove(Path.Combine(directory, "TeamBar-Setup.exe")); // Shared filename through beta 41.
        const string prefix = "TeamBar-", suffix = "-win-x64-Setup.exe";
        var current = ReleaseUpdateVersion.Parse(notice.Version);
        try
        {
            foreach (string path in Directory.EnumerateFiles(directory, prefix + "*" + suffix))
            {
                string name = Path.GetFileName(path);
                if (!name.StartsWith(prefix, StringComparison.Ordinal) || !name.EndsWith(suffix, StringComparison.Ordinal)) continue;
                string version = name[prefix.Length..^suffix.Length];
                if (version.Length > 80 || !NumberedBeta.IsMatch(version)) continue;
                try { if (ReleaseUpdateVersion.Parse(version).CompareTo(current) < 0) TryRemove(path); }
                catch (InvalidDataException) { }
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
    }

    internal Task<FileStream> OpenForLaunch(string path, GitHubReleaseNotice notice, CancellationToken token) =>
        Task.Run(() => CacheAccess("verify the saved installer", () => OpenVerifiedInstaller(path, notice), token), token);

    internal FileStream OpenVerifiedInstaller(string path, GitHubReleaseNotice notice)
    {
        ValidateInstaller(notice);
        if (!Path.IsPathFullyQualified(path) || Path.GetFileName(path) != notice.InstallerName)
            throw new InvalidDataException("Unexpected staged installer path.");
        RequireOrdinaryPath(path);
        var locked = ReleaseInstallerFile.OpenVerified(path, notice.Bytes, notice.Sha256);
        try
        {
            // A previously cached file can lose its Internet zone after a copy or restore.
            MarkInternetDownload(path);
            return locked;
        }
        catch { locked.Dispose(); throw; }
    }

    private bool CacheMatches(string path, GitHubReleaseNotice notice)
    {
        try { using var verified = OpenVerifiedInstaller(path, notice); return true; }
        catch (InvalidDataException) { return false; }
        catch (FileNotFoundException) { return false; }
    }

    private static void ValidateInstaller(GitHubReleaseNotice notice)
    {
        if (notice.Version.Length > 80 || !NumberedBeta.IsMatch(notice.Version) ||
            notice.Bytes is <= 0 or > ReleaseUpdateManifest.InstallerLimit || !ReleaseUpdateManifest.IsHash(notice.Sha256))
            throw new InvalidDataException("Invalid GitHub installer metadata.");
    }

    private static void RequireOrdinaryPath(string path)
    {
        for (string? current = path; current is not null; current = Path.GetDirectoryName(current))
        {
            try
            {
                if ((File.GetAttributes(current) & FileAttributes.ReparsePoint) != 0)
                    throw new IOException("The installer cache cannot contain linked files or directories.");
            }
            catch (FileNotFoundException) { }
            catch (DirectoryNotFoundException) { }
        }
    }

    private static void MarkInternetDownload(string path)
    {
        string zonePath = path + ":Zone.Identifier";
        try
        {
            using var stream = File.OpenRead(zonePath);
            if (stream.Length > 8192) throw new IOException("The installer's Windows security zone is too large to verify.");
            using var reader = new StreamReader(stream);
            bool zoneTransfer = false;
            while (reader.ReadLine() is { } raw)
            {
                string line = raw.Trim();
                if (line.StartsWith('[')) zoneTransfer = line.Equals("[ZoneTransfer]", StringComparison.OrdinalIgnoreCase);
                if (!zoneTransfer) continue;
                int equals = line.IndexOf('=');
                if (equals < 0 || !line[..equals].Trim().Equals("ZoneId", StringComparison.OrdinalIgnoreCase)) continue;
                if (line[(equals + 1)..].Trim() is "3" or "4") return;
                break;
            }
        }
        catch (FileNotFoundException) { }
        File.WriteAllText(zonePath, "[ZoneTransfer]\r\nZoneId=3\r\n", Encoding.ASCII);
    }

    private async Task<HttpResponseMessage> DownloadResponse(Uri origin, CancellationToken token)
    {
        async Task<HttpResponseMessage> Get(Uri uri)
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, uri);
            request.Headers.UserAgent.ParseAdd("TeamBar");
            var result = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token).ConfigureAwait(false);
            if (result.RequestMessage?.RequestUri == uri) return result;
            result.Dispose();
            throw new HttpRequestException("The download was redirected without verification.");
        }

        var response = await Get(origin).ConfigureAwait(false);
        try
        {
            if (response.StatusCode is HttpStatusCode.Redirect or HttpStatusCode.TemporaryRedirect or HttpStatusCode.PermanentRedirect)
            {
                var uri = response.Headers.Location;
                if (uri is not { IsAbsoluteUri: true } || uri.Scheme != Uri.UriSchemeHttps || !uri.IsDefaultPort ||
                    uri.UserInfo.Length != 0 || uri.Fragment.Length != 0 || uri.OriginalString.Contains('\\') ||
                    uri.Host is not ("release-assets.githubusercontent.com" or "objects.githubusercontent.com"))
                    throw new InvalidDataException("GitHub returned an unexpected installer download location.");
                response.Dispose();
                response = await Get(uri).ConfigureAwait(false);
            }
            if (response.StatusCode != HttpStatusCode.OK)
                throw new HttpRequestException($"GitHub installer download failed (HTTP {(int)response.StatusCode}).");
            return response;
        }
        catch { response.Dispose(); throw; }
    }
}
