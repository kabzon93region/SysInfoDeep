namespace SysInfoDeep.Core.Models;

/// <summary>
/// Full result of one check run: the machine, every component finding and the notes
/// that qualify the result (skipped checks, confounders).
/// </summary>
public sealed record Passport
{
    public required MachineInfo Machine { get; init; }

    public required DateTimeOffset StartedAt { get; init; }

    public required DateTimeOffset FinishedAt { get; init; }

    public required IReadOnlyList<ComponentFinding> Findings { get; init; }

    public IReadOnlyList<string> Notes { get; init; } = Array.Empty<string>();

    public TimeSpan Duration => FinishedAt - StartedAt;

    /// <summary>Worst verdict across all components.</summary>
    public Verdict Overall => Findings.Count == 0
        ? Verdict.Unknown
        : Findings.Max(f => f.Verdict);

    /// <summary>True when at least one component was only partially checked.</summary>
    public bool Limited => Findings.Any(f => f.Limited);
}
