using SysInfoDeep.Core.Analysis;
using SysInfoDeep.Core.Models;
using SysInfoDeep.Core.Sku;
using Xunit;

namespace SysInfoDeep.Tests;

/// <summary>
/// CPU verdict scenarios (FR-005, SC-002): genuine hardware passes, a faked marketing name and a
/// spoofed brand string are caught by the CPUID signature, cache and core count.
/// </summary>
public sealed class CpuAnalyzerTests
{
    [Fact]
    public void GenuineRyzen5700X_IsOk()
    {
        var identity = TestData.Cpu();
        var names = TestData.Names("AMD Ryzen 7 5700X 8-Core Processor");

        var finding = CpuAnalyzer.Analyze(identity, names, SkuDatabase.Default);

        Assert.Equal(Verdict.Ok, finding.Verdict);
        Assert.Contains("5700X", finding.Claimed);
    }

    [Fact]
    public void ClaimedI9_OnJasperLake_IsFake()
    {
        // Chuwi-style case: the registry and WMI say i9-13900H, the chip is a 4-core Jasper Lake.
        var identity = TestData.Cpu(
            vendor: "GenuineIntel",
            family: 6,
            model: 156,
            brand: "Intel(R) Celeron(R) N5095 @ 2.00GHz",
            cores: 4,
            threads: 4,
            l3: 4_194_304);

        var names = TestData.Names(
            "Intel(R) Core(TM) i9-13900H CPU @ 2.60GHz",
            cpuid: "Intel(R) Celeron(R) N5095 @ 2.00GHz",
            wmi: "Intel(R) Core(TM) i9-13900H CPU @ 2.60GHz",
            smbios: "Intel(R) Core(TM) i9-13900H");

        var finding = CpuAnalyzer.Analyze(identity, names, SkuDatabase.Default);

        Assert.Equal(Verdict.Fake, finding.Verdict);
        Assert.Contains("i9-13900H", finding.Claimed);
        Assert.Contains("4", finding.Summary);
        Assert.Contains(finding.Evidence, e => e.Source == "Расхождение имён");
    }

    [Fact]
    public void AmdBrandSpoof_IsFake()
    {
        // AMD brand string is writable through an MSR; the family/model stays genuine. Here the
        // brand string says Intel while the vendor is AMD: a hard contradiction.
        var identity = TestData.Cpu(brand: "Intel(R) Core(TM) i9-13900H", cores: 8, threads: 16);
        var names = TestData.Names("Intel(R) Core(TM) i9-13900H");

        var finding = CpuAnalyzer.Analyze(identity, names, SkuDatabase.Default);

        Assert.Equal(Verdict.Fake, finding.Verdict);
    }

    [Fact]
    public void ClaimedMobileName_OnDesktopSilicon_IsSuspicious()
    {
        var identity = TestData.Cpu(
            vendor: "AuthenticAMD",
            family: 25,
            model: 33,
            brand: "AMD Ryzen 7 7430U with Radeon Graphics",
            cores: 8,
            threads: 16,
            l3: 33_554_432);

        var names = TestData.Names("AMD Ryzen 7 7430U with Radeon Graphics");
        var finding = CpuAnalyzer.Analyze(identity, names, SkuDatabase.Default);

        Assert.True(finding.Verdict >= Verdict.Suspicious, "A mobile name on Vermeer silicon must not pass as OK.");
    }

    [Fact]
    public void ClaimedFlagshipOnWeakerAmdSilicon_IsFake()
    {
        // Brand string spoof: an 8-core Cezanne says it is a 12-core Ryzen 9 5900X.
        var identity = TestData.Cpu(
            vendor: "AuthenticAMD",
            family: 25,
            model: 80,
            brand: "AMD Ryzen 9 5900X 12-Core Processor",
            cores: 8,
            threads: 16,
            l3: 16_777_216);

        var names = TestData.Names("AMD Ryzen 9 5900X 12-Core Processor");
        var finding = CpuAnalyzer.Analyze(identity, names, SkuDatabase.Default);

        Assert.Equal(Verdict.Fake, finding.Verdict);
    }

