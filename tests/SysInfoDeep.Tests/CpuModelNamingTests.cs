using SysInfoDeep.Core.Analysis;
using SysInfoDeep.Core.Models;
using SysInfoDeep.Core.Probes;
using SysInfoDeep.Core.Sku;
using Xunit;

namespace SysInfoDeep.Tests;

/// <summary>
/// Naming the exact model (FR-005): the brand string written by the chip is the model, and when it
/// is blank or rewritten the family plus the core/clock table still narrows the chip down.
/// </summary>
public sealed class CpuModelNamingTests
{
    [Theory]
    [InlineData("Intel(R) Celeron(R) J4105 CPU @ 1.50GHz", "Intel Celeron J4105")]
    [InlineData("Intel(R) Celeron(R) N4020 CPU @ 1.10GHz", "Intel Celeron N4020")]
    [InlineData("Intel(R) Core(TM) i5-8250U CPU @ 1.60GHz", "Intel Core i5-8250U")]
    [InlineData("12th Gen Intel(R) Core(TM) i7-12700H", "Intel Core i7-12700H")]
    [InlineData("AMD Ryzen 7 5700X 8-Core Processor", "AMD Ryzen 7 5700X")]
    [InlineData("Intel(R) Xeon(R) CPU E5-2673 v3 @ 2.40GHz", "Intel Xeon E5-2673 v3")]
    [InlineData("", "")]
    public void ModelName_KeepsTheModelAndDropsTheNoise(string brand, string expected) =>
        Assert.Equal(expected, CpuBrandText.ModelName(brand));

    [Theory]
    [InlineData("Intel(R) Celeron(R) J4105 CPU @ 1.50GHz", 1500)]
    [InlineData("Intel(R) Core(TM) i7-12700H", 0)]
    [InlineData("AMD Ryzen 5 5500U with Radeon Graphics", 0)]
    [InlineData("Intel(R) Atom(TM) CPU N450 @ 1.66GHz", 1660)]
    [InlineData("", 0)]
    public void BaseFrequency_IsReadFromTheBrandString(string brand, int expected)
    {
        int? actual = CpuBrandText.BaseFrequencyMhz(brand);
        Assert.Equal(expected == 0 ? null : expected, actual);
    }

    [Theory]
    [InlineData(1500, "1,5 ГГц")]
    [InlineData(2000, "2 ГГц")]
    [InlineData(800, "800 МГц")]
    public void Frequency_IsPrintedTheWayAPersonReadsIt(int megahertz, string expected) =>
        Assert.Equal(expected, CpuBrandText.FormatFrequency(megahertz));

    [Fact]
    public void GeminiLakeFourCoresAt1500_IsJ4105OrJ5005()
    {
        var signature = SkuDatabase.Default.FindSignature("GenuineIntel", 6, 122);
        Assert.NotNull(signature);

        var candidates = CpuSkuResolver.Candidates(signature, 4, 4, 1500);

        Assert.Equal(new[] { "Celeron J4105", "Pentium Silver J5005" }, candidates.Select(c => c.Name));
    }

    [Fact]
    public void GeminiLakeTwoCoresAt1100_IsN4000orN4020()
    {
        var signature = SkuDatabase.Default.FindSignature("GenuineIntel", 6, 122);
        Assert.NotNull(signature);

        var candidates = CpuSkuResolver.Candidates(signature, 2, 2, 1100);

        Assert.Equal(new[] { "Celeron N4000", "Celeron N4020" }, candidates.Select(c => c.Name));
    }

    [Fact]
    public void GeminiLakeFourCoresAt2000_IsJ4125Only()
    {
        var signature = SkuDatabase.Default.FindSignature("GenuineIntel", 6, 122);
        Assert.NotNull(signature);

        var candidates = CpuSkuResolver.Candidates(signature, 4, 4, 2000);

        Assert.Single(candidates);
        Assert.Equal("Celeron J4125", candidates[0].Name);
    }

