using System.Runtime.InteropServices;
using SysInfoDeep.Core.Native;

namespace SysInfoDeep.Core.Probes;

/// <summary>One installed memory module.</summary>
public sealed record RamModule(string Locator, long SizeBytes, string Manufacturer, string PartNumber, int SpeedMhz, string MemoryType);

/// <summary>
/// RAM as seen by three independent levels (FR-007): what Windows can use
/// (GlobalMemoryStatusEx), what the firmware says is installed
/// (GetPhysicallyInstalledSystemMemory) and what the module table says (SMBIOS Type 17 / WMI).
/// </summary>
public sealed record RamReport
{
    /// <summary>Memory Windows can actually use.</summary>
    public required long AvailableToOsBytes { get; init; }

    /// <summary>Memory installed according to the firmware.</summary>
    public required long InstalledBytes { get; init; }

    public required IReadOnlyList<RamModule> Modules { get; init; }
    public required bool SmbiosAvailable { get; init; }
    public string ModuleSource { get; init; } = string.Empty;
    public required IReadOnlyList<string> Limitations { get; init; }

    public long ModuleTotalBytes => Modules.Sum(m => m.SizeBytes);

    /// <summary>Installed minus usable: memory reserved by firmware and the iGPU.</summary>
    public long ReservedBytes => InstalledBytes > 0 && AvailableToOsBytes > 0 ? InstalledBytes - AvailableToOsBytes : 0;
}

/// <summary>Reads the memory facts; no judgement here (that belongs to RamAnalyzer).</summary>
public static class RamProbe
{
    public static RamReport Read()
    {
        var limitations = new List<string>();

        long availableToOs = 0;
        var memoryStatus = new Win32Native.MemoryStatusEx { Length = (uint)Marshal.SizeOf<Win32Native.MemoryStatusEx>() };
        if (Win32Native.GlobalMemoryStatusEx(ref memoryStatus))
        {
            availableToOs = (long)memoryStatus.TotalPhys;
        }
        else
        {
            limitations.Add("GlobalMemoryStatusEx не ответил: объём доступной памяти неизвестен.");
        }

        long installed = 0;
        if (Win32Native.GetPhysicallyInstalledSystemMemory(out ulong installedKb))
        {
            installed = (long)installedKb * 1024;
        }
        else
        {
            limitations.Add("GetPhysicallyInstalledSystemMemory не ответил: прошивка не отдала объём установленной памяти.");
        }

        var (modules, source, smbiosAvailable) = ReadModules(limitations);

        return new RamReport
        {
            AvailableToOsBytes = availableToOs,
            InstalledBytes = installed,
            Modules = modules,
            SmbiosAvailable = smbiosAvailable,
            ModuleSource = source,
            Limitations = limitations,
        };
    }

    private static (IReadOnlyList<RamModule> Modules, string Source, bool SmbiosAvailable) ReadModules(List<string> limitations)
    {
        if (SmbiosReader.TryRead(out var structures, out string smbiosError))
        {
            var modules = structures.Where(s => s.Type == 17)
                .Select(FromSmbios)
                .Where(m => m.SizeBytes > 0)
                .ToList();
            if (modules.Count > 0)
            {
                return (modules, "SMBIOS Type 17", true);
            }

            limitations.Add("SMBIOS прочитан, но модули памяти в нём не описаны.");
        }
        else
        {
            limitations.Add(smbiosError);
        }

        var rows = Wmi.Query("SELECT DeviceLocator, Capacity, Manufacturer, PartNumber, Speed, SMBIOSMemoryType FROM Win32_PhysicalMemory");
        var wmiModules = new List<RamModule>();
        foreach (var row in rows)
        {
            long capacity = ParseLong(row.GetValueOrDefault("Capacity"));
            if (capacity <= 0)
            {
                continue;
            }

            wmiModules.Add(new RamModule(
                row.GetValueOrDefault("DeviceLocator") ?? string.Empty,
                capacity,
                row.GetValueOrDefault("Manufacturer") ?? string.Empty,
                row.GetValueOrDefault("PartNumber") ?? string.Empty,
                (int)ParseLong(row.GetValueOrDefault("Speed")),
                MemoryTypeName(ParseLong(row.GetValueOrDefault("SMBIOSMemoryType")))));
        }

        if (wmiModules.Count > 0)
        {
            return (wmiModules, "WMI Win32_PhysicalMemory", false);
        }

        limitations.Add("Список модулей памяти недоступен (нет SMBIOS и WMI не ответил).");
        return (Array.Empty<RamModule>(), "нет данных", false);
    }

    private static RamModule FromSmbios(SmbiosStructure structure)
    {
        // Type 17 offsets are relative to the structure start; the formatted area starts at 0x04.
        int sizeOffset = 0x0C - 4;
        long size = structure.GetWord(sizeOffset);
        if (size == 0x7FFF)
        {
            size = structure.GetDword(0x1C - 4);
        }
        else if (size != 0)
        {
            size &= 0x7FFF;
        }

        long bytes = size > 0 && size < 0x7FFF ? size * 1024L * 1024L : size;
        int speed = structure.GetWord(0x15 - 4);
        byte type = structure.GetByte(0x12 - 4);

        // Firmware names slots "DIMM 1" inside every channel, so the channel (Bank Locator)
        // is what tells two installed modules apart.
        string device = structure.GetString(0x10 - 4);
        string bank = structure.GetString(0x11 - 4);
        string locator = bank.Length > 0 && device.Length > 0
            ? $"{bank} / {device}"
            : device.Length > 0 ? device : bank;

        return new RamModule(
            locator,
            bytes,
            structure.GetString(0x17 - 4),
            structure.GetString(0x1A - 4),
            speed,
            MemoryTypeName(type));
    }

    private static string MemoryTypeName(long type) => type switch
    {
        20 => "DDR",
        21 => "DDR2",
        22 => "DDR2 FB-DIMM",
        24 => "DDR3",
        26 => "DDR4",
        27 => "LPDDR",
        28 => "LPDDR2",
        29 => "LPDDR3",
        30 => "LPDDR4",
        34 => "DDR5",
        35 => "LPDDR5",
        0 => "неизвестно",
        _ => "тип " + type,
    };

    private static long ParseLong(string? value) =>
        long.TryParse(value, out long result) ? result : 0;
}
