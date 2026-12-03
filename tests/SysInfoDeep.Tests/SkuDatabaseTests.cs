using SysInfoDeep.Core.Sku;
using Xunit;

namespace SysInfoDeep.Tests;

/// <summary>The embedded offline database must load and answer the questions the verdicts rely on (FR-005).</summary>
public sealed class SkuDatabaseTests
{
    [Fact]
    public void EmbeddedDatabaseLoads()
    {
        var database = SkuDatabase.Default;

        Assert.True(database.Version >= 1);
        Assert.NotEmpty(database.CpuSignatures);
        Assert.NotEmpty(database.CpuClaims);
        Assert.NotEmpty(database.Gpus);
    }

    [Fact]
    public void FindsJasperLakeBySignature()
    {
        var signature = SkuDatabase.Default.FindSignature("GenuineIntel", 6, 156);

        Assert.NotNull(signature);
        Assert.Contains("Jasper", signature!.Name, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(SkuClass.Low, signature.Class);
    }

    [Fact]
    public void FindsVermeerBySignature()
    {
        var signature = SkuDatabase.Default.FindSignature("AuthenticAMD", 25, 33);

        Assert.NotNull(signature);
        Assert.Contains("Vermeer", signature!.Name);
        Assert.True(signature.MentionsName("AMD Ryzen 7 5700X"));
    }

    [Fact]
    public void FindsClaimsForPopularFakeTargets()
    {
        var database = SkuDatabase.Default;

        var i9 = database.FindClaim("Intel(R) Core(TM) i9-13900H CPU @ 2.60GHz");
        var ryzen = database.FindClaim("AMD Ryzen 7 7430U with Radeon Graphics");

        Assert.NotNull(i9);
        Assert.NotNull(ryzen);
        Assert.True(i9!.MinCores >= 10);
        Assert.True(ryzen!.MinL3Bytes >= 8_388_608);
    }

    [Fact]
    public void FindsGpuByPciId()
    {
        var gpu = SkuDatabase.Default.FindGpu(0x10DE, 0x128B);

        Assert.NotNull(gpu);
        Assert.Contains("GT 710", gpu!.Name);
    }

    [Fact]
    public void UnknownIdsReturnNull()
    {
        var database = SkuDatabase.Default;

        Assert.Null(database.FindSignature("GenuineIntel", 6, 12345));
        Assert.Null(database.FindGpu(0xFFFF, 0xFFFF));
        Assert.Null(database.FindClaim("Totally Unknown CPU 9999X"));
    }

    [Fact]
    public void FindsHaswellEpXeonBySignatureAndPrefix()
    {
        var signature = SkuDatabase.Default.FindSignature("GenuineIntel", 6, 63);

        Assert.NotNull(signature);
        Assert.Contains("Haswell-EP", signature!.Name);
        Assert.True(signature.MentionsName("Intel(R) Xeon(R) CPU E5-2673 v3 @ 2.40GHz"));
        Assert.True(signature.MentionsName("Intel(R) Xeon(R) CPU E5-2680 v3 @ 2.50GHz"));
    }

    [Fact]
    public void RenoirIsFamily23NotFamily25()
    {
        var database = SkuDatabase.Default;

        var renoir = database.FindSignature("AuthenticAMD", 23, 96);

        Assert.NotNull(renoir);
        Assert.Contains("Renoir", renoir!.Name);
        Assert.Null(database.FindSignature("AuthenticAMD", 25, 96));
    }

    [Fact]
    public void LucienneAndCezanneAreSeparateFamilies()
    {
        var database = SkuDatabase.Default;

        var lucienne = database.FindSignature("AuthenticAMD", 23, 104);
        var cezanne = database.FindSignature("AuthenticAMD", 25, 80);

        Assert.NotNull(lucienne);
        Assert.NotNull(cezanne);
        Assert.True(lucienne!.MentionsName("AMD Ryzen 5 5500U with Radeon Graphics"));
        Assert.False(cezanne!.MentionsName("AMD Ryzen 5 5500U with Radeon Graphics"));
        Assert.True(cezanne.MentionsName("AMD Ryzen 7 5800U with Radeon Graphics"));
    }

    [Fact]
    public void PrefixAcceptsUnlistedSkuOfKnownFamily()
    {
        var kabyLake = SkuDatabase.Default.FindSignature("GenuineIntel", 6, 142);

        Assert.NotNull(kabyLake);
        // i5-7300U is not listed one by one, but it belongs to the same silicon family.
        Assert.True(kabyLake!.MentionsName("Intel(R) Core(TM) i5-7300U CPU @ 2.60GHz"));
        Assert.False(kabyLake.MentionsName("Intel(R) Core(TM) i7-1355U"));
    }

    [Fact]
    public void FindsRtx2060ByPciId()
    {
        var gpu = SkuDatabase.Default.FindGpu(0x10DE, 0x1F08);

        Assert.NotNull(gpu);
        Assert.Contains("RTX 2060", gpu!.Name);
    }

    [Fact]
    public void GpuIdsMatchTheirNames()
    {
        var database = SkuDatabase.Default;

        Assert.Contains("RTX 3060", database.FindGpu(0x10DE, 0x2504)!.Name);
        Assert.Contains("GTX 1650", database.FindGpu(0x10DE, 0x1F91)!.Name);
        Assert.Contains("UHD Graphics 620", database.FindGpu(0x8086, 0x5917)!.Name);
        Assert.Contains("Vega", database.FindGpu(0x1002, 0x15D8)!.Name);
    }

    [Fact]
    public void IntelMobileLineStartsAtFirstGeneration()
    {
        var database = SkuDatabase.Default;

        // 1st gen Core (Westmere mobile), 2nd gen, 3rd gen, and a 2025 part: the whole mobile line is known.
        Assert.NotNull(database.FindSignature("GenuineIntel", 6, 37));
        Assert.NotNull(database.FindSignature("GenuineIntel", 6, 42));
        Assert.NotNull(database.FindSignature("GenuineIntel", 6, 58));
        Assert.NotNull(database.FindSignature("GenuineIntel", 6, 141));
        Assert.NotNull(database.FindSignature("GenuineIntel", 6, 189));

        Assert.True(database.FindSignature("GenuineIntel", 6, 37)!.MentionsName("Intel(R) Core(TM) i5-560M CPU @ 2.67GHz"));
        Assert.True(database.FindSignature("GenuineIntel", 6, 60)!.MentionsName("Intel(R) Core(TM) i7-4610M CPU @ 3.00GHz"));
        Assert.True(database.FindSignature("GenuineIntel", 6, 141)!.MentionsName("Intel(R) Core(TM) i7-11800H @ 2.30GHz"));
    }

    [Theory]
    // A spread of real mobile parts from every generation: each name must be recognised by the
    // signature of its own silicon, so a genuine laptop is never reported as a contradiction.
    [InlineData(37, "Intel(R) Core(TM) i5-560M CPU @ 2.67GHz")]
    [InlineData(42, "Intel(R) Core(TM) i5-2430M CPU @ 2.40GHz")]
    [InlineData(58, "Intel(R) Core(TM) i7-3630QM CPU @ 2.40GHz")]
    [InlineData(60, "Intel(R) Core(TM) i7-4610M CPU @ 3.00GHz")]
    [InlineData(69, "Intel(R) Core(TM) i7-4500U CPU @ 1.80GHz")]
    [InlineData(61, "Intel(R) Core(TM) i7-5500U CPU @ 2.40GHz")]
    [InlineData(78, "Intel(R) Core(TM) i7-6500U CPU @ 2.50GHz")]
    [InlineData(94, "Intel(R) Core(TM) i7-6700HQ CPU @ 2.60GHz")]
    [InlineData(142, "Intel(R) Core(TM) i5-8250U CPU @ 1.60GHz")]
    [InlineData(142, "Intel(R) Pentium(R) Gold 4415U CPU @ 2.30GHz")]
    [InlineData(158, "Intel(R) Core(TM) i7-8750H CPU @ 2.20GHz")]
    [InlineData(158, "Intel(R) Xeon(R) E3-1505M v6 @ 3.00GHz")]
    [InlineData(126, "Intel(R) Core(TM) i7-1065G7 CPU @ 1.30GHz")]
    [InlineData(166, "Intel(R) Core(TM) i5-10210U CPU @ 1.60GHz")]
    [InlineData(165, "Intel(R) Core(TM) i7-10750H CPU @ 2.60GHz")]
    [InlineData(140, "Intel(R) Core(TM) i7-1165G7 @ 2.80GHz")]
    [InlineData(141, "Intel(R) Core(TM) i7-11800H @ 2.30GHz")]
    [InlineData(154, "12th Gen Intel(R) Core(TM) i7-12700H")]
    [InlineData(186, "13th Gen Intel(R) Core(TM) i9-13900H")]
    [InlineData(190, "Intel(R) N100")]
    [InlineData(172, "Intel(R) Core(TM) Ultra 7 155H")]
    [InlineData(189, "Intel(R) Core(TM) Ultra 7 258V")]
    public void RealMobileCpuNameBelongsToItsSiliconFamily(int model, string name)
    {
        var signature = SkuDatabase.Default.FindSignature("GenuineIntel", 6, model);

        Assert.NotNull(signature);
        Assert.True(signature!.MentionsName(name), $"{name} not recognised by {signature.Name}");
    }

    [Fact]
    public void IntelIntegratedGraphicsAreCoveredExhaustively()
    {
        var database = SkuDatabase.Default;
        int intel = database.Gpus.Count(gpu => gpu.Vendor == "Intel");

        Assert.True(intel >= 300, $"expected the full Intel display list, got {intel}");
        Assert.Contains("HD Graphics 520", database.FindGpu(0x8086, 0x1916)!.Name);
        Assert.Contains("UHD", database.FindGpu(0x8086, 0x4E71)!.Name);
        Assert.Contains("Iris", database.FindGpu(0x8086, 0x8A56)!.Name);
        // Integrated graphics share system memory, so the database must not claim a VRAM figure.
        Assert.Equal(0, database.FindGpu(0x8086, 0x1916)!.VramBytes);
    }
}
