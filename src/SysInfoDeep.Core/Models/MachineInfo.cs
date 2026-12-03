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
            if (serial.Length == 0 || serial.Equals("To be filled by O.E.M.", StringComparison.OrdinalIgnoreCase))
            {
                return HostName;
            }

            var suffix = serial.Length > 6 ? serial[^6..] : serial;
            var safe = new string(suffix.Where(char.IsLetterOrDigit).ToArray());
            return safe.Length == 0 ? HostName : $"{HostName}-{safe}";
        }
    }
}
