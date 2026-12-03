namespace SysInfoDeep.Core.Models;

/// <summary>
/// Verdict for one component. Values are ordered from best to worst so that
/// <c>Max(a, b)</c> yields the more severe verdict.
/// </summary>
public enum Verdict
{
    /// <summary>Not enough evidence to judge (for example, checks were skipped without admin rights).</summary>
    Unknown = 0,

    /// <summary>Claimed and measured values agree.</summary>
    Ok = 1,

    /// <summary>Something does not add up, but it is not proof of a fake.</summary>
    Suspicious = 2,

    /// <summary>Hard contradiction between what the machine claims and what it really is.</summary>
    Fake = 3,
}