    [Fact]
    public void UnknownClock_StillNarrowsByCoreCount()
    {
        var signature = SkuDatabase.Default.FindSignature("GenuineIntel", 6, 122);
        Assert.NotNull(signature);

        var candidates = CpuSkuResolver.Candidates(signature, 4, 4, null);

        Assert.Equal(7, candidates.Count);
        Assert.All(candidates, c => Assert.Equal(4, c.Cores));
        Assert.Contains(candidates, c => c.Name == "Celeron J4105");
    }

    [Fact]
    public void GenuineGeminiLake_IsNamedByItsModel()
    {
        var identity = TestData.Cpu(
            vendor: "GenuineIntel",
            family: 6,
            model: 122,
            brand: "Intel(R) Celeron(R) J4105 CPU @ 1.50GHz",
            cores: 4,
            threads: 4,
            l3: 0);

        var finding = CpuAnalyzer.Analyze(identity, TestData.Names("Intel(R) Celeron(R) J4105 CPU @ 1.50GHz"), SkuDatabase.Default);

        Assert.Equal(Verdict.Ok, finding.Verdict);
        Assert.Contains("Celeron J4105", finding.Actual);
        Assert.Contains("Gemini Lake", finding.Actual);
        Assert.Contains("1,5 ГГц", finding.Actual);
        Assert.DoesNotContain("Goldmont Plus", finding.Actual);
        Assert.Contains(finding.Evidence, e => e.Source == "Справка" && e.Detail.Contains("UHD Graphics 600/605"));
    }

    [Fact]
    public void RewrittenBrandOnGeminiSilicon_StillShowsTheSilicon()
    {
        // A shop rewrites the name to an i9; the signature is a 4-core Gemini Lake. The "real"
        // line must never repeat the rewritten name back to the reader.
        var identity = TestData.Cpu(
            vendor: "GenuineIntel",
            family: 6,
            model: 122,
            brand: "Intel(R) Core(TM) i9-9900K CPU @ 3.60GHz",
            cores: 4,
            threads: 4,
            l3: 0);

        var finding = CpuAnalyzer.Analyze(identity, TestData.Names("Intel(R) Core(TM) i9-9900K CPU @ 3.60GHz"), SkuDatabase.Default);

        Assert.Equal(Verdict.Fake, finding.Verdict);
        Assert.DoesNotContain("9900K", finding.Actual);
        Assert.Contains("Gemini Lake", finding.Actual);
    }

    [Fact]
    public void BlankBrand_FallsBackToCandidates()
    {
        var identity = TestData.Cpu(
            vendor: "GenuineIntel",
            family: 6,
            model: 122,
            brand: string.Empty,
            cores: 4,
            threads: 4,
            l3: 0);

        var finding = CpuAnalyzer.Analyze(identity, TestData.Names("Intel(R) Celeron(R) J4105 CPU @ 1.50GHz"), SkuDatabase.Default);

        Assert.Contains(finding.Evidence, e => e.Source == "Подбор модели" && e.Detail.Contains("J4105"));
    }

    [Fact]
    public void EverySignatureCarriesFamilyFacts()
    {
        foreach (var signature in SkuDatabase.Default.CpuSignatures)
        {
            Assert.NotNull(signature.Details);
            Assert.False(string.IsNullOrWhiteSpace(signature.Details!.Codename), $"{signature.Name}: codename is empty");
            Assert.True(signature.Details.Year >= 2008, $"{signature.Name}: year {signature.Details.Year}");
        }
    }

    [Fact]
    public void EveryKnownModelFitsItsFamily()
    {
        foreach (var signature in SkuDatabase.Default.CpuSignatures.Where(s => s.Skus.Count > 0))
        {
            foreach (var sku in signature.Skus)
            {
                Assert.True(signature.CoresInRange(sku.Cores), $"{signature.Name}: {sku.Name} has {sku.Cores} cores");
                Assert.InRange(sku.Threads, signature.ThreadsMin, signature.ThreadsMax);
                Assert.True(sku.BaseMhz >= 800 && sku.BaseMhz <= 5000, $"{sku.Name}: clock {sku.BaseMhz}");
            }
        }
    }
}
