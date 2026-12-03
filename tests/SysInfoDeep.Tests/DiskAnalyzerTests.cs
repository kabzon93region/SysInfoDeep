using SysInfoDeep.Core.Analysis;
using SysInfoDeep.Core.Models;
using SysInfoDeep.Core.Storage;
using Xunit;

namespace SysInfoDeep.Tests;

/// <summary>Disk scenarios (FR-010, FR-011, SC-001) and the system-disk guard (FR-012, SC-005).</summary>
public sealed class DiskAnalyzerTests
{
    [Fact]
    public void FakeCapacity_TwoTerabytesClaimedSixtyFourReal_IsFake()
    {
        var probe = new CapacityProbeResult
        {
            Status = "fake",
            Headline = "The drive stores less than it claims.",
            ClaimedBytes = 2_000_398_934_016,
            UsableBytes = 64_000_000_000,
            ModuleBytes = 64_000_000_000,
            Seconds = 120,
            Details = new[] { "Writes past that point wrap around." },
        };

        var finding = DiskAnalyzer.Analyze(new[] { TestData.Disk(probe: probe) });

        Assert.Equal(Verdict.Fake, finding.Verdict);
        Assert.Contains("64", finding.Summary);
        Assert.Contains("диск", finding.Evidence[0].Source, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void ProbeUsableWithinNinetyPercent_IsOk()
    {
        var probe = new CapacityProbeResult
        {
            Status = "ok",
            Headline = "Everything written came back.",
            ClaimedBytes = 500_107_862_016,
            UsableBytes = 500_000_000_000,
            Seconds = 45,
        };

        var finding = DiskAnalyzer.Analyze(new[] { TestData.Disk(model: "Samsung SSD", bus: "SATA", size: 500_107_862_016, probe: probe) });

        Assert.Equal(Verdict.Ok, finding.Verdict);
    }

    [Fact]
    public void ProbeUsableBelowNinetyPercent_IsFake()
    {
        var probe = new CapacityProbeResult
        {
            Status = "ok",
            ClaimedBytes = 128_035_676_160,
            UsableBytes = 100_000_000_000,
            Seconds = 30,
            Headline = "Capacity verified.",
        };

        var finding = DiskAnalyzer.Analyze(new[] { TestData.Disk(model: "SSD", bus: "NVMe", size: 128_035_676_160, probe: probe) });

        Assert.Equal(Verdict.Fake, finding.Verdict);
    }

    [Fact]
    public void SystemDiskWithoutProbe_IsOkButLimited()
    {
        var finding = DiskAnalyzer.Analyze(new[]
        {
            TestData.Disk(model: "NVMe System", bus: "NVMe", size: 512_110_190_592, system: true, protection: "system disk (holds C:\\Windows)"),
        });

        Assert.Equal(Verdict.Ok, finding.Verdict);
        Assert.True(finding.Limited);
        Assert.Contains(finding.Evidence, e => e.Source == "Защита");
    }

    [Fact]
    public void NVmeNameOnUsbBus_IsSuspicious()
    {
        var finding = DiskAnalyzer.Analyze(new[] { TestData.Disk(model: "NVMe SSD 2TB", bus: "USB") });

        Assert.Equal(Verdict.Suspicious, finding.Verdict);
    }

    [Fact]
    public void DefectiveProbe_IsSuspiciousNotFake()
    {
        var probe = new CapacityProbeResult
        {
            Status = "defective",
            Headline = "Data was lost inside the capacity.",
            ClaimedBytes = 64_000_000_000,
            UsableBytes = 64_000_000_000,
        };

        var finding = DiskAnalyzer.Analyze(new[] { TestData.Disk(probe: probe) });

        Assert.Equal(Verdict.Suspicious, finding.Verdict);
    }
}

public sealed class SystemDiskGuardTests
{
    [Fact]
    public void SystemDisk_IsAlwaysRefused_EvenWithConsent()
    {
        var disk = TestData.Disk(system: true, protection: "system disk (holds C:\\Windows)");

        var decision = SysInfoDeep.Storage.SystemDiskGuard.Check(disk, consentGiven: true);

        Assert.False(decision.Allowed);
        Assert.Contains("системный", decision.Reason, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void ProtectedDisk_IsRefused()
    {
        var disk = TestData.Disk(protection: "holds a page file");

        var decision = SysInfoDeep.Storage.SystemDiskGuard.Check(disk, consentGiven: true);

        Assert.False(decision.Allowed);
    }

    [Fact]
    public void NonSystemDiskWithoutConsent_IsRefused()
    {
        var disk = TestData.Disk();

        var decision = SysInfoDeep.Storage.SystemDiskGuard.Check(disk, consentGiven: false);

        Assert.False(decision.Allowed);
        Assert.Contains("--i-understand-data-loss", decision.Reason);
    }

    [Fact]
    public void NonSystemDiskWithConsent_IsAllowed()
    {
        var disk = TestData.Disk();

        var decision = SysInfoDeep.Storage.SystemDiskGuard.Check(disk, consentGiven: true);

        Assert.True(decision.Allowed);
    }
}
