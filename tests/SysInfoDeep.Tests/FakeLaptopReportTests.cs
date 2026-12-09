using SysInfoDeep.Core.Analysis;
using SysInfoDeep.Core.Models;
using SysInfoDeep.Core.Probes;
using SysInfoDeep.Core.Sku;
using Xunit;

namespace SysInfoDeep.Tests;

/// <summary>
/// Cases from the first real fake laptop (report SysInfoDeep-MINIK-20261210-011004): a Gemini Lake
/// board whose firmware rewrites the CPU name and thread count, claims 48 GB of RAM on four
/// 12 GB "LPDDR4 modules" and names a SATA drive "M.2-SATA".
/// </summary>
public sealed class FakeLaptopReportTests
{
    private static CpuIdentity MinikCpu(int cores = 4, int threads = 64) => TestData.Cpu(
        vendor: "GenuineIntel",
        family: 6,
        model: 122,
        brand: "Genuine Intel(R) CPU @ 1.50GHz",
        cores: cores,
        threads: threads,
        l3: 0);

    private static CpuNameReport MinikNames(int cores = 4, int threads = 4) => TestData.Names(
        "Genuine Intel CPU @ 1.50GHz",
        osCores: cores,
        osThreads: threads,
        smbiosCores: cores,
        smbiosThreads: threads);

    [Fact]
    public void SixtyFourThreadsOnFourCores_IsFake()
    {
        var finding = CpuAnalyzer.Analyze(MinikCpu(), MinikNames(), SkuDatabase.Default);

        Assert.Equal(Verdict.Fake, finding.Verdict);
        Assert.Contains("64", finding.Summary);
        Assert.Contains("Windows видит 4", finding.Actual);
        Assert.Contains(finding.Evidence, e => e.Source == "Топология" && e.Detail.Contains("64"));
    }

    [Fact]
    public void BrandStringWithoutModel_IsNamedAsSuch()
    {
        // Same chip with an honest thread count: the verdict then rests on the erased name, and
        // the offline table still says which models use this silicon.
        var identity = MinikCpu(cores: 4, threads: 4);

        var finding = CpuAnalyzer.Analyze(identity, MinikNames(), SkuDatabase.Default);

        Assert.Equal(Verdict.Suspicious, finding.Verdict);
        Assert.Contains("не содержит модели", finding.Summary);
        Assert.Contains("Gemini Lake", finding.Actual);
        Assert.Contains(finding.Evidence, e => e.Source == "Подбор модели" && e.Detail.Contains("J4105"));
    }

    [Fact]
    public void M2SataDisk_IsNotABusSwap()
    {
        // The name itself says M.2 SATA; M.2 is a connector, not a protocol claim.
        var disk = TestData.Disk(
            model: "SSD-128Gb-M.2-SATA-BS26b",
            bus: "SATA",
            size: 128_035_676_160,
            system: true,
            protection: "system disk (holds C:\\Windows)");

        var finding = DiskAnalyzer.Analyze(new[] { disk });

        Assert.Equal(Verdict.Ok, finding.Verdict);
        Assert.DoesNotContain("подключён как", finding.Summary);
    }

    [Fact]
    public void PlaceholderModuleTable_IsReported()
    {
        var modules = Enumerable.Range(0, 4)
            .Select(i => new RamModule($"A1_BANK{i} / A1_DIMM{i}", 12L * 1024 * 1024 * 1024, "ABCD", "123456789012345678", 2133, "LPDDR4"))
            .ToList();

        var report = new RamReport
        {
            AvailableToOsBytes = 6_073_991_168,
            InstalledBytes = 51_539_607_552,
            Modules = modules,
            SmbiosAvailable = true,
            ModuleSource = "SMBIOS Type 17",
            Limitations = Array.Empty<string>(),
        };

        var finding = RamAnalyzer.Analyze(report);

        Assert.Equal(Verdict.Fake, finding.Verdict);
        Assert.Contains(finding.Evidence, e => e.Detail.Contains("заглушка"));
    }

    [Fact]
    public void PlaceholderModuleTable_AloneRaisesSuspicious()
    {
        // Volumes agree with each other; only the module table gives the fake away.
        var modules = new[]
        {
            new RamModule("A1_BANK0 / A1_DIMM0", 8L * 1024 * 1024 * 1024, "ABCD", "123456789012345678", 2133, "DDR4"),
        };

        var report = new RamReport
        {
            AvailableToOsBytes = 8L * 1024 * 1024 * 1024 - 80_000_000,
            InstalledBytes = 8L * 1024 * 1024 * 1024,
            Modules = modules,
            SmbiosAvailable = true,
            ModuleSource = "SMBIOS Type 17",
            Limitations = Array.Empty<string>(),
        };

        var finding = RamAnalyzer.Analyze(report);

        Assert.Equal(Verdict.Suspicious, finding.Verdict);
        Assert.Contains("заглушка", finding.Summary);
    }
}
