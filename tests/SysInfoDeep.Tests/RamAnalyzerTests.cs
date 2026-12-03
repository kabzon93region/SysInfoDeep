using SysInfoDeep.Core.Analysis;
using SysInfoDeep.Core.Models;
using Xunit;

namespace SysInfoDeep.Tests;

/// <summary>RAM scenarios (FR-007): what Windows can use versus what the firmware claims.</summary>
public sealed class RamAnalyzerTests
{
    [Fact]
    public void MatchingLevels_AreOk()
    {
        var report = TestData.Ram(installed: 17_179_869_184, usable: 16_800_000_000, modules: 2);

        var finding = RamAnalyzer.Analyze(report);

        Assert.Equal(Verdict.Ok, finding.Verdict);
        Assert.Contains("16", finding.Claimed);
    }

    [Fact]
    public void Installed48_Usable8_IsFake()
    {
        // The classic Amazon fake: firmware says 48 GB, only 8 GB really responds.
        var report = TestData.Ram(installed: 51_539_607_552, usable: 8_589_934_592, modules: 2, moduleSize: 4_294_967_296);

        var finding = RamAnalyzer.Analyze(report);

        Assert.Equal(Verdict.Fake, finding.Verdict);
        Assert.Contains("8", finding.Actual);
    }

    [Fact]
    public void ReservedMemoryWithinTolerance_IsOk()
    {
        // An iGPU reserves memory; a few hundred MB is normal.
        var report = TestData.Ram(installed: 17_179_869_184, usable: 16_600_000_000, modules: 2);

        var finding = RamAnalyzer.Analyze(report);

        Assert.Equal(Verdict.Ok, finding.Verdict);
    }

    [Fact]
    public void HugeReservedAmount_IsSuspicious()
    {
        var report = TestData.Ram(installed: 17_179_869_184, usable: 12_000_000_000, modules: 2);

        var finding = RamAnalyzer.Analyze(report);

        Assert.Equal(Verdict.Suspicious, finding.Verdict);
    }

    [Fact]
    public void ModuleTableSmallerThanInstalled_IsSuspicious()
    {
        var report = TestData.Ram(installed: 17_179_869_184, usable: 17_000_000_000, modules: 2, moduleSize: 4_294_967_296);

        var finding = RamAnalyzer.Analyze(report);

        Assert.Equal(Verdict.Suspicious, finding.Verdict);
    }

    [Fact]
    public void NoData_IsUnknown()
    {
        var report = new SysInfoDeep.Core.Probes.RamReport
        {
            AvailableToOsBytes = 0,
            InstalledBytes = 0,
            Modules = Array.Empty<SysInfoDeep.Core.Probes.RamModule>(),
            SmbiosAvailable = false,
            Limitations = new[] { "нет данных" },
        };

        var finding = RamAnalyzer.Analyze(report);

        Assert.Equal(Verdict.Unknown, finding.Verdict);
        Assert.True(finding.Limited);
    }
}
