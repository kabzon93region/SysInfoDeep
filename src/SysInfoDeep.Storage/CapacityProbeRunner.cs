using System.Globalization;
using SysInfoDeep.Core.Storage;

namespace SysInfoDeep.Storage;

/// <summary>
/// Runs a real-capacity probe through the bundled FlashTester (FR-011, SC-001).
/// Destructive by design: only a non-system, unprotected disk with explicit consent reaches it.
/// </summary>
public sealed class CapacityProbeRunner : ICapacityProbe
{
    private readonly FlashTesterClient _client;

    public CapacityProbeRunner(FlashTesterClient client)
    {
        _client = client;
    }

    public async Task<CapacityProbeResult> ProbeAsync(DiskInfo disk, TimeSpan timeout, CancellationToken cancellationToken)
    {
        var guard = SystemDiskGuard.Check(disk, consentGiven: true);
        if (!guard.Allowed)
        {
            return Refused(disk, guard.Reason);
        }

        var run = await _client.RunAsync(
            new[]
            {
                "probe",
                "--disk", disk.Number.ToString(CultureInfo.InvariantCulture),
                "--destroy",
                "--json",
            },
            timeout,
            cancellationToken).ConfigureAwait(false);

        if (run.TimedOut)
        {
            return new CapacityProbeResult
            {
                Status = "error",
                Headline = $"Проверка объёма не уложилась в {timeout.TotalMinutes:0} мин и была остановлена.",
                ClaimedBytes = disk.SizeBytes,
                UsableBytes = 0,
                Details = Array.Empty<string>(),
            };
        }

        var report = FlashTesterJson.ParseReport(run.StandardOutput, out string parseError);
        if (report is null)
        {
            return new CapacityProbeResult
            {
                Status = "error",
                Headline = parseError + (string.IsNullOrWhiteSpace(run.StandardError) ? string.Empty : " " + run.StandardError.Trim()),
                ClaimedBytes = disk.SizeBytes,
                UsableBytes = 0,
                Details = Array.Empty<string>(),
            };
        }

        var probe = report.Probe;
        string status = report.Verdict?.Status ?? (run.ExitCode == 0 ? "ok" : "error");

        return new CapacityProbeResult
        {
            Status = status,
            Headline = report.Verdict?.Headline ?? string.Empty,
            ClaimedBytes = probe?.Claimed ?? report.Target?.Claimed ?? disk.SizeBytes,
            UsableBytes = probe?.Usable ?? 0,
            ModuleBytes = probe?.Module,
            Seconds = report.Seconds > 0 ? report.Seconds : probe?.Seconds ?? 0,
            ReadOnly = report.ReadOnly,
            Details = report.Verdict?.Details ?? new List<string>(),
            Warnings = report.Warnings ?? new List<string>(),
        };
    }

    private static CapacityProbeResult Refused(DiskInfo disk, string reason) => new()
    {
        Status = "refused",
        Headline = reason,
        ClaimedBytes = disk.SizeBytes,
        UsableBytes = 0,
        Details = Array.Empty<string>(),
    };
}
