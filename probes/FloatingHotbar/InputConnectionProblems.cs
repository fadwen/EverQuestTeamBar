using System.ComponentModel;
using System.Runtime.InteropServices;

namespace TeamBar;

internal sealed record InputConnectionProblem(string Code, string Message, bool RetryAutomatically = false)
{
    internal string Display(bool automaticRetry) => Message + (automaticRetry && RetryAutomatically
        ? " Retrying automatically." : "");
}

internal sealed class InputConnectionException(InputConnectionProblem problem, Exception cause) : IOException(problem.Message, cause)
{
    internal InputConnectionProblem Problem { get; } = problem;
}

internal static class InputConnectionProblems
{
    internal static InputConnectionProblem Describe(Exception error)
    {
        if (error is InputConnectionException known) return known.Problem;
        if (error is Win32Exception { NativeErrorCode: 5 } || error is UnauthorizedAccessException)
            return new("access_denied", "Sender blocked: Windows denied access. Run EQ and Team Bar under the same Windows account and permission level.");
        string detail = error.Message;
        if (error is TimeoutException or OperationCanceledException || detail == "Spell button connection closed.")
            return new("connection_timeout", "Sender waiting: the connection did not respond in time.", true);
        if (detail == "Expected one restored EQ window")
            return new("window_not_restored", "Sender waiting: restore each selected EQ window and finish loading into the game.", true);
        if (detail.StartsWith("A client did not begin reading input", StringComparison.Ordinal))
            return new("input_not_polled", "Sender waiting: an EQ client has not started reading keyboard input. Finish loading and restore its window.", true);
        if (detail is "The input session has not finished connecting." or "Another input session is still starting. Wait a moment."
            or "The input session could not start.")
            return new("startup_pending", "Sender waiting: the input connection has not finished starting.", true);
        if (detail is "A game client exited during connection" or "A selected EQ session changed. Refresh the client bindings."
            or "A returning character is still changing." or "Selected process is not alive in this session")
            return new("client_changed", "Sender waiting: an EQ client exited or changed during connection. Waiting for a loaded character.", true);
        if (detail == "Input device was replaced; reconnect the controls")
            return new("device_changed", "Sender waiting: EQ replaced its input device.", true);
        if (detail == "A different TeamBridge build is loaded; restart this client" || detail.StartsWith("An EQ client is using a different Team Bar bridge.", StringComparison.Ordinal))
            return new("bridge_mismatch", "Sender blocked: an EQ client has an older or different Team Bar input component loaded. Fully exit and reopen that EQ client.");
        if (detail.Contains("Input API already redirected", StringComparison.Ordinal) || detail.StartsWith("Mouse experiment requires a client without", StringComparison.Ordinal))
            return new("input_conflict", "Sender blocked: another input component is already loaded in EQ. Restart EQ without another input-sharing application or an earlier input tester, then reconnect.");
        if (detail.Contains("DLL load timed out", StringComparison.Ordinal))
            return new("bridge_load_timeout", "Sender blocked: the input component did not finish loading. Fully exit and reopen the affected EQ client before retrying.");
        if (error is DllNotFoundException or BadImageFormatException or FileNotFoundException || detail.Contains("TeamBridge DLL did not load", StringComparison.Ordinal))
            return new("component_unavailable", "Sender blocked: a required input component is missing, incompatible, or could not load. Reinstall the current Team Bar installer.");
        if (detail == "Cannot open selected process")
            return new("process_unavailable", "Sender blocked: Windows could not open a selected EQ process. Check that it is still running under the same Windows account and permission level.");
        return new("startup_failed", "Sender could not connect: " + detail + " Refresh characters to retry.");
    }

    // The native sender requires more access than the read-only collectors.
    // Probe exactly those rights, without reading/writing memory or sending input,
    // so an access failure identifies the affected client and Windows error.
    internal static void VerifyProcessAccess(LiveSetup setup)
    {
        foreach (var client in setup.Clients)
        {
            const uint rights = 0x0400 | 0x0008 | 0x0020 | 0x0010 | 0x0002 | 0x0040 | 0x00100000;
            nint handle = OpenProcess(rights, false, client.ProcessId);
            if (handle != 0) { CloseHandle(handle); continue; }
            int code = Marshal.GetLastPInvokeError();
            string name = setup.Identities?.FirstOrDefault(c => c.ProcessId == client.ProcessId)?.Character.Name ?? "EQ";
            var error = new Win32Exception(code);
            var problem = code == 5 ? Describe(error) : new InputConnectionProblem("process_unavailable",
                "Sender could not open the EQ client. Confirm it is still running, then refresh characters.");
            throw new InputConnectionException(problem with { Message = $"{name} (PID {client.ProcessId}): {problem.Message} Windows error {code}." }, error);
        }
    }
    [DllImport("kernel32.dll", SetLastError = true)] private static extern nint OpenProcess(uint access, bool inherit, int pid);
    [DllImport("kernel32.dll")] private static extern bool CloseHandle(nint handle);
}
