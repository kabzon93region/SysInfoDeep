using System.Globalization;
using System.Text;

namespace SysInfoDeep.Core.Probes;

/// <summary>One cache level as reported by CPUID.</summary>
public sealed record CpuCacheLevel(int Level, string Kind, long SizeBytes, int SharedBy);

/// <summary>
/// CPU identity read straight from the chip. Family/model/stepping, cache topology and
/// core counts are hard to fake without a hypervisor (ARCHITECTURE.md trust level 2).
/// </summary>
public sealed record CpuIdentity
{
    public required string Vendor { get; init; }
    public required int Family { get; init; }
    public required int Model { get; init; }
    public required int Stepping { get; init; }
    public required string BrandString { get; init; }
    public required uint MaxBasicLeaf { get; init; }
    public required uint MaxExtendedLeaf { get; init; }
    public required bool HypervisorPresent { get; init; }
    public string HypervisorVendor { get; init; } = string.Empty;
    public required int LogicalProcessors { get; init; }
    public required int PhysicalCores { get; init; }
    public IReadOnlyList<CpuCacheLevel> Caches { get; init; } = Array.Empty<CpuCacheLevel>();
    public IReadOnlyDictionary<string, bool> Features { get; init; } = new Dictionary<string, bool>();

    /// <summary>Largest last-level cache in bytes, or 0 when CPUID did not report one.</summary>
    public long LastLevelCacheBytes => Caches.Count == 0 ? 0 : Caches.Max(c => c.SizeBytes);

    /// <summary>
    /// Exact model as the chip itself spells it, for example "Intel Celeron J4105".
    /// Empty when the firmware left the brand string blank.
    /// </summary>
    public string ModelName => CpuBrandText.ModelName(BrandString);

    /// <summary>Base clock from the brand string in MHz, or null when the string does not carry it.</summary>
    public int? BaseFrequencyMhz => CpuBrandText.BaseFrequencyMhz(BrandString);

    /// <summary>Base clock as text for reports, or an empty string.</summary>
    public string FrequencyText => BaseFrequencyMhz is int mhz ? CpuBrandText.FormatFrequency(mhz) : string.Empty;

    /// <summary>Compact signature such as "6/9C/0" (family/model/stepping in hex).</summary>
    public string Signature => $"{Family:X}/{Model:X2}/{Stepping:X}";

    /// <summary>Human readable vendor name.</summary>
    public string VendorName => Vendor switch
    {
        "GenuineIntel" => "Intel",
        "AuthenticAMD" => "AMD",
        _ => Vendor.Length == 0 ? "неизвестно" : Vendor,
    };

    /// <summary>Cache summary, for example "L2 4 МБ, L3 16 МБ".</summary>
    public string CacheSummary
    {
        get
        {
            if (Caches.Count == 0)
            {
                return "кэш не определён";
            }

            return string.Join(", ", Caches
                .GroupBy(c => c.Level)
                .OrderBy(g => g.Key)
                .Select(g => $"L{g.Key} {FormatBytes(g.Sum(c => c.SizeBytes))}"));
        }
    }

    private static string FormatBytes(long bytes)
    {
        if (bytes >= 1024L * 1024)
        {
            double mb = bytes / (1024.0 * 1024.0);
            return mb >= 10 ? $"{mb:0} МБ" : $"{mb:0.#} МБ";
        }

        if (bytes >= 1024)
        {
            return $"{bytes / 1024.0:0} КБ";
        }

        return $"{bytes} Б";
    }
}

