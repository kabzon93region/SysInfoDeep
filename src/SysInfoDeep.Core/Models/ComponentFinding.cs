namespace SysInfoDeep.Core.Models;

/// <summary>One piece of evidence with the source it came from.</summary>
/// <param name="Source">Human readable source: "CPUID", "реестр", "SMBIOS", "FlashTester".</param>
/// <param name="Detail">What was observed, in plain Russian.</param>
/// <param name="Value">Optional machine readable value that is repeated in the raw section.</param>
public sealed record Evidence(string Source, string Detail, string? Value = null);

/// <summary>Identifiers of the components the passport covers.</summary>
public enum ComponentId
{
    Cpu,
    Ram,
    Storage,
    Gpu,
}

/// <summary>
/// Result of checking one component: what the machine claims, what was measured,
/// the verdict and the evidence behind it.
/// </summary>
public sealed record ComponentFinding
{
    public required ComponentId Component { get; init; }

    /// <summary>Russian title shown to the user, for example "Процессор".</summary>
    public required string Title { get; init; }

    public required Verdict Verdict { get; init; }

    /// <summary>What the machine claims (OS levels, seller's sticker, database).</summary>
    public required string Claimed { get; init; }

    /// <summary>What was measured from the hardware itself.</summary>
    public required string Actual { get; init; }

    /// <summary>One sentence in plain Russian that explains the verdict.</summary>
    public required string Summary { get; init; }

    public IReadOnlyList<Evidence> Evidence { get; init; } = Array.Empty<Evidence>();

    /// <summary>Raw key/value pairs; only the report files get them, not the console (FR-023).</summary>
    public IReadOnlyDictionary<string, string> Raw { get; init; } = new Dictionary<string, string>();

    /// <summary>True when some checks were skipped (no admin rights, no drive access and so on).</summary>
    public bool Limited { get; init; }

    /// <summary>Plain-language list of skipped checks and their reason (FR-019, EC-003).</summary>
    public IReadOnlyList<string> Limitations { get; init; } = Array.Empty<string>();
}
