using SysInfoDeep.Core.Models;
using SysInfoDeep.Core.Probes;
using SysInfoDeep.Core.Storage;

namespace SysInfoDeep.Core.Analysis;

/// <summary>
/// Storage verdict (FR-009, FR-010, FR-011, FR-016, SC-001, SC-005).
/// Never writes: the passport comes from IOCTL/Identify, and capacity is only measured when
/// an explicit probe result is present (the probe itself refuses system disks).
/// </summary>
public static class DiskAnalyzer
{
    private static readonly Dictionary<string, string> BusNames = new(StringComparer.OrdinalIgnoreCase)
    {
        ["NVMe"] = "NVMe",
        ["SATA"] = "SATA",
        ["ATA"] = "ATA",
        ["USB"] = "USB",
        ["SD"] = "кард-ридер SD",
        ["MMC"] = "eMMC",
        ["Virtual"] = "виртуальный диск",
        ["RAID"] = "RAID",
    };

    public static ComponentFinding Analyze(IReadOnlyList<DiskInfo> disks)
    {
        var evidence = new List<Evidence>();
        var raw = new Dictionary<string, string>(StringComparer.Ordinal);
        var limitations = new List<string>();
        var problems = new List<string>();

        if (disks.Count == 0)
        {
            return new ComponentFinding
            {
                Component = ComponentId.Storage,
                Title = "Накопитель",
                Verdict = Verdict.Unknown,
                Claimed = "диски не найдены",
                Actual = "нет данных",
                Summary = "Не удалось перечислить физические диски.",
                Evidence = evidence,
                Raw = raw,
                Limited = true,
                Limitations = new[] { "Перечисление дисков не вернуло ни одного устройства." },
            };
        }

        var primary = disks.FirstOrDefault(d => d.IsSystemDisk) ?? disks.OrderByDescending(d => d.SizeBytes).First();
        var verdict = Verdict.Ok;

        foreach (var disk in disks)
        {
            string key = $"disk{disk.Number}";
            raw[key + ".model"] = disk.Model;
            raw[key + ".serial"] = disk.Serial;
            raw[key + ".firmware"] = disk.Firmware;
            raw[key + ".bus"] = disk.Bus;
            raw[key + ".sizeBytes"] = disk.SizeBytes.ToString();
            raw[key + ".systemDisk"] = disk.IsSystemDisk.ToString();
            raw[key + ".volumes"] = string.Join(",", disk.Volumes);
            raw[key + ".identifyModel"] = disk.IdentifyModel;
            raw[key + ".identifySerial"] = disk.IdentifySerial;
            raw[key + ".identifyCapacityBytes"] = disk.IdentifyCapacityBytes?.ToString() ?? string.Empty;
            raw[key + ".protection"] = disk.Protection;
            raw[key + ".usbLink"] = disk.UsbLink;
            foreach (var smart in disk.Smart)
            {
                raw[$"{key}.smart.{smart.Key}"] = smart.Value;
            }

            if (disk.Probe is not null)
            {
                raw[key + ".probe.status"] = disk.Probe.Status;
                raw[key + ".probe.claimedBytes"] = disk.Probe.ClaimedBytes.ToString();
                raw[key + ".probe.usableBytes"] = disk.Probe.UsableBytes.ToString();
                raw[key + ".probe.seconds"] = disk.Probe.Seconds.ToString("0.0");
            }

            string diskName = $"{disk.Model} — {Format.Bytes(disk.SizeBytes)}, {BusName(disk.Bus)}";
            if (disk.Volumes.Count > 0)
            {
                diskName += ", тома " + string.Join(" ", disk.Volumes);
            }

            evidence.Add(new Evidence(disk.IsSystemDisk ? "Системный диск" : "Диск", diskName));

            if (!string.IsNullOrWhiteSpace(disk.Protection))
            {
                evidence.Add(new Evidence("Защита", $"Запись запрещена: {disk.Protection}."));
            }

            if (disk.PlaceholderSerial)
            {
                problems.Add("серийный номер диска выглядит как заглушка производителя");
            }

            if (LooksLikeFakeBusSwap(disk))
            {
                problems.Add($"диск называется «{disk.Model}», но подключён как {BusName(disk.Bus)}");
            }

            if (!string.IsNullOrWhiteSpace(disk.IdentifyModel) && SomethingIsPrintable(disk.IdentifyModel) &&
                !NameComparison.SharesModelToken(disk.Model, disk.IdentifyModel))
            {
                problems.Add($"драйвер показывает «{disk.Model}», а паспорт диска — «{disk.IdentifyModel}»");
            }

            if (disk.IdentifyCapacityBytes is > 0 && disk.SizeBytes > 0)
            {
                double delta = Math.Abs(disk.SizeBytes - disk.IdentifyCapacityBytes.Value) / (double)disk.SizeBytes;
                if (delta > 0.02)
                {
                    problems.Add($"Windows сообщает {Format.Bytes(disk.SizeBytes)}, а диск — {Format.Bytes(disk.IdentifyCapacityBytes.Value)}");
                }
            }

            if (HasSmartWarning(disk.Smart))
            {
                problems.Add("SMART показывает переназначенные или неисправимые сектора");
            }

            if (disk.Probe is { } probe)
            {
                var probeVerdict = JudgeProbe(probe, out string probeProblem);
                if (probeVerdict > verdict)
                {
                    verdict = probeVerdict;
                }

                if (probeProblem.Length > 0)
                {
                    problems.Add(probeProblem);
                }

                evidence.Add(new Evidence("FlashTester (реальный объём)",
                    $"Заявлено {Format.Bytes(probe.ClaimedBytes)}, реально хранит {Format.Bytes(probe.UsableBytes)}; " +
                    $"итог проверки: {probe.Status}."));
                foreach (var detail in probe.Details.Take(3))
                {
                    evidence.Add(new Evidence("FlashTester", detail));
                }
            }
            else if (!disk.IsSystemDisk)
            {
                limitations.Add($"Диск {disk.Number} ({disk.Model}): реальный объём не проверялся — нужен запуск с ключом --probe.");
            }
            else
            {
                limitations.Add($"Диск {disk.Number} ({disk.Model}): это системный диск, запись запрещена — реальный объём не измерялся (SC-005).");
            }

            if (disk.Limited)
            {
                limitations.AddRange(disk.Limitations);
            }
        }

        if (problems.Count > 0 && verdict < Verdict.Fake)
        {
            verdict = Verdict.Suspicious;
        }

        string summary = problems.Count > 0
            ? "Найдены расхождения: " + string.Join("; ", problems.Take(3)) + "."
            : primary.Probe is { } p && p.UsableBytes > 0
                ? $"Диск соответствует заявленному объёму ({Format.Bytes(p.UsableBytes)}); красных флагов нет."
                : "Красных флагов нет; реальный объём не измерялся, для этого нужен --probe.";

        if (limitations.Count > 0)
        {
            summary += " Часть проверок пропущена — см. «Ограничения».";
        }

        return new ComponentFinding
        {
            Component = ComponentId.Storage,
            Title = "Накопитель",
            Verdict = verdict,
            Claimed = $"{primary.Model} — {Format.Bytes(primary.SizeBytes)}",
            Actual = DescribeActual(primary),
            Summary = summary,
            Evidence = evidence,
            Raw = raw,
            Limited = limitations.Count > 0,
            Limitations = limitations.Distinct(StringComparer.Ordinal).ToArray(),
        };
    }

