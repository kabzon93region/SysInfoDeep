using SysInfoDeep.Core.Analysis;
using SysInfoDeep.Core.Models;
using SysInfoDeep.Core.Probes;
using SysInfoDeep.Core.Sku;
using Xunit;

namespace SysInfoDeep.Tests;

/// <summary>GPU scenarios (FR-015): a PCI id that belongs to a weak card with a strong name is a fake.</summary>
public sealed class GpuAnalyzerTests
{
    private static GpuAdapterInfo Adapter(string dxgi, uint vendor, uint device, long vram, string claimed = "", string feature = "D3D11 11.0", uint featureRaw = 0xB000, long luid = 0) => new()
    {
        DxgiName = dxgi,
        VendorId = vendor,
        DeviceId = device,
        SubSystemId = 0,
        Revision = 0,
        DedicatedVideoMemory = vram,
        SharedSystemMemory = 8_000_000_000,
        FeatureLevel = feature,
        FeatureLevelRaw = featureRaw,
        AdapterLuid = luid,
        IsSoftware = false,
        ClaimedName = claimed,
    };

    [Fact]
    public void DuplicateAdapterEnumeration_IsReportedOnce()
    {
        // DXGI can return the same physical GPU twice, each entry with its own LUID; the report
        // must not duplicate its evidence.
        var first = Adapter("NVIDIA GeForce RTX 3060", 0x10DE, 0x2504, 12_000_000_000, "NVIDIA GeForce RTX 3060", luid: 0x1111);
        var second = Adapter("NVIDIA GeForce RTX 3060", 0x10DE, 0x2504, 12_000_000_000, "NVIDIA GeForce RTX 3060", luid: 0x2222);
        var report = new GpuReport
        {
            Adapters = new[] { first, second },
            Limitations = Array.Empty<string>(),
            Raw = new Dictionary<string, string>(),
        };

        var finding = GpuAnalyzer.Analyze(report, SkuDatabase.Default);

        Assert.Equal(1, finding.Evidence.Count(e => e.Source == "DXGI"));
    }

    [Fact]
    public void WmiRawValues_ReachTheReport()
    {
        // The probe collects WMI rows for the same adapters; they belong in the raw section
        // instead of being dropped between the probe and the report.
        var report = new GpuReport
        {
            Adapters = new[] { Adapter("NVIDIA GeForce RTX 3060", 0x10DE, 0x2504, 12_000_000_000, "NVIDIA GeForce RTX 3060") },
            Limitations = Array.Empty<string>(),
            Raw = new Dictionary<string, string>
            {
                ["wmi.video[0].Name"] = "NVIDIA GeForce RTX 3060",
                ["wmi.video[0].DriverVersion"] = "31.0.15.3699",
            },
        };

        var finding = GpuAnalyzer.Analyze(report, SkuDatabase.Default);

        Assert.Equal("NVIDIA GeForce RTX 3060", finding.Raw["wmi.video[0].Name"]);
        Assert.Equal("31.0.15.3699", finding.Raw["wmi.video[0].DriverVersion"]);
        Assert.Contains(finding.Raw.Keys, key => key.StartsWith("dxgi.", StringComparison.Ordinal));
    }

    [Fact]
    public void WeakCardWithRtx4090Name_IsFake()
    {
        // 10DE:128B is a GT 710; the seller renamed it to RTX 4090.
        var report = new GpuReport
        {
            Adapters = new[] { Adapter("NVIDIA GeForce GT 710", 0x10DE, 0x128B, 2_000_000_000, "NVIDIA GeForce RTX 4090") },
            Limitations = Array.Empty<string>(),
            Raw = new Dictionary<string, string>(),
        };

        var finding = GpuAnalyzer.Analyze(report, SkuDatabase.Default);

        Assert.Equal(Verdict.Fake, finding.Verdict);
        Assert.Contains(finding.Evidence, e => e.Source == "Офлайн-база");
    }

    [Fact]
    public void MatchingPciIdAndName_IsOk()
    {
        var report = new GpuReport
        {
            Adapters = new[] { Adapter("NVIDIA GeForce RTX 3060", 0x10DE, 0x2504, 12_000_000_000, "NVIDIA GeForce RTX 3060") },
            Limitations = Array.Empty<string>(),
            Raw = new Dictionary<string, string>(),
        };

        var finding = GpuAnalyzer.Analyze(report, SkuDatabase.Default);

        Assert.Equal(Verdict.Ok, finding.Verdict);
    }

    [Fact]
    public void OldFeatureLevelWithHighEndName_IsSuspicious()
    {
        var report = new GpuReport
        {
            Adapters = new[] { Adapter("Unknown video adapter", 0x1234, 0x5678, 8_000_000_000, "NVIDIA GeForce RTX 4070", "D3D11 9.1", 0x9100) },
            Limitations = Array.Empty<string>(),
            Raw = new Dictionary<string, string>(),
        };

        var finding = GpuAnalyzer.Analyze(report, SkuDatabase.Default);

        Assert.Equal(Verdict.Suspicious, finding.Verdict);
    }

    [Fact]
    public void NoAdapters_IsUnknown()
    {
        var report = new GpuReport
        {
            Adapters = Array.Empty<GpuAdapterInfo>(),
            Limitations = new[] { "DXGI недоступен" },
            Raw = new Dictionary<string, string>(),
        };

        var finding = GpuAnalyzer.Analyze(report, SkuDatabase.Default);

        Assert.Equal(Verdict.Unknown, finding.Verdict);
        Assert.True(finding.Limited);
    }
}

public sealed class NameComparisonTests
{
    [Theory]
    [InlineData("Intel(R) Core(TM) i9-13900H CPU @ 2.60GHz", "I9-13900H")]
    [InlineData("AMD Ryzen 7 7430U with Radeon Graphics", "7430U")]
    [InlineData("AMD Ryzen 7 5700X 8-Core Processor", "5700X")]
    [InlineData("Intel(R) Celeron(R) N5095 @ 2.00GHz", "N5095")]
    public void ModelTokens_FindTheChipName(string name, string expected)
    {
        var tokens = NameComparison.ModelTokens(name);

        Assert.Contains(expected, tokens, StringComparer.OrdinalIgnoreCase);
    }

    [Fact]
    public void DifferentChips_DoNotShareTokens()
    {
        Assert.False(NameComparison.SharesModelToken("Intel Core i9-13900H", "Intel Celeron N5095"));
    }

    [Fact]
    public void SameChipDifferentNoise_ShareTokens()
    {
        Assert.True(NameComparison.SharesModelToken(
            "Intel(R) Core(TM) i9-13900H CPU @ 2.60GHz",
            "Intel Core i9-13900H"));
    }

    [Fact]
    public void EmptyNames_DoNotAccuse()
    {
        Assert.True(NameComparison.SharesModelToken(string.Empty, "Intel Core i9-13900H"));
    }

    [Fact]
    public void ForDisplay_StripsMarksButKeepsTheCasing()
    {
        // The display form never changes the case, so a lower-case mark is left exactly as it came.
        Assert.Equal("amd ryzen (r) 5700x", NameComparison.ForDisplay("amd ryzen (r) 5700x"));
        Assert.Equal("Intel Core i9-13900H", NameComparison.ForDisplay("Intel(R) Core(TM) i9-13900H"));

        // The comparison form upper-cases first, so the same mark has already become "(R)".
        Assert.Equal("AMD RYZEN 5700X", NameComparison.Normalize("amd ryzen (r) 5700x"));
    }
}
