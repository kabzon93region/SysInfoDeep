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
}