/// <summary>Reads <see cref="CpuIdentity"/> through CPUID leaves (FR-003, FR-006).</summary>
public static class CpuidReader
{
    public static CpuIdentity Read()
    {
        if (!Cpuid.IsSupported)
        {
            throw new PlatformNotSupportedException("CPUID is not supported on this CPU.");
        }

        var leaf0 = Cpuid.Leaf(0);
        string vendor = Cpuid.LeafResult.Ascii(leaf0.Ebx) + Cpuid.LeafResult.Ascii(leaf0.Edx) + Cpuid.LeafResult.Ascii(leaf0.Ecx);
        uint maxBasicLeaf = leaf0.Eax;

        var leaf1 = Cpuid.Leaf(1);
        int baseFamily = (int)((leaf1.Eax >> 8) & 0xF);
        int baseModel = (int)((leaf1.Eax >> 4) & 0xF);
        int family = baseFamily == 0xF ? baseFamily + (int)((leaf1.Eax >> 20) & 0xFF) : baseFamily;
        int model = baseFamily is 0x6 or 0xF ? baseModel | (int)(((leaf1.Eax >> 16) & 0xF) << 4) : baseModel;
        int stepping = (int)(leaf1.Eax & 0xF);

        int logicalProcessors = (int)((leaf1.Ebx >> 16) & 0xFF);
        bool hypervisor = (leaf1.Ecx & 0x8000_0000) != 0;

        var extended = Cpuid.Leaf(0x8000_0000);
        uint maxExtendedLeaf = extended.Eax;
        string brand = ReadBrandString(maxExtendedLeaf);

        string hypervisorVendor = string.Empty;
        if (hypervisor)
        {
            var hypervisorLeaf = Cpuid.Leaf(0x4000_0000);
            hypervisorVendor = (Cpuid.LeafResult.Ascii(hypervisorLeaf.Ebx) +
                                Cpuid.LeafResult.Ascii(hypervisorLeaf.Ecx) +
                                Cpuid.LeafResult.Ascii(hypervisorLeaf.Edx)).Trim('\0', ' ');
        }

        var caches = ReadCaches(vendor, maxBasicLeaf, maxExtendedLeaf);
        int physicalCores = ReadPhysicalCores(vendor, maxBasicLeaf, maxExtendedLeaf, logicalProcessors);
        var features = ReadFeatures(maxBasicLeaf, maxExtendedLeaf, leaf1);

        return new CpuIdentity
        {
            Vendor = vendor,
            Family = family,
            Model = model,
            Stepping = stepping,
            BrandString = brand,
            MaxBasicLeaf = maxBasicLeaf,
            MaxExtendedLeaf = maxExtendedLeaf,
            HypervisorPresent = hypervisor,
            HypervisorVendor = hypervisorVendor,
            LogicalProcessors = logicalProcessors > 0 ? logicalProcessors : Environment.ProcessorCount,
            PhysicalCores = physicalCores > 0 ? physicalCores : Environment.ProcessorCount,
            Caches = caches,
            Features = features,
        };
    }

    private static string ReadBrandString(uint maxExtendedLeaf)
    {
        if (maxExtendedLeaf < 0x8000_0004)
        {
            return string.Empty;
        }

        var builder = new StringBuilder(48);
        for (uint leaf = 0x8000_0002; leaf <= 0x8000_0004; leaf++)
        {
            var part = Cpuid.Leaf(leaf);
            builder.Append(Cpuid.LeafResult.Ascii(part.Eax));
            builder.Append(Cpuid.LeafResult.Ascii(part.Ebx));
            builder.Append(Cpuid.LeafResult.Ascii(part.Ecx));
            builder.Append(Cpuid.LeafResult.Ascii(part.Edx));
        }

        return builder.ToString().Trim('\0', ' ');
    }

    private static List<CpuCacheLevel> ReadCaches(string vendor, uint maxBasicLeaf, uint maxExtendedLeaf)
    {
        var caches = new List<CpuCacheLevel>();

        if (vendor == "GenuineIntel" && maxBasicLeaf >= 4)
        {
            for (uint subLeaf = 0; subLeaf < 16; subLeaf++)
            {
                var leaf = Cpuid.Leaf(4, subLeaf);
                int type = (int)(leaf.Eax & 0x1F);
                if (type == 0)
                {
                    break;
                }

                int level = (int)((leaf.Eax >> 5) & 0x7);
                int sharing = (int)((leaf.Eax >> 14) & 0xFFF) + 1;
                int lineSize = (int)(leaf.Ebx & 0xFFF) + 1;
                int partitions = (int)((leaf.Ebx >> 12) & 0x3FF) + 1;
                int ways = (int)((leaf.Ebx >> 22) & 0x3FF) + 1;
                int sets = (int)(leaf.Ecx & 0xFFFF_FFFF) + 1;
                long size = (long)lineSize * partitions * ways * sets;

                caches.Add(new CpuCacheLevel(level, type switch
                {
                    1 => "данные",
                    2 => "инструкции",
                    _ => "объединённый",
                }, size, sharing));
            }
        }

        if (vendor == "AuthenticAMD" && maxExtendedLeaf >= 0x8000_0006)
        {
            var l1 = Cpuid.Leaf(0x8000_0005);
            int l1DataKb = (int)((l1.Ecx >> 24) & 0xFF);
            int l1CodeKb = (int)((l1.Edx >> 24) & 0xFF);
            if (l1DataKb > 0)
            {
                caches.Add(new CpuCacheLevel(1, "данные", l1DataKb * 1024L, 1));
            }

            if (l1CodeKb > 0)
            {
                caches.Add(new CpuCacheLevel(1, "инструкции", l1CodeKb * 1024L, 1));
            }

            var l2L3 = Cpuid.Leaf(0x8000_0006);
            int l2Kb = (int)((l2L3.Ecx >> 16) & 0xFFFF);
            if (l2Kb > 0)
            {
                caches.Add(new CpuCacheLevel(2, "объединённый", l2Kb * 1024L, 1));
            }

            long l3Bytes = (long)((l2L3.Edx >> 18) & 0x3FFF) * 512 * 1024;
            if (l3Bytes > 0)
            {
                caches.Add(new CpuCacheLevel(3, "объединённый", l3Bytes, 0));
            }
        }

        return caches;
    }

