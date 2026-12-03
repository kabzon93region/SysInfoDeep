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
}
