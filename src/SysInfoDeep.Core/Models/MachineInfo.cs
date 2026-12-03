namespace SysInfoDeep.Core.Models;

/// <summary>
/// Identity of the machine being checked. Serial numbers stay in the local report
/// only; they are never printed to the console and never committed.
/// </summary>
public sealed record MachineInfo
{
    public required string HostName { get; init; }
    public required string OsName { get; init; }
    public required string OsVersion { get; init; }
    public required string Architecture { get; init; }
    public string Manufacturer { get; init; } = string.Empty;
    public string Model { get; init; } = string.Empty;
    public string BiosVersion { get; init; } = string.Empty;
    public string BiosSerial { get; init; } = string.Empty;
    public string BoardSerial { get; init; } = string.Empty;
    public string ProcessorIdentifier { get; init; } = string.Empty;
    public required bool IsElevated { get; init; }
    public required string UserName { get; init; }
    public required string ToolVersion { get; init; }
    public required string RuntimeVersion { get; init; }

    /// <summary>Short machine identifier used in batch reports (hostname plus a serial suffix).</summary>
    public string ShortId
    {
        get
        {
            var serial = (BiosSerial ?? string.Empty).Trim();
            if (IsPlaceholderSerial(serial))
            {
                return HostName;
            }

            var suffix = serial.Length > 6 ? serial[^6..] : serial;
            var safe = new string(suffix.Where(char.IsLetterOrDigit).ToArray());
            return safe.Length == 0 ? HostName : $"{HostName}-{safe}";
        }
    }

    /// <summary>
    /// Firmware often ships a default DMI serial ("Default string", "To be filled by O.E.M.",
    /// "string" on Gigabyte boards). Such a value identifies nothing and must not name a report.
    /// </summary>
    private static bool IsPlaceholderSerial(string serial)
    {
        if (serial.Length == 0)
        {
            return true;
        }

        return PlaceholderSerials.Any(placeholder => serial.Equals(placeholder, StringComparison.OrdinalIgnoreCase));
    }

    private static readonly string[] PlaceholderSerials =
    {
        "to be filled by o.e.m.",
        "default string",
        "string",
        "system serial number",
        "chassis serial number",
        "none",
        "n/a",
        "not applicable",
        "0",
        "0123456789",
    };
}