    private static int ReadPhysicalCores(string vendor, uint maxBasicLeaf, uint maxExtendedLeaf, int logicalProcessors)
    {
        if (vendor == "GenuineIntel" && maxBasicLeaf >= 0xB)
        {
            // Intel SDM, CPUID leaf 0Bh: the SMT level reports threads per core and the core level
            // reports LOGICAL processors per package, not cores. Cores = package threads / SMT threads.
            int smtThreads = 0;
            int packageThreads = 0;
            for (uint subLeaf = 0; subLeaf < 8; subLeaf++)
            {
                var leaf = Cpuid.Leaf(0xB, subLeaf);
                int levelType = (int)((leaf.Ecx >> 8) & 0xFF);
                int count = (int)(leaf.Ebx & 0xFFFF);
                if (count == 0)
                {
                    break;
                }

                if (levelType == 1 && smtThreads == 0)
                {
                    smtThreads = count;
                }
                else if (levelType == 2 && packageThreads == 0)
                {
                    packageThreads = count;
                }
            }

            if (packageThreads > 0)
            {
                int cores = smtThreads > 0 ? packageThreads / smtThreads : packageThreads;
                if (cores > 0)
                {
                    return cores;
                }
            }
        }

        if (vendor == "AuthenticAMD" && maxExtendedLeaf >= 0x8000_0008)
        {
            var leaf = Cpuid.Leaf(0x8000_0008);
            int cores = (int)((leaf.Ecx & 0xFF) + 1);
            if (cores > 0)
            {
                return cores;
            }
        }

        return logicalProcessors;
    }

    private static Dictionary<string, bool> ReadFeatures(uint maxBasicLeaf, uint maxExtendedLeaf, Cpuid.LeafResult leaf1)
    {
        var features = new Dictionary<string, bool>(StringComparer.Ordinal)
        {
            ["SSE2"] = (leaf1.Edx & (1u << 26)) != 0,
            ["SSE3"] = (leaf1.Ecx & (1u << 0)) != 0,
            ["SSSE3"] = (leaf1.Ecx & (1u << 9)) != 0,
            ["SSE4.1"] = (leaf1.Ecx & (1u << 19)) != 0,
            ["SSE4.2"] = (leaf1.Ecx & (1u << 20)) != 0,
            ["AVX"] = (leaf1.Ecx & (1u << 28)) != 0,
            ["AES"] = (leaf1.Ecx & (1u << 25)) != 0,
            ["RDRAND"] = (leaf1.Ecx & (1u << 30)) != 0,
        };

        if (maxBasicLeaf >= 7)
        {
            var leaf7 = Cpuid.Leaf(7);
            features["AVX2"] = (leaf7.Ebx & (1u << 5)) != 0;
            features["BMI1"] = (leaf7.Ebx & (1u << 3)) != 0;
            features["BMI2"] = (leaf7.Ebx & (1u << 8)) != 0;
            features["FMA"] = (leaf7.Ebx & (1u << 12)) != 0;
        }

        if (maxExtendedLeaf >= 0x8000_0001)
        {
            var extended = Cpuid.Leaf(0x8000_0001);
            features["SVM"] = (extended.Ecx & (1u << 2)) != 0;
            features["LongMode"] = (extended.Edx & (1u << 29)) != 0;
        }

        return features;
    }

    /// <summary>Formats "6/9C/0" style signature for humans.</summary>
    public static string FormatSignature(int family, int model, int stepping) =>
        string.Format(CultureInfo.InvariantCulture, "family {0:X}h, model {1:X}h, stepping {2:X}h", family, model, stepping);
}
