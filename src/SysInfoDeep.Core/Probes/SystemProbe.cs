using System.Runtime.InteropServices;
using System.Text;
using SysInfoDeep.Core.Models;
using SysInfoDeep.Core.Native;

namespace SysInfoDeep.Core.Probes;

/// <summary>Collects machine identity for the report header (FR-017, FR-018).</summary>
public static class SystemProbe
{
    private const string BiosKey = @"HARDWARE\DESCRIPTION\System\BIOS";
    private const string WindowsKey = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion";

    public static MachineInfo Read(string toolVersion)
    {
        var bios = RegistryProbe.ReadLocalMachineValues(BiosKey);
        var windows = RegistryProbe.ReadLocalMachineValues(WindowsKey);

        string osName = BuildOsName(windows);
        string osVersion = BuildOsVersion(windows);

        var computerSystem = Wmi.QueryFirst("SELECT Manufacturer, Model, SystemFamily FROM Win32_ComputerSystem");
        var biosObject = Wmi.QueryFirst("SELECT SMBIOSBIOSVersion, SerialNumber, Manufacturer FROM Win32_BIOS");

        string manufacturer = FirstNonEmpty(
            bios.GetValueOrDefault("SystemManufacturer"),
            computerSystem?.GetValueOrDefault("Manufacturer"));

        string model = FirstNonEmpty(
            bios.GetValueOrDefault("SystemProductName"),
            computerSystem?.GetValueOrDefault("Model"));

        string biosVersion = FirstNonEmpty(
            bios.GetValueOrDefault("BIOSVersion"),
            biosObject?.GetValueOrDefault("SMBIOSBIOSVersion"));

        string biosSerial = FirstNonEmpty(
            bios.GetValueOrDefault("SystemSerialNumber"),
            biosObject?.GetValueOrDefault("SerialNumber"));

        string boardSerial = bios.TryGetValue("BaseBoardSerialNumber", out var boardValue) ? boardValue : string.Empty;

        return new MachineInfo
        {
            HostName = Environment.MachineName,
            OsName = osName,
            OsVersion = osVersion,
            Architecture = RuntimeInformation.OSArchitecture.ToString(),
            Manufacturer = manufacturer,
            Model = model,
            BiosVersion = biosVersion,
            BiosSerial = biosSerial,
            BoardSerial = boardSerial,
            ProcessorIdentifier = Environment.GetEnvironmentVariable("PROCESSOR_IDENTIFIER")?.Trim() ?? string.Empty,
            IsElevated = Elevation.IsElevated(),
            UserName = Elevation.CurrentUserName(),
            ToolVersion = toolVersion,
            RuntimeVersion = RuntimeInformation.FrameworkDescription,
        };
    }

    private static string BuildOsName(IReadOnlyDictionary<string, string> windows)
    {
        string product = windows.GetValueOrDefault("ProductName") ?? string.Empty;
        if (product.Length == 0)
        {
            var os = Wmi.QueryFirst("SELECT Caption FROM Win32_OperatingSystem");
            product = os?.GetValueOrDefault("Caption") ?? "Windows";
        }

        // Windows 11 still reports "Windows 10" in ProductName; the build number is authoritative.
        int build = ParseInt(windows.GetValueOrDefault("CurrentBuildNumber"));
        if (build >= 22000 && product.Contains("Windows 10", StringComparison.OrdinalIgnoreCase))
        {
            product = product.Replace("Windows 10", "Windows 11", StringComparison.OrdinalIgnoreCase);
        }

        return product;
    }

    private static string BuildOsVersion(IReadOnlyDictionary<string, string> windows)
    {
        string display = windows.GetValueOrDefault("DisplayVersion") ?? string.Empty;
        string build = windows.GetValueOrDefault("CurrentBuildNumber") ?? Environment.OSVersion.Version.Build.ToString();
        string ubr = windows.GetValueOrDefault("UBR") ?? string.Empty;

        var builder = new StringBuilder();
        if (display.Length > 0)
        {
            builder.Append(display).Append(" (");
        }

        builder.Append("сборка ").Append(build);
        if (ubr.Length > 0)
        {
            builder.Append('.').Append(ubr);
        }

        if (display.Length > 0)
        {
            builder.Append(')');
        }

        return builder.ToString();
    }

    private static string FirstNonEmpty(params string?[] values) =>
        values.FirstOrDefault(v => !string.IsNullOrWhiteSpace(v))?.Trim() ?? string.Empty;

    private static int ParseInt(string? value) => int.TryParse(value, out int result) ? result : 0;
}
