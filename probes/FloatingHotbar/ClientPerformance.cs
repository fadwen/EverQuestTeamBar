using Microsoft.Win32.SafeHandles;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace TeamBar;

internal sealed record ClientPerformanceSample(long ResidentBytes, long PrivateBytes, TimeSpan Uptime,
    TimeSpan ProcessorTime, long Timestamp, string? Error = null)
{
    // Share of total CPU capacity, including all logical processors, over the actual sample interval.
    internal double? CpuPercentSince(ClientPerformanceSample? previous)
    {
        if (Error != null || previous is not { Error: null } || previous.Timestamp <= 0 || Timestamp <= previous.Timestamp ||
            previous.ProcessorTime < TimeSpan.Zero || ProcessorTime < previous.ProcessorTime || Uptime < previous.Uptime)
            return null;
        double seconds = (Timestamp - previous.Timestamp) / (double)Stopwatch.Frequency;
        return Math.Clamp(100 * (ProcessorTime - previous.ProcessorTime).TotalSeconds / seconds / Environment.ProcessorCount, 0, 100);
    }
}

internal sealed record MemoryRefreshResult(long BeforeBytes, long? AfterBytes, string? Error = null);

internal static partial class ClientPerformance
{
    private const uint QueryLimitedInformation = 0x1000, SetQuota = 0x0100;
    private const uint StillActive = 259;
    private const string Changed = "EQ window changed or closed. Refresh characters.";

    internal static ClientPerformanceSample Read(DetectedClient client) => Inspect(client, false, out _);

    internal static MemoryRefreshResult Refresh(DetectedClient client)
    {
        var before = Inspect(client, true, out long? after);
        return new(before.ResidentBytes, after, before.Error);
    }

    private static ClientPerformanceSample Inspect(DetectedClient client, bool refresh, out long? after)
    {
        after = null;
        if (client.ProcessId <= 0 || client.StartedUtcTicks <= 0 || client.ClientChannel != "Live" ||
            client.ExecutablePath is not { Length: <= 32767 } path || !EqIconInstallation.IsLocalPath(path) ||
            !string.Equals(Path.GetFileName(path), "eqgame.exe", StringComparison.OrdinalIgnoreCase) ||
            !GameViewWindows.SameOwner((nint)client.Window, client.ProcessId) || !ClientSessions.IsEverQuestWindow((nint)client.Window))
            return Unavailable(Changed);
        return InspectProcess(client.ProcessId, client.StartedUtcTicks, path, refresh, out after);
    }

    private static ClientPerformanceSample InspectProcess(int pid, long startedUtcTicks, string executable, bool refresh, out long? after)
    {
        after = null;
        // Hold one handle through verification, sampling and any explicit trim. No EQ memory reads or writes.
        using var process = OpenProcess(QueryLimitedInformation | (refresh ? SetQuota : 0), false, pid);
        if (process.IsInvalid) return WindowsError(refresh);
        if (GetProcessId(process) != pid) return Unavailable(Changed);
        // GetProcessTimes leaves the exit time undefined while the process is running.
        if (!GetExitCodeProcess(process, out uint exitCode)) return WindowsError(refresh);
        if (exitCode != StillActive) return Unavailable(Changed);
        if (!GetProcessTimes(process, out long created, out _, out long kernel, out long user))
            return WindowsError(refresh);
        var started = DateTime.FromFileTimeUtc(created);
        if (started.Ticks != startedUtcTicks) return Unavailable(Changed);
        int capacity = executable.Length + 1;
        var actual = new StringBuilder(capacity);
        if (!QueryFullProcessImageNameW(process, 0, actual, ref capacity)) return WindowsError(refresh);
        if (!string.Equals(actual.ToString(), executable, StringComparison.OrdinalIgnoreCase)) return Unavailable(Changed);
        if (!K32GetProcessMemoryInfo(process, out var counters, CountersSize)) return WindowsError(refresh);
        var before = new ClientPerformanceSample((long)counters.WorkingSetSize, (long)counters.PrivateUsage,
            DateTime.UtcNow - started, TimeSpan.FromTicks(kernel + user), Stopwatch.GetTimestamp());
        if (!refresh) return before;
        if (!K32EmptyWorkingSet(process)) return WindowsError(true);
        // The request succeeded even if the window closes before the follow-up reading.
        if (K32GetProcessMemoryInfo(process, out var updated, CountersSize)) after = (long)updated.WorkingSetSize;
        return before;
    }

    private static ClientPerformanceSample Unavailable(string reason) => new(0, 0, default, default, 0, reason);

    private static ClientPerformanceSample WindowsError(bool refresh) => Unavailable(Marshal.GetLastPInvokeError() switch
    {
        5 => "Access denied. Check EQ and Team Bar permissions.",
        6 or 87 or 122 => Changed,
        _ => refresh ? "Windows couldn’t refresh memory." : "Windows couldn’t read performance."
    });

    [StructLayout(LayoutKind.Sequential)]
    private struct ProcessMemoryCountersEx
    {
        internal uint Size, PageFaultCount;
        internal nuint PeakWorkingSetSize, WorkingSetSize, QuotaPeakPagedPoolUsage, QuotaPagedPoolUsage,
            QuotaPeakNonPagedPoolUsage, QuotaNonPagedPoolUsage, PagefileUsage, PeakPagefileUsage, PrivateUsage;
    }

    private static readonly uint CountersSize = (uint)Marshal.SizeOf<ProcessMemoryCountersEx>();
    [DllImport("kernel32.dll", SetLastError = true)] private static extern SafeProcessHandle OpenProcess(uint access, bool inherit, int pid);
    [DllImport("kernel32.dll")] private static extern int GetProcessId(SafeProcessHandle process);
    [DllImport("kernel32.dll", SetLastError = true)] private static extern bool GetExitCodeProcess(SafeProcessHandle process, out uint code);
    [DllImport("kernel32.dll", SetLastError = true)] private static extern bool GetProcessTimes(SafeProcessHandle process,
        out long created, out long exited, out long kernel, out long user);
    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)] private static extern bool QueryFullProcessImageNameW(
        SafeProcessHandle process, uint flags, StringBuilder path, ref int capacity);
    [DllImport("kernel32.dll", SetLastError = true)] private static extern bool K32GetProcessMemoryInfo(SafeProcessHandle process,
        out ProcessMemoryCountersEx counters, uint size);
    [DllImport("kernel32.dll", SetLastError = true)] private static extern bool K32EmptyWorkingSet(SafeProcessHandle process);
}
