using System.Globalization;
using SysInfoDeep.Core.Models;
using SysInfoDeep.Core.Probes;
using SysInfoDeep.Core.Sku;

namespace SysInfoDeep.Core.Analysis;

/// <summary>
/// CPU verdict (FR-005, FR-016, SC-002). The claim is the name Windows shows; the truth is
/// the CPUID signature plus cache topology, checked against the offline SKU database.
/// </summary>
public static class CpuAnalyzer
{
    public static ComponentFinding Analyze(CpuIdentity identity, CpuNameReport names, SkuDatabase database)
    {
        var evidence = new List<Evidence>();
        var raw = new Dictionary<string, string>(StringComparer.Ordinal);
        var limitations = new List<string>();

        string claimed = string.IsNullOrWhiteSpace(names.ClaimedName) ? identity.BrandString : names.ClaimedName;
        int cores = identity.PhysicalCores;
        int threads = identity.LogicalProcessors;
        long l3 = identity.LastLevelCacheBytes;
        string coresSource = "CPUID";
        string threadsSource = "CPUID";

        // A hypervisor rewrites CPUID topology: on this machine (Hyper-V/VBS) the AMD leaves
        // reported 16 cores for an 8-core chip, and an Intel Xeon reported 32 threads for a
        // 24-thread part. Under a hypervisor the OS counters are the more honest source, and the
        // core-count verdict check is skipped in favour of cache evidence.
        if (identity.HypervisorPresent && names.OsCores is > 0 && names.OsCores.Value != cores)
        {
            cores = names.OsCores.Value;
            coresSource = "Windows (под гипервизором)";
        }

        if (identity.HypervisorPresent && names.OsThreads is > 0 && names.OsThreads.Value != threads)
        {
            threads = names.OsThreads.Value;
            threadsSource = "Windows (под гипервизором)";
        }

        var signature = database.FindSignature(identity.Vendor, identity.Family, identity.Model);
        var claim = database.FindClaim(claimed)
                    ?? database.FindClaim(identity.BrandString)
                    ?? database.FindClaim(string.Join(" ", names.Levels.Select(l => l.Name)));

        // Class the NAME advertises, even when the exact SKU is not in the claims table:
        // "i7" or "Ryzen 7" in the string is already a promise the silicon has to keep.
        SkuClass claimedClass = claim?.Class ?? InferClaimedClass(claimed);

        // EC-001: Hyper-V/VBS is the normal Windows setup (the verdict keeps its weight), while
        // any other hypervisor is a virtual machine where the verdict can never reach FAKE.
        bool microsoftHypervisor = identity.HypervisorPresent
            && identity.HypervisorVendor.Contains("Microsoft", StringComparison.OrdinalIgnoreCase);
        bool foreignHypervisor = identity.HypervisorPresent && !microsoftHypervisor;

        // The brand string is written by the CPU itself, so on Intel silicon it IS the exact model
        // ("Intel Celeron J4105"). On AMD the same string can be replaced through an MSR, so it is
        // trusted only while it still fits the signature, the way the ARM-based mini-PCs do it.
        bool brandFitsSilicon = signature is null
                                || signature.MentionsName(identity.BrandString)
                                || signature.MentionsName(identity.ModelName);
        bool modelKnown = brandFitsSilicon && identity.ModelName.Length > 0;
        var candidates = modelKnown
            ? Array.Empty<CpuSku>()
            : CpuSkuResolver.Candidates(signature, cores, threads, identity.BaseFrequencyMhz);

        // CPUID leaf 1 carries the logical processor count per package. Every x86 part has at
        // most two threads per core (SMT), so three or more is not a specification — it is a
        // number written by hand. Seen on a fake Gemini Lake laptop: 4 cores / 64 threads.
        bool impossibleTopology = !identity.HypervisorPresent && cores > 0 && threads > cores * 2;

        // Windows and the firmware count threads independently; when they disagree without a
        // hypervisor, one of the two levels was rewritten.
        int? osThreads = names.OsThreads is > 0 ? names.OsThreads : null;
        bool threadsDisagree = !identity.HypervisorPresent && osThreads is int reported && reported != threads;

        string actual = DescribeActual(identity, signature, cores, threads, modelKnown, impossibleTopology, osThreads);

        // Raw values: report files only, never the console (FR-023).
        raw["cpuid.vendor"] = identity.Vendor;
        raw["cpuid.family"] = identity.Family.ToString();
        raw["cpuid.model"] = identity.Model.ToString();
        raw["cpuid.stepping"] = identity.Stepping.ToString();
        raw["cpuid.signature"] = identity.Signature;
        raw["cpuid.brand"] = identity.BrandString;
        raw["cpuid.modelName"] = identity.ModelName;
        raw["cpuid.baseMhz"] = identity.BaseFrequencyMhz?.ToString(CultureInfo.InvariantCulture) ?? string.Empty;
        raw["cpuid.cores"] = cores.ToString();
        raw["cpuid.coresSource"] = coresSource;
        raw["cpuid.coresRaw"] = identity.PhysicalCores.ToString();
        raw["cpuid.threads"] = threads.ToString();
        raw["cpuid.l3Bytes"] = l3.ToString();
        raw["cpuid.hypervisor"] = identity.HypervisorPresent ? identity.HypervisorVendor : "нет";
        raw["wmi.cores"] = names.OsCores?.ToString() ?? string.Empty;
        raw["wmi.threads"] = names.OsThreads?.ToString() ?? string.Empty;
        raw["smbios.cores"] = names.SmbiosCores?.ToString() ?? string.Empty;
        raw["smbios.threads"] = names.SmbiosThreads?.ToString() ?? string.Empty;
        foreach (var cache in identity.Caches)
        {
            raw[$"cpuid.cache.L{cache.Level}.{cache.Kind}.bytes"] = cache.SizeBytes.ToString();
        }

        foreach (var level in names.Levels)
        {
            raw["name." + level.Source] = level.Name;
        }

        evidence.Add(new Evidence("CPUID", $"Производитель: {identity.VendorName}; подпись: {identity.Signature} (family {identity.Family}, model {identity.Model}, stepping {identity.Stepping})."));
        evidence.Add(new Evidence("CPUID", $"{cores} {Plural(cores, "ядро", "ядра", "ядер")} и {threads} {Plural(threads, "поток", "потока", "потоков")}; кэш: {identity.CacheSummary}."));
        if (!string.Equals(coresSource, "CPUID", StringComparison.Ordinal) || !string.Equals(threadsSource, "CPUID", StringComparison.Ordinal))
        {
            evidence.Add(new Evidence("Уточнение",
                $"CPUID отдаёт {identity.PhysicalCores} {Plural(identity.PhysicalCores, "ядро", "ядра", "ядер")} и " +
                $"{identity.LogicalProcessors} {Plural(identity.LogicalProcessors, "поток", "потока", "потоков")}; " +
                $"под гипервизором считаем по Windows: {cores} и {threads}."));
        }
        evidence.Add(new Evidence("Имя CPUID", string.IsNullOrWhiteSpace(identity.BrandString) ? "строка имени пустая" : identity.BrandString));

        if (impossibleTopology || threadsDisagree)
        {
            string cpuidPart = $"{cores} {Plural(cores, "ядро", "ядра", "ядер")} / {threads} {Plural(threads, "поток", "потока", "потоков")}";
            string windowsPart = osThreads is int osCount
                ? $"{names.OsCores?.ToString() ?? "?"} / {osCount}"
                : "не сообщает";
            string firmwarePart = names.SmbiosThreads is > 0
                ? $"{names.SmbiosCores?.ToString() ?? "?"} / {names.SmbiosThreads}"
                : "не сообщает";
            evidence.Add(new Evidence("Топология", $"CPUID: {cpuidPart}; Windows: {windowsPart}; прошивка (SMBIOS): {firmwarePart}."));
        }

        if (impossibleTopology)
        {
            evidence.Add(new Evidence("Топология", $"Ядер {cores}, а потоков {threads}: у x86 бывает не больше двух потоков на ядро. Число потоков в CPUID записано вручную."));
        }

        if (signature?.Details is { } details && !details.IsEmpty)
        {
            var facts = new List<string>();
            if (!string.IsNullOrWhiteSpace(details.Graphics))
            {
                facts.Add(details.Graphics.Equals("нет", StringComparison.OrdinalIgnoreCase)
                    ? "встроенной графики нет"
                    : $"встроенная графика {details.Graphics}");
            }

            if (!string.IsNullOrWhiteSpace(details.Memory))
            {
                facts.Add($"память {details.Memory}");
            }

            if (!string.IsNullOrWhiteSpace(details.Tdp))
            {
                facts.Add($"TDP {details.Tdp}");
            }

            string title = string.IsNullOrWhiteSpace(details.Codename)
                ? signature.Name
                : details.Year > 0 ? $"{details.Codename} ({details.Year})" : details.Codename;

            if (facts.Count > 0)
            {
                evidence.Add(new Evidence("Справка", $"{title}: {string.Join("; ", facts)}."));
            }
        }

        if (!modelKnown && candidates.Count > 0)
        {
            string list = CpuSkuResolver.Describe(candidates);
            evidence.Add(new Evidence("Подбор модели", candidates.Count == 1
                ? $"По числу ядер и частоте это {list}; строка имени процессора не противоречит."
                : $"По числу ядер и частоте подходит {list} — модель уточняется по строке имени из процессора."));
        }

        foreach (var mismatch in names.Mismatches)
        {
            evidence.Add(new Evidence("Расхождение имён", mismatch));
        }

        if (identity.HypervisorPresent)
        {
            evidence.Add(new Evidence("Гипервизор", microsoftHypervisor
                ? "Штатная виртуализация Windows (Hyper-V/VBS): вердикт не понижается, но часть данных приходит от гипервизора (EC-001 от 2026-12-03)."
                : $"CPUID сообщает о гипервизоре{(identity.HypervisorVendor.Length > 0 ? " " + identity.HypervisorVendor : string.Empty)}; это виртуальная машина, данные о железе ненадёжны (EC-001)."));
        }

        Verdict verdict = Verdict.Ok;
        string summary;

        bool vendorContradiction =
            (identity.Vendor == "GenuineIntel" && MentionsAmd(identity.BrandString)) ||
            (identity.Vendor == "AuthenticAMD" && MentionsIntel(identity.BrandString));

        bool coreContradiction = claim is not null
            && !identity.HypervisorPresent
            && (cores < claim.MinCores || threads < claim.MinThreads);
        bool cacheContradiction = claim is not null && l3 > 0 && l3 < claim.MinL3Bytes;

        if (vendorContradiction)
        {
            verdict = Verdict.Fake;
            summary = $"Имя процессора «{identity.BrandString}» не совпадает с производителем по CPUID ({identity.VendorName}).";
        }
        else if (impossibleTopology)
        {
            verdict = Verdict.Fake;
            summary =
                $"CPUID сообщает {threads} {Plural(threads, "поток", "потока", "потоков")} при {cores} {Plural(cores, "ядре", "ядрах", "ядрах")}: " +
                "у x86 не бывает больше двух потоков на ядро, значит число потоков переписано в прошивке" +
                (osThreads is int honestThreads ? $", а Windows видит {honestThreads}." : ".");
        }
        else if (coreContradiction || cacheContradiction)
        {
            verdict = Verdict.Fake;
            summary =
                $"Заявлено «{claim!.Name}» (не меньше {claim.MinCores} ядер и {Format.BytesBinary(claim.MinL3Bytes)} кэша), " +
                $"а процессор отдаёт {cores} {Plural(cores, "ядро", "ядра", "ядер")}, {threads} {Plural(threads, "поток", "потока", "потоков")} и {Format.BytesBinary(l3)} кэша.";
        }
        else if (signature is not null && !signature.MentionsName(claimed) && claimedClass > signature.Class)
        {
            verdict = Verdict.Fake;
            summary = claim is not null
                ? $"Имя «{claim.Name}» не сходится с CPUID: по подписи и кэшу это {signature.Name}."
                : $"Имя «{claimed}» не сходится с CPUID: по подписи и кэшу это {signature.Name}.";
        }
        else if (signature is not null && claim is not null && !signature.MentionsName(claim.Name))
        {
            verdict = Verdict.Suspicious;
            summary = $"Имя «{claim.Name}» не встречается у семейства {signature.Name}, которое сообщает CPUID: возможно, строка имени изменена.";
        }
        else if (signature is not null && (!signature.CoresInRange(cores) || !signature.L3InRange(l3)))
        {
            verdict = Verdict.Suspicious;
            summary = $"Подпись CPUID указывает на {signature.Name}, но параметры ({cores} ядер, {Format.BytesBinary(l3)} кэша) выходят за обычные для этого семейства.";
        }
        else if (signature is not null && claim is null && !signature.MentionsName(identity.BrandString))
        {
            verdict = Verdict.Suspicious;

            // "Genuine Intel(R) CPU @ 1.50GHz" carries no model at all: the firmware either left
            // the string empty or overwrote it, which is worth naming as such.
            bool noModelInName = identity.ModelName.Length == 0 || !identity.ModelName.Any(char.IsDigit);
            summary = noModelInName
                ? $"Строка имени «{identity.BrandString}» не содержит модели процессора — прошивка её стёрла или подменила. По подписи и параметрам это {signature.Name}."
                : $"Имя «{identity.BrandString}» не относится к семейству {signature.Name}, которое сообщает CPUID.";
        }
        else if (names.Mismatches.Count > 0)
        {
            verdict = Verdict.Suspicious;
            summary = "Уровни Windows называют процессор по-разному; запись в реестре или прошивке не совпадает с CPUID.";
        }
        else if (signature is null && claim is null)
        {
            verdict = Verdict.Ok;
            limitations.Add("Модели нет в офлайн-базе: проверены подпись CPUID, кэш и число ядер, но не точное маркетинговое имя.");
            summary = "Явных противоречий нет; точной записи для этой модели в офлайн-базе пока нет.";
        }
        else
        {
            summary = claim is not null
                ? $"Заявленная модель «{claim.Name}» не противоречит CPUID: {cores} ядер, {threads} потоков, кэш {Format.BytesBinary(l3)}."
                : "Заявленное имя совпадает с тем, что сообщает процессор, параметры в обычных пределах.";
        }

        if (microsoftHypervisor)
        {
            // EC-001 (owner amendment, 2026-12-03): Hyper-V/VBS is the normal Windows
            // configuration, so the verdict keeps its weight, but the reader must know that the
            // data came through a hypervisor. The note is added whatever the verdict is.
            limitations.Add("В Windows включена виртуализация (Hyper-V/VBS): часть данных приходит от гипервизора, для решающей проверки загрузитесь без неё.");
        }
        else if (foreignHypervisor)
        {
            // EC-001: a virtual machine can rewrite hardware data, so the verdict never reaches FAKE.
            if (verdict == Verdict.Fake)
            {
                verdict = Verdict.Suspicious;
                summary = "Вердикт понижен до «ПОДОЗРИТЕЛЬНО»: под гипервизором данные о железе могут быть подменены, для решающей проверки загрузитесь без виртуализации. " + summary;
            }
            else if (verdict == Verdict.Ok)
            {
                verdict = Verdict.Suspicious;
                summary = "Система работает под гипервизором (виртуальная машина): данные о железе могут быть подменены, для решающей проверки нужна обычная загрузка Windows (EC-001).";
            }
        }

        if (!identity.HypervisorPresent && verdict == Verdict.Ok && names.Mismatches.Count == 0 && signature is null)
        {
            limitations.Add("Сигнатура CPUID отсутствует в seed-базе: полная база моделей появится позже (PLAN.md M3).");
        }

        return new ComponentFinding
        {
            Component = ComponentId.Cpu,
            Title = "Процессор",
            Verdict = verdict,
            Claimed = string.IsNullOrWhiteSpace(claimed) ? "не указано" : claimed,
            Actual = actual,
            Summary = summary,
            Evidence = evidence,
            Raw = raw,
            Limited = limitations.Count > 0,
            Limitations = limitations,
        };
    }

