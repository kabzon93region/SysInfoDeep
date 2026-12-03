using SysInfoDeep.Core.Models;
using SysInfoDeep.Core.Probes;

namespace SysInfoDeep.Core.Analysis;

/// <summary>
/// RAM verdict (FR-007, FR-016). Compares what Windows can use with what the firmware
/// says is installed and what the module table lists.
/// </summary>
public static class RamAnalyzer
{
    public static ComponentFinding Analyze(RamReport report)
    {
        var evidence = new List<Evidence>();
        var raw = new Dictionary<string, string>(StringComparer.Ordinal);
        var limitations = new List<string>(report.Limitations);

        long installed = report.InstalledBytes;
        long usable = report.AvailableToOsBytes;
        long reserved = report.ReservedBytes;
        long tolerance = Math.Max(1_500_000_000L, (long)(installed * 0.10));

        raw["api.totalPhysBytes"] = usable.ToString();
        raw["firmware.installedBytes"] = installed.ToString();
        raw["firmware.reservedBytes"] = reserved.ToString();
        raw["smbios.modules"] = report.Modules.Count.ToString();
        raw["smbios.moduleTotalBytes"] = report.ModuleTotalBytes.ToString();
        foreach (var module in report.Modules.Select((value, index) => (value, index)))
        {
            string key = $"smbios.module[{module.index}]";
            raw[key] = $"{module.value.SizeBytes} bytes, {module.value.MemoryType}, {module.value.SpeedMhz} MHz, " +
                       $"{module.value.Manufacturer} {module.value.PartNumber}, {module.value.Locator}".Trim();
        }

        evidence.Add(new Evidence("Windows (GlobalMemoryStatusEx)", $"Windows может использовать {Format.BytesBinary(usable)}."));
        if (installed > 0)
        {
            evidence.Add(new Evidence("Прошивка (GetPhysicallyInstalledSystemMemory)", $"Установлено {Format.BytesBinary(installed)}; разница {Format.BytesBinary(reserved)}."));
        }

        if (report.Modules.Count > 0)
        {
            string modules = string.Join(", ", report.Modules.Select(m =>
                $"{(string.IsNullOrWhiteSpace(m.Locator) ? "модуль" : m.Locator)} {Format.BytesBinary(m.SizeBytes)} {m.MemoryType} {m.SpeedMhz} МГц".Trim()));
            evidence.Add(new Evidence("Модули (" + report.ModuleSource + ")", modules));
        }

        Verdict verdict = Verdict.Ok;
        string summary;
        string claimed = installed > 0 ? $"{Format.BytesBinary(installed)} установлено" : "объём не заявлен";
        string actual = $"{Format.BytesBinary(usable)} доступно Windows";

        if (usable <= 0 && installed <= 0)
        {
            verdict = Verdict.Unknown;
            summary = "Не удалось прочитать объём памяти: ни Windows, ни прошивка не ответили.";
            limitations.Add("Проверка памяти невозможна: нет данных об объёме.");
        }
        else if (usable > 0 && installed > 0 && usable < installed * 0.5)
        {
            verdict = Verdict.Fake;
            summary =
                $"Заявлено {Format.BytesBinary(installed)} памяти, а Windows может использовать только {Format.BytesBinary(usable)}: " +
                "так бывает, когда реальных модулей меньше, чем записано в прошивке.";
        }
        else if (installed > 0 && usable > installed + tolerance)
        {
            verdict = Verdict.Suspicious;
            summary = $"Windows видит {Format.BytesBinary(usable)}, а прошивка сообщает о {Format.BytesBinary(installed)}: данные уровней расходятся.";
        }
        else if (installed > 0 && reserved > tolerance)
        {
            verdict = Verdict.Suspicious;
            summary = $"Установлено {Format.BytesBinary(installed)}, но {Format.BytesBinary(reserved)} недоступны — больше, чем обычно резервирует прошивка и видеопамять.";
        }
        else if (report.Modules.Count > 0 && installed > 0 && report.ModuleTotalBytes > 0 && report.ModuleTotalBytes < installed - tolerance)
        {
            verdict = Verdict.Suspicious;
            summary = $"Прошивка сообщает об {Format.BytesBinary(installed)}, а в таблице модулей перечислено только {Format.BytesBinary(report.ModuleTotalBytes)}.";
        }
        else if (installed > 0 && reserved > 0)
        {
            summary = $"Заявлено {Format.BytesBinary(installed)}, доступно {Format.BytesBinary(usable)} (обычный резерв прошивки — {Format.BytesBinary(reserved)}).";
        }
        else
        {
            summary = $"Установлено {Format.BytesBinary(installed)}, доступно {Format.BytesBinary(usable)}; противоречий нет.";
        }

        if (report.Modules.Count == 0)
        {
            limitations.Add("Список модулей памяти не прочитан: вывод сделан по объёмам от Windows и прошивки.");
        }

        if (!report.SmbiosAvailable && installed > 0)
        {
            limitations.Add("SMBIOS недоступен без прав администратора: модель и частота модулей не проверены (EC-003).");
        }

        return new ComponentFinding
        {
            Component = ComponentId.Ram,
            Title = "Оперативная память",
            Verdict = verdict,
            Claimed = claimed,
            Actual = actual,
            Summary = summary,
            Evidence = evidence,
            Raw = raw,
            Limited = limitations.Count > 0,
            Limitations = limitations,
        };
    }
}