    private static Verdict JudgeProbe(CapacityProbeResult probe, out string problem)
    {
        problem = string.Empty;

        switch (probe.Status)
        {
            case "fake":
                problem = $"заявлено {Format.Bytes(probe.ClaimedBytes)}, реально хранит {Format.Bytes(probe.UsableBytes)}";
                return Verdict.Fake;

            case "defective":
                problem = "диск теряет или искажает записанные данные";
                return Verdict.Suspicious;

            case "read-only":
                problem = "диск не сохраняет запись (работает как карта только для чтения)";
                return Verdict.Suspicious;

            case "unreliable":
                problem = "диск отваливается или читает нестабильно";
                return Verdict.Suspicious;

            case "refused":
            case "error":
            case "cancelled":
                problem = "проверка объёма не выполнена: " + probe.Headline;
                return Verdict.Ok;
        }

        if (probe.ClaimedBytes > 0 && probe.UsableBytes > 0 && probe.UsableBytes < probe.ClaimedBytes * 0.9)
        {
            problem = $"заявлено {Format.Bytes(probe.ClaimedBytes)}, реально хранит {Format.Bytes(probe.UsableBytes)}";
            return Verdict.Fake;
        }

        return Verdict.Ok;
    }

    private static string DescribeActual(DiskInfo disk)
    {
        string bus = BusName(disk.Bus);
        if (disk.Probe is { } probe)
        {
            return $"{bus}, реально хранит {Format.Bytes(probe.UsableBytes)}";
        }

        if (disk.IdentifyCapacityBytes is > 0)
        {
            return $"{bus}, паспорт диска: {Format.Bytes(disk.IdentifyCapacityBytes.Value)}";
        }

        return $"{bus}, Windows видит {Format.Bytes(disk.SizeBytes)}; паспорт диска не прочитан";
    }

    private static bool LooksLikeFakeBusSwap(DiskInfo disk)
    {
        string model = disk.Model.ToUpperInvariant();
        string bus = disk.Bus.ToUpperInvariant();

        // "M.2" is a connector, not a protocol: "M.2-SATA-BS26b" is an honest name for a SATA
        // drive in an M.2 slot, so only NVMe/PCIe in the name counts as a protocol claim.
        bool claimsNvme = model.Contains("NVME", StringComparison.Ordinal)
                          || model.Contains("PCIE", StringComparison.Ordinal)
                          || model.Contains("PCI-E", StringComparison.Ordinal);
        bool claimsSsd = claimsNvme || model.Contains("SSD", StringComparison.Ordinal);

        if (claimsNvme && bus is not "NVME")
        {
            return true;
        }

        if (claimsSsd && bus is "USB" or "SD" or "MMC")
        {
            return true;
        }

        return disk.UsbLink.Contains("USB 2", StringComparison.OrdinalIgnoreCase) && claimsSsd;
    }

    private static bool SomethingIsPrintable(string value) =>
        value.Length >= 4 && value.All(c => c is >= (char)0x20 and <= (char)0x7E);

    private static bool HasSmartWarning(IReadOnlyDictionary<string, string> smart)
    {
        foreach (string key in new[] { "reallocated", "pending", "uncorrectable", "crc" })
        {
            if (smart.TryGetValue(key, out var value) && int.TryParse(value, out int number) && number > 0)
            {
                return true;
            }
        }

        return false;
    }

    public static string BusName(string bus) =>
        BusNames.TryGetValue(bus, out var name) ? name : (string.IsNullOrWhiteSpace(bus) ? "неизвестная шина" : bus);
}