    /// <summary>
    /// Describes what the chip really is, in the order a person reads it: exact model, silicon
    /// family and year, then the numbers. The model is shown only when it fits the signature, so a
    /// rewritten name on AMD silicon never becomes the "real" answer.
    /// </summary>
    private static string DescribeActual(
        CpuIdentity identity,
        CpuSignature? signature,
        int cores,
        int threads,
        bool modelKnown,
        bool impossibleTopology,
        int? osThreads)
    {
        var numbers = new List<string>
        {
            $"{cores} {Plural(cores, "ядро", "ядра", "ядер")}",
        };

        // An impossible thread count is still what the chip reports, so it stays in the line, but
        // the reader is told at once that Windows counts differently.
        if (impossibleTopology && osThreads is int honestThreads)
        {
            numbers.Add($"{threads} {Plural(threads, "поток", "потока", "потоков")} по CPUID (Windows видит {honestThreads})");
        }
        else
        {
            numbers.Add($"{threads} {Plural(threads, "поток", "потока", "потоков")}");
        }

        if (identity.FrequencyText.Length > 0)
        {
            numbers.Add($"{identity.FrequencyText} базовой частоты");
        }

        numbers.Add($"кэш {identity.CacheSummary}");

        string family = DescribeFamily(signature);
        string name;
        if (modelKnown)
        {
            name = family.Length > 0 ? $"{identity.ModelName} ({family})" : identity.ModelName;
        }
        else if (signature is not null)
        {
            name = signature.Name;
        }
        else
        {
            name = identity.ModelName.Length > 0 ? identity.ModelName : "процессор без имени";
        }

        return $"{name} — {string.Join(", ", numbers)}";
    }