    [Fact]
    public void HypervisorDowngradesCleanCpuToSuspicious()
    {
        var identity = TestData.Cpu(hypervisor: true);
        var names = TestData.Names("AMD Ryzen 7 5700X 8-Core Processor");

        var finding = CpuAnalyzer.Analyze(identity, names, SkuDatabase.Default);

        Assert.Equal(Verdict.Suspicious, finding.Verdict);
        Assert.Contains("гипервизор", finding.Summary, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void MicrosoftHypervisorIsNormalButAddsLimitation()
    {
        // EC-001 (owner amendment, 2026-12-03): VBS/Hyper-V is a normal Windows configuration,
        // so the verdict stays OK and the report carries the "checked under virtualization" note.
        var identity = TestData.Cpu(hypervisor: true, hypervisorVendor: "Microsoft Hv");
        var names = TestData.Names("AMD Ryzen 7 5700X 8-Core Processor");

        var finding = CpuAnalyzer.Analyze(identity, names, SkuDatabase.Default);

        Assert.Equal(Verdict.Ok, finding.Verdict);
        Assert.Contains(finding.Limitations, item => item.Contains("Hyper-V", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void ForeignHypervisorNeverGivesFake()
    {
        // EC-001: inside a VM the data can be rewritten, so a cache contradiction is reported as
        // SUSPICIOUS, never FAKE.
        var identity = TestData.Cpu(hypervisor: true, hypervisorVendor: "KVMKVMKVM", l3: 4_194_304);
        var names = TestData.Names("AMD Ryzen 7 5700X 8-Core Processor");

        var finding = CpuAnalyzer.Analyze(identity, names, SkuDatabase.Default);

        Assert.Equal(Verdict.Suspicious, finding.Verdict);
        Assert.Contains("понижен", finding.Summary, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("без виртуализации", finding.Summary, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void MicrosoftHypervisorKeepsFakeVerdict()
    {
        // EC-001 amendment: VBS is the normal Windows setup, so real contradictions still matter.
        var identity = TestData.Cpu(hypervisor: true, hypervisorVendor: "Microsoft Hv", l3: 4_194_304);
        var names = TestData.Names("AMD Ryzen 7 5700X 8-Core Processor");

        var finding = CpuAnalyzer.Analyze(identity, names, SkuDatabase.Default);

        Assert.Equal(Verdict.Fake, finding.Verdict);
        Assert.Contains(finding.Limitations, item => item.Contains("Hyper-V", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void UnknownSignatureWithoutClaim_IsOkWithLimitation()
    {
        var identity = TestData.Cpu(vendor: "GenuineIntel", family: 6, model: 999, brand: "Intel(R) Xeon(R) Test", cores: 6, threads: 12, l3: 12_582_912);
        var names = TestData.Names("Intel(R) Xeon(R) Test");

        var finding = CpuAnalyzer.Analyze(identity, names, SkuDatabase.Default);

        Assert.Equal(Verdict.Ok, finding.Verdict);
        Assert.True(finding.Limited);
    }

    [Fact]
    public void GenuineXeonE52673v3_IsOkAndKnownToTheBase()
    {
        // SERVANT report (2026-12-03): 12 cores, 24 threads, 30 MB L3, Haswell-EP.
        var identity = TestData.Cpu(
            vendor: "GenuineIntel",
            family: 6,
            model: 63,
            brand: "Intel(R) Xeon(R) CPU E5-2673 v3 @ 2.40GHz",
            cores: 12,
            threads: 24,
            l3: 31_457_280);
        var names = TestData.Names("Intel(R) Xeon(R) CPU E5-2673 v3 @ 2.40GHz");

        var finding = CpuAnalyzer.Analyze(identity, names, SkuDatabase.Default);

        Assert.Equal(Verdict.Ok, finding.Verdict);
        Assert.Contains("Haswell-EP", finding.Actual);
        Assert.DoesNotContain(finding.Limitations, item => item.Contains("нет в офлайн-базе", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void ChuwiFake_LucienneSiliconClaiming7430U_IsFake()
    {
        // Chuwi/Ninkear case: BIOS rewrites the brand string to Ryzen 7 7430U, the silicon is
        // Lucienne (family 23h model 68h) with 8 MB L3 instead of 16 MB.
        var identity = TestData.Cpu(
            vendor: "AuthenticAMD",
            family: 23,
            model: 104,
            brand: "AMD Ryzen 7 7430U with Radeon Graphics",
            cores: 6,
            threads: 12,
            l3: 8_388_608);
        var names = TestData.Names("AMD Ryzen 7 7430U with Radeon Graphics");

        var finding = CpuAnalyzer.Analyze(identity, names, SkuDatabase.Default);

        Assert.Equal(Verdict.Fake, finding.Verdict);
        Assert.Contains("7430U", finding.Claimed);
    }

    [Fact]
    public void GenuineLucienne5500U_IsOk()
    {
        var identity = TestData.Cpu(
            vendor: "AuthenticAMD",
            family: 23,
            model: 104,
            brand: "AMD Ryzen 5 5500U with Radeon Graphics",
            cores: 6,
            threads: 12,
            l3: 8_388_608);
        var names = TestData.Names("AMD Ryzen 5 5500U with Radeon Graphics");

        var finding = CpuAnalyzer.Analyze(identity, names, SkuDatabase.Default);

        Assert.Equal(Verdict.Ok, finding.Verdict);
        Assert.Contains("Lucienne", finding.Actual);
    }

    [Fact]
    public void PremiumNameOnAtomSilicon_EvenWhenSkuIsNotInClaims_IsFake()
    {
        // i7-1160G7 is not listed in the claims table, but "i7" alone is a promise the Atom-class
        // silicon cannot keep: the class is inferred from the name.
        var identity = TestData.Cpu(
            vendor: "GenuineIntel",
            family: 6,
            model: 156,
            brand: "Intel(R) Core(TM) i7-1160G7 CPU @ 2.10GHz",
            cores: 4,
            threads: 8,
            l3: 4_194_304);
        var names = TestData.Names("Intel(R) Core(TM) i7-1160G7 CPU @ 2.10GHz");

        var finding = CpuAnalyzer.Analyze(identity, names, SkuDatabase.Default);

        Assert.Equal(Verdict.Fake, finding.Verdict);
        Assert.Contains("Jasper Lake", finding.Summary);
    }

    [Fact]
    public void UnderHypervisor_ThreadCountComesFromWindows()
    {
        // SERVANT report: CPUID claimed 32 threads for a 24-thread Xeon because of the hypervisor.
        var identity = TestData.Cpu(
            vendor: "GenuineIntel",
            family: 6,
            model: 63,
            brand: "Intel(R) Xeon(R) CPU E5-2673 v3 @ 2.40GHz",
            cores: 12,
            threads: 32,
            l3: 31_457_280,
            hypervisor: true,
            hypervisorVendor: "Microsoft Hv");
        var names = TestData.Names("Intel(R) Xeon(R) CPU E5-2673 v3 @ 2.40GHz") with
        {
            OsCores = 12,
            OsThreads = 24,
        };

        var finding = CpuAnalyzer.Analyze(identity, names, SkuDatabase.Default);

        Assert.Contains("24 поток", finding.Actual);
        Assert.DoesNotContain("32 поток", finding.Actual);
    }
}
