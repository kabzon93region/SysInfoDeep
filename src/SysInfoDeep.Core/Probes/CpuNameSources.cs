using SysInfoDeep.Core.Native;

namespace SysInfoDeep.Core.Probes;

/// <summary>One source of the CPU name.</summary>
public sealed record CpuNameLevel(string Source, string Name, string Note)
{
    public bool Available => !string.IsNullOrWhiteSpace(Name);
}

/// <summary>CPU name collected from all available levels plus the mismatch matrix.</summary>
public sealed record CpuNameReport
{
    public required IReadOnlyList<CpuNameLevel> Levels { get; init; }
    public required string ClaimedName { get; init; }
    public required string ClaimedSource { get; init; }
    public required string CpuidName { get; init; }

    /// <summary>Levels whose model tokens disagree with the CPUID brand string.</summary>
    public required IReadOnlyList<string> Mismatches { get; init; }

    /// <summary>Core count reported by Windows (used when a hypervisor rewrites CPUID topology).</summary>
    public int? OsCores { get; init; }

    /// <summary>Logical processor count reported by Windows.</summary>
    public int? OsThreads { get; init; }

    public int? SmbiosCores { get; init; }

    public int? SmbiosThreads { get; init; }
}

/// <summary>
/// Collects the CPU name from four independent levels (FR-004):
/// CPUID brand, registry ProcessorNameString, WMI Win32_Processor and SMBIOS Type 4.
/// </summary>
public static class CpuNameSources
{
    public const string CpuidSource = "CPUID (сам процессор)";
    public const string RegistrySource = "Реестр Windows";
    public const string WmiSource = "WMI";
    public const string SmbiosSource = "SMBIOS (прошивка)";

    public static CpuNameReport Collect(CpuIdentity identity)
    {
        var levels = new List<CpuNameLevel>
        {
            new(CpuidSource, NameComparison.ForDisplay(identity.BrandString),
                identity.BrandString.Length == 0 ? "процессор не отдал строку имени" : "прямой запрос к процессору"),
        };

        string registryName = RegistryProbe.ReadLocalMachineString(
            @"HARDWARE\DESCRIPTION\System\CentralProcessor\0", "ProcessorNameString");
        levels.Add(new CpuNameLevel(RegistrySource, NameComparison.ForDisplay(registryName),
            registryName.Length == 0 ? "ключ реестра недоступен" : @"HKLM\HARDWARE\DESCRIPTION\System\CentralProcessor\0"));

        var wmi = Wmi.QueryFirst("SELECT Name, NumberOfCores, NumberOfLogicalProcessors FROM Win32_Processor");
        string wmiName = wmi is not null && wmi.TryGetValue("Name", out var value) ? value : string.Empty;
        levels.Add(new CpuNameLevel(WmiSource, NameComparison.ForDisplay(wmiName),
            wmiName.Length == 0 ? "WMI недоступен или служба не отвечает" : "Win32_Processor.Name"));

        var (smbiosName, smbiosCores, smbiosThreads) = ReadSmbiosProcessor();
        levels.Add(new CpuNameLevel(SmbiosSource, NameComparison.ForDisplay(smbiosName),
            smbiosName.Length == 0 ? "нет таблицы SMBIOS или нет прав" : "Type 4, ProcessorVersion"));

        string cpuidName = NameComparison.ForDisplay(identity.BrandString);
        var mismatches = new List<string>();
        foreach (var level in levels.Skip(1).Where(l => l.Available))
        {
            if (!NameComparison.SharesModelToken(cpuidName, level.Name))
            {
                mismatches.Add($"{level.Source}: «{level.Name}»");
            }
        }

        // The registry string is what the buyer sees in "System properties", so it is the claim.
        var claimedLevel = levels.FirstOrDefault(l => l.Source == RegistrySource && l.Available)
            ?? levels.FirstOrDefault(l => l.Source == WmiSource && l.Available)
            ?? levels[0];

        int? osCores = null;
        int? osThreads = null;
        if (wmi is not null)
        {
            if (int.TryParse(wmi.GetValueOrDefault("NumberOfCores"), out int cores) && cores > 0)
            {
                osCores = cores;
            }

            if (int.TryParse(wmi.GetValueOrDefault("NumberOfLogicalProcessors"), out int threads) && threads > 0)
            {
                osThreads = threads;
            }
        }

        return new CpuNameReport
        {
            Levels = levels,
            ClaimedName = claimedLevel.Name,
            ClaimedSource = claimedLevel.Source,
            CpuidName = cpuidName,
            Mismatches = mismatches,
            OsCores = osCores,
            OsThreads = osThreads,
            SmbiosCores = smbiosCores,
            SmbiosThreads = smbiosThreads,
        };
    }

    private static (string Name, int? Cores, int? Threads) ReadSmbiosProcessor()
    {
        if (!SmbiosReader.TryRead(out var structures, out _))
        {
            return (string.Empty, null, null);
        }

        var processor = SmbiosReader.First(structures, 4);
        if (processor is null)
        {
            return (string.Empty, null, null);
        }

        // Type 4 formatted area starts after the 4-byte header: socket(1) at 0x04,
        // manufacturer string index at 0x07, version string index at 0x10,
        // Core Count (byte) at 0x23, Thread Count (byte) at 0x25.
        string version = processor.GetString(0x10 - 4);
        string manufacturer = processor.GetString(0x07 - 4);
        string name = version.Length == 0
            ? string.Empty
            : manufacturer.Length > 0 && !version.Contains(manufacturer, StringComparison.OrdinalIgnoreCase)
                ? $"{manufacturer} {version}"
                : version;

        // SMBIOS 3.6+ Type 4: Core Count is a BYTE at 0x23, Core Enabled a BYTE at 0x24 and
        // Thread Count a BYTE at 0x25. 0xFF means "see Core Count 2 (WORD 0x2A) / Thread Count 2
        // (WORD 0x2E)"; 0x28 holds Processor Family 2 since 3.6, so the extended counters moved.
        int cores = processor.GetByte(0x23 - 4);
        int threads = processor.GetByte(0x25 - 4);
        if (cores == 0xFF)
        {
            cores = processor.GetWord(0x2A - 4);
        }

        if (threads == 0xFF)
        {
            threads = processor.GetWord(0x2E - 4);
        }

        return (name, cores > 0 ? cores : null, threads > 0 ? threads : null);
    }
}