    /// <summary>Codename and year of a family, for example "Gemini Lake, 2017".</summary>
    private static string DescribeFamily(CpuSignature? signature)
    {
        if (signature?.Details is not { } details || details.IsEmpty)
        {
            return string.Empty;
        }

        var parts = new List<string>();
        if (!string.IsNullOrWhiteSpace(details.Codename))
        {
            parts.Add(details.Codename);
        }

        if (details.Year > 0)
        {
            parts.Add(details.Year.ToString(CultureInfo.InvariantCulture));
        }

        return string.Join(", ", parts);
    }

    private static bool MentionsAmd(string brand) =>
        brand.Contains("AMD", StringComparison.OrdinalIgnoreCase) ||
        brand.Contains("RYZEN", StringComparison.OrdinalIgnoreCase) ||
        brand.Contains("ATHLON", StringComparison.OrdinalIgnoreCase) ||
        brand.Contains("EPYC", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Reads the market class implied by the NAME (i9/i7/Ryzen 7 ...), so a cheap silicon family
    /// sold under a premium name is caught even when that exact SKU is missing from the claims table.
    /// Returns Unknown when the name promises nothing, so no rule fires on a guess.
    /// </summary>
    private static SkuClass InferClaimedClass(string name)
    {
        string upper = NameComparison.Normalize(name);
        if (upper.Length == 0)
        {
            return SkuClass.Unknown;
        }

        if (upper.Contains("I9", StringComparison.Ordinal) || upper.Contains("RYZEN 9", StringComparison.Ordinal))
        {
            return SkuClass.High;
        }

        if (upper.Contains("I7", StringComparison.Ordinal) || upper.Contains("RYZEN 7", StringComparison.Ordinal))
        {
            return SkuClass.High;
        }

        if (upper.Contains("I5", StringComparison.Ordinal)
            || upper.Contains("RYZEN 5", StringComparison.Ordinal)
            || upper.Contains("I3", StringComparison.Ordinal)
            || upper.Contains("RYZEN 3", StringComparison.Ordinal))
        {
            return SkuClass.Mid;
        }

        if (upper.Contains("XEON", StringComparison.Ordinal))
        {
            return SkuClass.Mid;
        }

        if (upper.Contains("CELERON", StringComparison.Ordinal)
            || upper.Contains("PENTIUM", StringComparison.Ordinal)
            || upper.Contains("ATOM", StringComparison.Ordinal)
            || upper.Contains("ATHLON", StringComparison.Ordinal))
        {
            return SkuClass.Low;
        }

        return SkuClass.Unknown;
    }

    private static bool MentionsIntel(string brand) =>
        brand.Contains("INTEL", StringComparison.OrdinalIgnoreCase) ||
        brand.Contains("CELERON", StringComparison.OrdinalIgnoreCase) ||
        brand.Contains("PENTIUM", StringComparison.OrdinalIgnoreCase) ||
        brand.Contains("ATOM", StringComparison.OrdinalIgnoreCase) ||
        brand.Contains("XEON", StringComparison.OrdinalIgnoreCase) ||
        brand.Contains("CORE I", StringComparison.OrdinalIgnoreCase);

    internal static string Plural(int number, string one, string few, string many)
    {
        int mod100 = Math.Abs(number) % 100;
        int mod10 = Math.Abs(number) % 10;
        if (mod100 is >= 11 and <= 14)
        {
            return many;
        }

        return mod10 switch
        {
            1 => one,
            2 or 3 or 4 => few,
            _ => many,
        };
    }
}
