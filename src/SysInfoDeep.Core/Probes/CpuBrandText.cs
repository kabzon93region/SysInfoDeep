using System.Globalization;
using System.Text.RegularExpressions;

namespace SysInfoDeep.Core.Probes;

/// <summary>
/// Turns the raw CPUID brand string into something a person can read:
/// "Intel(R) Celeron(R) J4105 CPU @ 1.50GHz" becomes "Intel Celeron J4105" plus 1500 MHz.
/// The brand string comes from the chip itself, so on Intel it is the exact SKU
/// (on AMD it can be rewritten through an MSR, which the analyst cross-checks).
/// </summary>
public static partial class CpuBrandText
{
    [GeneratedRegex(@"\b\d+(st|nd|rd|th)\s+gen\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex GenerationRegex();

    [GeneratedRegex(@"\b\d+-core\s+processor\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex CoreCountRegex();

    [GeneratedRegex(@"\bprocessor\b|\bcpu\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex NoiseWordRegex();

    [GeneratedRegex(@"@\s*([\d]+(?:[.,][\d]+)?)\s*(ghz|mhz)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex FrequencyRegex();

    [GeneratedRegex(@"\s{2,}", RegexOptions.CultureInvariant)]
    private static partial Regex SpacesRegex();

    /// <summary>Model name without vendor marks, generation prefix and clock, e.g. "Intel Celeron J4105".</summary>
    public static string ModelName(string brand)
    {
        if (string.IsNullOrWhiteSpace(brand))
        {
            return string.Empty;
        }

        string value = brand;
        int at = value.IndexOf('@', StringComparison.Ordinal);
        if (at > 0)
        {
            value = value[..at];
        }

        value = value.Replace("(R)", string.Empty, StringComparison.Ordinal)
                     .Replace("(TM)", string.Empty, StringComparison.Ordinal)
                     .Replace("(C)", string.Empty, StringComparison.Ordinal);
        value = GenerationRegex().Replace(value, " ");
        value = CoreCountRegex().Replace(value, " ");
        value = NoiseWordRegex().Replace(value, " ");
        value = SpacesRegex().Replace(value, " ").Trim(' ', ',', '-');

        return value;
    }

    /// <summary>Base clock taken from the brand string ("@ 1.50GHz" to 1500), or null.</summary>
    public static int? BaseFrequencyMhz(string brand)
    {
        if (string.IsNullOrWhiteSpace(brand))
        {
            return null;
        }

        var match = FrequencyRegex().Match(brand);
        if (!match.Success)
        {
            return null;
        }

        string number = match.Groups[1].Value.Replace(',', '.');
        if (!double.TryParse(number, NumberStyles.Float, CultureInfo.InvariantCulture, out double value) || value <= 0)
        {
            return null;
        }

        bool gigahertz = match.Groups[2].Value.Equals("ghz", StringComparison.OrdinalIgnoreCase);
        return (int)Math.Round(gigahertz ? value * 1000 : value);
    }

    /// <summary>Formats a clock in megahertz the way a person reads it: "1,5 ГГц" or "800 МГц".</summary>
    public static string FormatFrequency(int megahertz)
    {
        if (megahertz <= 0)
        {
            return string.Empty;
        }

        if (megahertz >= 1000)
        {
            decimal gigahertz = megahertz / 1000m;
            return gigahertz.ToString("0.#", CultureInfo.InvariantCulture).Replace('.', ',') + " ГГц";
        }

        return megahertz.ToString(CultureInfo.InvariantCulture) + " МГц";
    }
}
