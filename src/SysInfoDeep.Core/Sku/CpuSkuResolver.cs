namespace SysInfoDeep.Core.Sku;

/// <summary>
/// Narrows a CPUID signature down to concrete models using the core/thread count and the base
/// clock the chip reports. CPUID alone names the silicon family (for example Gemini Lake), and
/// several models share it, so a 4-core 1.5 GHz Gemini Lake can only be "J4105 or J5005".
/// The resolver never guesses: it returns the whole matching set, or nothing.
/// </summary>
public static class CpuSkuResolver
{
    /// <summary>Clock drift accepted when matching ("@ 1.50GHz" against a 1500 MHz table entry).</summary>
    public const int FrequencyToleranceMhz = 60;

    public static IReadOnlyList<CpuSku> Candidates(CpuSignature? signature, int cores, int threads, int? baseMhz)
    {
        if (signature is null || signature.Skus.Count == 0 || cores <= 0)
        {
            return Array.Empty<CpuSku>();
        }

        var matches = signature.Skus.Where(sku => sku.Cores == cores).ToList();
        if (matches.Count == 0)
        {
            return Array.Empty<CpuSku>();
        }

        // A family can mix SMT and non-SMT models (Atom-class parts usually do not have SMT),
        // so the thread count is a filter only when at least one entry survives it.
        if (threads > 0)
        {
            var byThreads = matches.Where(sku => sku.Threads == threads).ToList();
            if (byThreads.Count > 0)
            {
                matches = byThreads;
            }
        }

        // The clock is the strongest discriminator inside one family (N4100 and J4105 differ
        // only by 1.1 GHz against 1.5 GHz), but only when the brand string carried it.
        if (baseMhz is int reported && reported > 0)
        {
            var byClock = matches
                .Where(sku => sku.BaseMhz > 0 && Math.Abs(sku.BaseMhz - reported) <= FrequencyToleranceMhz)
                .ToList();
            if (byClock.Count > 0)
            {
                matches = byClock;
            }
        }

        return matches;
    }

    /// <summary>Human list of candidates: "Celeron J4105 или Pentium Silver J5005".</summary>
    public static string Describe(IReadOnlyList<CpuSku> candidates)
    {
        if (candidates.Count == 0)
        {
            return string.Empty;
        }

        if (candidates.Count == 1)
        {
            return candidates[0].Name;
        }

        return string.Join(", ", candidates.Take(candidates.Count - 1).Select(c => c.Name))
               + " или " + candidates[^1].Name;
    }
}
