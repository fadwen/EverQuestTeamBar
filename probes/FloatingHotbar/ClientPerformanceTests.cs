using System.Diagnostics;

namespace TeamBar;

internal static class ClientPerformanceTests
{
    internal static void Run(Action<bool, string> check)
    {
        var first = new ClientPerformanceSample(100, 200, TimeSpan.FromSeconds(30), TimeSpan.FromSeconds(2), 1);
        var next = first with
        {
            Timestamp = 1 + 2 * Stopwatch.Frequency, Uptime = first.Uptime + TimeSpan.FromSeconds(2),
            ProcessorTime = first.ProcessorTime + TimeSpan.FromSeconds(Environment.ProcessorCount * 0.5)
        };
        check(next.CpuPercentSince(first) == 25 && (next with { ProcessorTime = first.ProcessorTime }).CpuPercentSince(first) == 0,
            "CPU uses elapsed time and all logical processors and distinguishes idle from unavailable.");
        check(next.CpuPercentSince(null) == null && next.CpuPercentSince(next) == null &&
            next.CpuPercentSince(first with { Error = "Unavailable" }) == null &&
            (next with { Error = "Unavailable" }).CpuPercentSince(first) == null &&
            (next with { Uptime = TimeSpan.Zero }).CpuPercentSince(first) == null &&
            (next with { ProcessorTime = TimeSpan.Zero }).CpuPercentSince(first) == null,
            "Missing, repeated, failed or restarted samples do not show a misleading CPU percentage.");
        var invalid = new DetectedClient(Environment.ProcessId, DateTime.UtcNow.Ticks, 0, 0, new("Fixture", 1, 130));
        check(ClientPerformance.Read(invalid).Error != null &&
            ClientPerformance.Refresh(invalid with { ExecutablePath = Path.Combine(Environment.SystemDirectory, "eqgame.exe") }).Error != null,
            "Diagnostics rejects a missing path or stale EQ window.");
        ClientPerformance.TestIsolatedProcess(check);
    }
}

internal static partial class ClientPerformance
{
    internal static void TestIsolatedProcess(Action<bool, string> check)
    {
        // sort waits for EOF on our private pipe, so the test owns its complete lifetime.
        var path = Path.Combine(Environment.SystemDirectory, "sort.exe");
        using var child = Process.Start(new ProcessStartInfo(path)
        {
            UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true, RedirectStandardOutput = true
        }) ?? throw new InvalidOperationException("Couldn’t start the performance fixture.");
        long started;
        try
        {
            started = child.StartTime.ToUniversalTime().Ticks;
            var sample = InspectProcess(child.Id, started, path, false, out long? unchanged);
            check(sample.Error == null && sample.ResidentBytes > 0 && sample.PrivateBytes > 0 &&
                sample.Uptime >= TimeSpan.Zero && sample.Timestamp > 0 && unchanged == null,
                "A read-only sample collects Windows counters without requesting a trim.");
            check(InspectProcess(child.Id, started + 1, path, true, out _).Error == Changed &&
                InspectProcess(child.Id, started, path + ".other", true, out _).Error == Changed,
                "The same PID with a different creation time or path cannot be refreshed.");
            var before = InspectProcess(child.Id, started, path, true, out long? after);
            check(before.Error == null && before.ResidentBytes > 0 && after is >= 0 && !child.HasExited,
                "One manual working-set trim succeeds on the isolated child and returns a fresh reading.");
        }
        finally
        {
            child.StandardInput.Close();
            if (!child.WaitForExit(5000)) { child.Kill(); child.WaitForExit(); }
        }
        check(InspectProcess(child.Id, started, path, true, out var late).Error != null && late == null,
            "A closed process cannot receive a delayed refresh.");
    }
}
