using System.Text.RegularExpressions;

namespace SysInfoDeep.Core.Probes;

/// <summary>
/// Compares CPU names that different levels report. Sellers usually edit the registry,
/// WMI or SMBIOS string, so the comparison shows which level disagrees with CPUID (FR-004).
/// </summary>
public static partial class NameComparison
{
    [GeneratedRegex(@"[A-Z]*\d+[A-Z0-9-]*", RegexOptions.CultureInvariant)]
    private static partial Regex ModelTokenRegex();

    [GeneratedRegex(@"\s+", RegexOptions.CultureInvariant)]
    private static partial Regex WhitespaceRegex();

    /// <summary>Uppercases a name and removes vendor noise so tokens can be compared.</summary>
    public static string Normalize(string name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return string.Empty;
        }

        string value = name.ToUpperInvariant();
        value = value.Replace("(R)", string.Empty, StringComparison.Ordinal)
                     .Replace("(TM)", string.Empty, StringComparison.Ordinal)
                     .Replace("(C)", string.Empty, StringComparison.Ordinal)
                     .Replace("CPU", string.Empty, StringComparison.Ordinal);
        value = WhitespaceRegex().Replace(value, " ").Trim();
        return value;
    }

    /// <summary>Display form: original casing, collapsed whitespace, no vendor marks.</summary>
    public static string ForDisplay(string name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return string.Empty;
        }

        string value = name.Replace("(R)", string.Empty, StringComparison.Ordinal)
                           .Replace("(TM)", string.Empty, StringComparison.Ordinal)
                           .Replace("(C)", string.Empty, StringComparison.Ordinal);
        return WhitespaceRegex().Replace(value, " ").Trim();
    }

    /// <summary>
    /// Model tokens that identify the chip: "I9-13900H", "N5095", "7430U", "5700X".
    /// Generic numbers (clock, gen, core count) are dropped.
    /// </summary>
    public static IReadOnlyList<string> ModelTokens(string name)
    {
        string normalized = Normalize(name);
        if (normalized.Length == 0)
        {
            return Array.Empty<string>();
        }

        var tokens = new List<string>();
        foreach (Match match in ModelTokenRegex().Matches(normalized))
        {
            string token = match.Value.Trim('-');
            if (IsNoise(token) || tokens.Contains(token, StringComparer.Ordinal))
            {
                continue;
            }

            tokens.Add(token);
        }

        return tokens;
    }

    private static bool IsNoise(string token)
    {
        if (token.Length < 3)
        {
            return true;
        }

        if (token.All(char.IsDigit))
        {
            return true;
        }

        return token.EndsWith("GHZ", StringComparison.Ordinal)
            || token.EndsWith("MHZ", StringComparison.Ordinal)
            || Regex.IsMatch(token, @"^\d+(ST|ND|RD|TH)$")
            || Regex.IsMatch(token, @"^\d+-(CORE|THREAD|CORES|THREADS)$");
    }

    /// <summary>True when both names mention at least one common model token.</summary>
    public static bool SharesModelToken(string left, string right)
    {
        var leftTokens = ModelTokens(left);
        var rightTokens = ModelTokens(right);
        if (leftTokens.Count == 0 || rightTokens.Count == 0)
        {
            return true; // nothing to compare, do not accuse anybody
        }

        return leftTokens.Intersect(rightTokens, StringComparer.Ordinal).Any();
    }
}
