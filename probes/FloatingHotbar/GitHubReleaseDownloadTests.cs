using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;

namespace TeamBar;

internal static class GitHubReleaseDownloadTests
{
    internal static async Task Run(Action<bool, string> check, string directory)
    {
        byte[] bytes = Encoding.ASCII.GetBytes("Inert Team Bar download fixture.");
        var notice = new GitHubReleaseNotice("1.2.3-beta.5", bytes.Length, Convert.ToHexString(SHA256.HashData(bytes)));
        Uri cdn = new("https://release-assets.githubusercontent.com/github-production-release-asset/123/file?token=test");
        static HttpResponseMessage Content(HttpRequestMessage request, byte[] data) =>
            new(HttpStatusCode.OK) { RequestMessage = request, Content = new ByteArrayContent(data) };
        static HttpResponseMessage Redirect(HttpRequestMessage request, Uri to)
        {
            var response = new HttpResponseMessage(HttpStatusCode.Redirect) { RequestMessage = request };
            response.Headers.Location = to;
            return response;
        }
        var urls = new List<Uri>();
        using var http = new HttpClient(new GitHubReleaseNoticesTests.Handler(request =>
        {
            urls.Add(request.RequestUri!);
            if (request.RequestUri == notice.DownloadUri) return Redirect(request, cdn);
            if (request.RequestUri == cdn) return Content(request, bytes);
            throw new InvalidOperationException("Unexpected download destination.");
        }));
        var client = new GitHubReleaseNotices(http);
        string file = await client.Stage(notice, directory);
        check(urls.SequenceEqual(new[] { notice.DownloadUri, cdn }) && File.ReadAllBytes(file).SequenceEqual(bytes) &&
            File.ReadAllText(file + ":Zone.Identifier").Contains("ZoneId=3", StringComparison.Ordinal),
            "The official GitHub asset and its authorized CDN redirect produce the expected installer with Windows Internet-zone metadata.");
        File.Delete(file + ":Zone.Identifier");
        check(await client.Stage(notice, directory) == file && urls.Count == 2 && File.ReadAllText(file + ":Zone.Identifier").Contains("ZoneId=3"),
            "A verified cached installer is reused and its Windows Internet zone is restored.");
        const string restricted = "[ZoneTransfer]\r\nZoneId=4\r\nHostUrl=https://example.invalid/asset\r\n";
        File.WriteAllText(file + ":Zone.Identifier", restricted);
        await client.Stage(notice, directory);
        using (client.OpenVerifiedInstaller(file, notice))
        {
            check(File.ReadAllText(file + ":Zone.Identifier") == restricted && urls.Count == 2,
                "Reusing and opening a cached installer preserves its existing Restricted zone and origin details.");
            bool prevented = false;
            try { using var _ = new FileStream(file, FileMode.Open, FileAccess.Write, FileShare.ReadWrite); }
            catch (IOException) { prevented = true; }
            check(prevented, "The final hash check holds a read lock against concurrent replacement through installer launch.");
        }
        File.WriteAllBytes(file, new byte[bytes.Length]);
        bool rejected = false;
        try { using var _ = client.OpenVerifiedInstaller(file, notice); }
        catch (InvalidDataException) { rejected = true; }
        check(rejected && await client.Stage(notice, directory) == file && urls.Count == 4 &&
            File.ReadAllBytes(file).SequenceEqual(bytes), "A changed installer fails final verification and is repaired on the next download.");

        var offered = notice with { Version = "1.2.3-beta.6", Sha256 = new string('b', 64) };
        async Task<bool> Rejected(Func<HttpRequestMessage, HttpResponseMessage> responder)
        {
            using var bad = new HttpClient(new GitHubReleaseNoticesTests.Handler(responder));
            try { await new GitHubReleaseNotices(bad).Stage(offered, directory); }
            catch (Exception e) when (e is InvalidDataException or HttpRequestException) { return true; }
            return false;
        }
        check(await Rejected(request => Redirect(request, new Uri("https://example.invalid/other.exe"))) &&
            await Rejected(request => Redirect(request, new Uri("http://release-assets.githubusercontent.com/file"))) &&
            await Rejected(request => Redirect(request, new Uri("https://release-assets.githubusercontent.com:777/file"))) &&
            await Rejected(request => Redirect(request, cdn)),
            "Downloads reject foreign hosts, insecure URLs, alternate ports and repeated redirects.");
        check(await Rejected(request => Content(request, bytes)) &&
            await Rejected(request => Content(request, new byte[bytes.Length - 1])) &&
            File.ReadAllBytes(file).SequenceEqual(bytes) && Directory.GetFiles(Path.GetDirectoryName(file)!).Length == 1,
            "A digest mismatch or short response preserves the prior installer and removes partial downloads.");
        // Without a Content-Length the response body itself must still obey the byte limit.
        check(await Rejected(request => new HttpResponseMessage(HttpStatusCode.OK) { RequestMessage = request,
            Content = new StreamContent(new NonSeekable(new byte[bytes.Length + 1])) }),
            "An unbounded HTTP response is stopped as soon as it exceeds the release asset size.");

        string folder = Path.GetDirectoryName(file)!;
        string legacy = Path.Combine(folder, "TeamBar-Setup.exe");
        string older = Path.Combine(folder, (notice with { Version = "1.2.3-beta.4" }).InstallerName);
        string newer = Path.Combine(folder, offered.InstallerName);
        string unrelated = Path.Combine(folder, "TeamBar-unknown-win-x64-Setup.exe");
        foreach (string path in new[] { legacy, older, newer, unrelated }) File.WriteAllText(path, "old");
        File.SetAttributes(legacy, FileAttributes.ReadOnly);
        try
        {
            using var locked = File.OpenRead(older);
            check(Path.GetFileName(file) == notice.InstallerName, "The download cache uses the exact versioned asset name.");
            File.WriteAllText(file, "invalid");
            check(await client.Stage(notice, directory) == file && File.ReadAllBytes(file).SequenceEqual(bytes) &&
                File.ReadAllText(legacy) == "old" && File.Exists(older) && File.Exists(newer) && File.Exists(unrelated),
                "A read-only legacy installer and locked earlier version do not prevent staging a verified update.");
        }
        finally { File.SetAttributes(legacy, FileAttributes.Normal); }
        File.WriteAllText(file, "invalid");
        await client.Stage(notice, directory);
        check(!File.Exists(legacy) && !File.Exists(older) && File.Exists(newer) && File.Exists(unrelated),
            "Cleanup is limited to older, unlocked Team Bar installers in the update cache.");

        int requests = urls.Count;
        Task<string> pending;
        using (File.Open(file, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            pending = client.Stage(notice, directory);
            await Task.Delay(225);
            check(!pending.IsCompleted, "A temporary sharing violation waits for the cached installer.");
        }
        check(await pending == file && urls.Count == requests, "A brief lock clears without a second download.");
        using (File.Open(file, FileMode.Open, FileAccess.Read, FileShare.None))
        using (var cancel = new CancellationTokenSource())
        {
            var waiting = client.Stage(notice, directory, cancel.Token);
            cancel.CancelAfter(75);
            bool canceled = false;
            try { await waiting; }
            catch (OperationCanceledException) { canceled = true; }
            check(canceled && urls.Count == requests, "Cancel interrupts a cache retry without downloading or launching.");
        }

        // Force cleanup itself to fail so it cannot conceal a digest or security-zone failure.
        foreach (bool corrupt in new[] { true, false })
        {
            string? partial = null;
            using var blocked = new HttpClient(new GitHubReleaseNoticesTests.Handler(request =>
                new HttpResponseMessage(HttpStatusCode.OK)
                {
                    RequestMessage = request,
                    Content = new StreamContent(new ReadOnlyDownload(corrupt ? new byte[bytes.Length] : bytes, () =>
                    {
                        partial = Directory.EnumerateFiles(folder, "*.partial").Single();
                        File.SetAttributes(partial, FileAttributes.ReadOnly);
                    }))
                }));
            var next = notice with { Version = "1.2.3-beta.7" };
            try
            {
                Exception? failure = null;
                try { await new GitHubReleaseNotices(blocked).Stage(next, directory); }
                catch (Exception error) when (error is InvalidDataException or UpdateCacheAccessException) { failure = error; }
                check(partial is not null && File.Exists(partial) && !File.Exists(Path.Combine(folder, next.InstallerName)) &&
                    (corrupt ? failure is InvalidDataException : failure is UpdateCacheAccessException && failure.Message.Contains("security zone")),
                    corrupt ? "Cleanup denial preserves a failed digest check." : "Windows zone denial stops the download before promotion and identifies the blocked step.");
            }
            finally
            {
                if (partial is not null && File.Exists(partial))
                {
                    File.SetAttributes(partial, FileAttributes.Normal);
                    File.Delete(partial);
                }
            }
        }
    }

    private sealed class ReadOnlyDownload(byte[] bytes, Action protect) : MemoryStream(bytes)
    {
        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            if (Position == 0) protect();
            return base.ReadAsync(buffer, cancellationToken);
        }
    }

    private sealed class NonSeekable(byte[] bytes) : MemoryStream(bytes)
    {
        public override bool CanSeek => false;
    }
}
