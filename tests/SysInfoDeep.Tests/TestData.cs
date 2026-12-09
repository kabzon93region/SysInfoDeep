using SysInfoDeep.Core.Models;
using SysInfoDeep.Core.Probes;
using SysInfoDeep.Core.Sku;
using SysInfoDeep.Core.Storage;

namespace SysInfoDeep.Tests;

/// <summary>Builders for the immutable records used by tests.</summary>
internal static class TestData
{
    public static CpuIdentity Cpu(
        string vendor = "AuthenticAMD",
        int family = 25,
        int model = 33,
        int stepping = 0,
        string brand = "AMD Ryzen 7 5700X 8-Core Processor",
        int cores = 8,
        int threads = 16,
        long l3 = 33554432,
        bool hypervisor = false,
        string hypervisorVendor = "KVMKVMKVM")
    {
        var caches = new List<CpuCacheLevel>();
        if (l3 > 0)
        {
            caches.Add(new CpuCacheLevel(3, "объединённый", l3, 8));
        }

        return new CpuIdentity
        {
            Vendor = vendor,
            Family = family,
            Model = model,
            Stepping = stepping,
            BrandString = brand,
            MaxBasicLeaf = 0x10,
            MaxExtendedLeaf = 0x80000020,
            HypervisorPresent = hypervisor,
            HypervisorVendor = hypervisor ? hypervisorVendor : string.Empty,
            LogicalProcessors = threads,
            PhysicalCores = cores,
            Caches = caches,
            Features = new Dictionary<string, bool> { ["SSE2"] = true, ["AVX2"] = true },
        };
    }

    public static CpuNameReport Names(
        string claimed,
        string cpuid = "",
        string wmi = "",
        string smbios = "",
        int? osCores = null,
        int? osThreads = null,
        int? smbiosCores = null,
        int? smbiosThreads = null)
    {
        var cpuidName = string.IsNullOrWhiteSpace(cpuid) ? claimed : cpuid;
        var levels = new List<CpuNameLevel>
        {
            new(CpuNameSources.CpuidSource, cpuidName, string.Empty),
            new(CpuNameSources.RegistrySource, claimed, string.Empty),
        };

        var mismatches = new List<string>();
        foreach (var (source, name) in new[]
                 {
                     (CpuNameSources.RegistrySource, claimed),
                     (CpuNameSources.WmiSource, wmi),
                     (CpuNameSources.SmbiosSource, smbios),
                 })
        {
            if (!string.IsNullOrWhiteSpace(name) && !NameComparison.SharesModelToken(cpuidName, name))
            {
                mismatches.Add($"{source}: «{name}»");
            }
        }

        return new CpuNameReport
        {
            Levels = levels,
            ClaimedName = claimed,
            ClaimedSource = CpuNameSources.RegistrySource,
            CpuidName = cpuidName,
            Mismatches = mismatches,
            OsCores = osCores,
            OsThreads = osThreads,
            SmbiosCores = smbiosCores,
            SmbiosThreads = smbiosThreads,
        };
    }

    public static RamReport Ram(long installed, long usable, int modules = 2, long moduleSize = 0)
    {
        long size = moduleSize > 0 ? moduleSize : modules > 0 ? installed / modules : 0;
        var list = Enumerable.Range(0, modules)
            .Select(i => new RamModule($"DIMM{i}", size, "Kingston", "KVR", 3200, "DDR4"))
            .ToList();

        return new RamReport
        {
            InstalledBytes = installed,
            AvailableToOsBytes = usable,
            Modules = list,
            SmbiosAvailable = true,
            ModuleSource = "SMBIOS Type 17",
            Limitations = Array.Empty<string>(),
        };
    }

    public static DiskInfo Disk(
        int number = 1,
        string model = "Fake SSD 2TB",
        string bus = "USB",
        long size = 2_000_398_934_016,
        bool system = false,
        CapacityProbeResult? probe = null,
        string protection = "")
    {
        return new DiskInfo
        {
            Number = number,
            Model = model,
            Serial = "TEST0001",
            Firmware = "1.0",
            Bus = bus,
            SizeBytes = size,
            IsSystemDisk = system,
            Protection = protection,
            Volumes = new[] { "E:\\" },
            Probe = probe,
        };
    }

    public static Passport Passport(params ComponentFinding[] findings)
    {
        var machine = new MachineInfo
        {
            HostName = "TEST-LAPTOP",
            OsName = "Windows 10 Pro",
            OsVersion = "22H2 (сборка 19045.3803)",
            Architecture = "X64",
            Manufacturer = "TestVendor",
            Model = "TestModel",
            BiosVersion = "1.0",
            BiosSerial = "SN123456",
            IsElevated = true,
            UserName = "TEST\\user",
            ToolVersion = "0.1.0-test",
            RuntimeVersion = ".NET 8.0.0",
        };

        return new Passport
        {
            Machine = machine,
            StartedAt = new DateTimeOffset(2026, 12, 3, 12, 0, 0, TimeSpan.FromHours(3)),
            FinishedAt = new DateTimeOffset(2026, 12, 3, 12, 0, 30, TimeSpan.FromHours(3)),
            Findings = findings,
        };
    }

    public static ComponentFinding Finding(ComponentId component, Verdict verdict) => new()
    {
        Component = component,
        Title = component switch
        {
            ComponentId.Cpu => "Процессор",
            ComponentId.Ram => "Оперативная память",
            ComponentId.Storage => "Накопитель",
            _ => "Видеокарта",
        },
        Verdict = verdict,
        Claimed = "заявлено",
        Actual = "реально",
        Summary = "краткий вывод",
        Evidence = new[] { new Evidence("тест", "улика") },
    };
}
