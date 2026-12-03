namespace SysInfoDeep.Core.Storage;

/// <summary>Result of a real-capacity probe performed by the bundled FlashTester (FR-011).</summary>
public sealed record CapacityProbeResult
{
    /// <summary>FlashTester status: ok, fake, defective, read-only, unreliable, refused, error, cancelled.</summary>
    public required string Status { get; init; }

    /// <summary>Plain-language sentence from FlashTester.</summary>
    public required string Headline { get; init; }

    public required long ClaimedBytes { get; init; }

    /// <summary>Estimated capacity that really stores data.</summary>
    public required long UsableBytes { get; init; }

    /// <summary>Wraparound period when the drive repeats itself.</summary>
    public long? ModuleBytes { get; init; }

    public double Seconds { get; init; }

    public bool ReadOnly { get; init; }

    public IReadOnlyList<string> Details { get; init; } = Array.Empty<string>();

    public IReadOnlyList<string> Warnings { get; init; } = Array.Empty<string>();
}

/// <summary>
/// One physical disk: what the OS and the drive firmware claim, plus what the probe measured.
/// Serial numbers are kept for the local report only.
/// </summary>
public sealed record DiskInfo
{
    public required int Number { get; init; }
    public required string Model { get; init; }
    public string Serial { get; init; } = string.Empty;
    public string Firmware { get; init; } = string.Empty;
    public required string Bus { get; init; }
    public required long SizeBytes { get; init; }
    public bool IsSystemDisk { get; init; }
    public string Protection { get; init; } = string.Empty;
    public IReadOnlyList<string> Volumes { get; init; } = Array.Empty<string>();
    public bool Removable { get; init; }
    public bool? SsdHint { get; init; }
    public string UsbLink { get; init; } = string.Empty;
    public bool PlaceholderSerial { get; init; }

    /// <summary>Model from the drive's own IDENTIFY / NVMe Identify, when the drive answered.</summary>
    public string IdentifyModel { get; init; } = string.Empty;

    public string IdentifySerial { get; init; } = string.Empty;

    /// <summary>Capacity from the drive's own Identify (LBA count times block size).</summary>
    public long? IdentifyCapacityBytes { get; init; }

    /// <summary>SMART attributes that matter for a fake-drive check (id to readable value).</summary>
    public IReadOnlyDictionary<string, string> Smart { get; init; } = new Dictionary<string, string>();

    /// <summary>Set when an explicit capacity probe was requested and completed.</summary>
    public CapacityProbeResult? Probe { get; init; }

    public bool Limited { get; init; }

    public IReadOnlyList<string> Limitations { get; init; } = Array.Empty<string>();
}

/// <summary>Reads the disk passport (IOCTL, Identify, SMART) without writing anything.</summary>
public interface IDiskInventory
{
    IReadOnlyList<DiskInfo> Read(IReadOnlyList<DiskInfo> basics);
}

/// <summary>Runs the bundled FlashTester probe on an explicitly chosen, non-system disk.</summary>
public interface ICapacityProbe
{
    Task<CapacityProbeResult> ProbeAsync(DiskInfo disk, TimeSpan timeout, CancellationToken cancellationToken);
}
