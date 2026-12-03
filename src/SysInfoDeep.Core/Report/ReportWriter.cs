using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using SysInfoDeep.Core.Analysis;
using SysInfoDeep.Core.Models;

namespace SysInfoDeep.Core.Report;

/// <summary>Result of writing the report files.</summary>
public sealed record ReportFiles
{
    public required string MarkdownPath { get; init; }
    public required string TextPath { get; init; }
    public string? JsonPath { get; init; }
    public required string DataHash { get; init; }
    public string MarkdownHash { get; init; } = string.Empty;
    public string TextHash { get; init; } = string.Empty;
    public IReadOnlyList<string> Warnings { get; init; } = Array.Empty<string>();
}

/// <summary>
/// Builds the human-readable passport. Every run writes .md and .txt (FR-017, SC-006):
/// machine, time, version, claimed/actual table, verdicts, evidence, raw values and SHA-256.
/// </summary>
public static class ReportWriter
{
    private static readonly UTF8Encoding Utf8WithBom = new(encoderShouldEmitUTF8Identifier: true);

    public static ReportFiles Write(Passport passport, ReportTarget target)
    {
        var warnings = new List<string>();
        var snapshot = PassportSnapshot.FromPassport(passport);
        string json = snapshot.ToJson();
        string dataHash = PassportSnapshot.ComputeHash(json);

        Directory.CreateDirectory(target.Directory);

        string markdown = BuildMarkdown(passport, json, dataHash);
        string text = BuildText(passport, json, dataHash);

        File.WriteAllText(target.MarkdownPath, markdown, Utf8WithBom);
        File.WriteAllText(target.TextPath, text, Utf8WithBom);

        string? jsonPath = null;
        if (target.AlsoJson)
        {
            jsonPath = target.JsonPath;
            File.WriteAllText(jsonPath, json, Utf8WithBom);
        }

        return new ReportFiles
        {
            MarkdownPath = target.MarkdownPath,
            TextPath = target.TextPath,
            JsonPath = jsonPath,
            DataHash = dataHash,
            MarkdownHash = FileHash(target.MarkdownPath),
            TextHash = FileHash(target.TextPath),
            Warnings = warnings,
        };
    }

    public static string BuildMarkdown(Passport passport, string json, string dataHash)
    {
        var builder = new StringBuilder();
        var machine = passport.Machine;
        string machineTitle = string.IsNullOrWhiteSpace(machine.Model) ? machine.HostName : $"{machine.HostName} — {machine.Model}";

        builder.AppendLine($"# Паспорт железа — {machineTitle}");
        builder.AppendLine();
        builder.AppendLine("| Параметр | Значение |");
        builder.AppendLine("|---|---|");
        builder.AppendLine($"| Дата проверки | {Format.DateTime(passport.StartedAt.ToLocalTime())} |");
        builder.AppendLine($"| Программа | SysInfoDeep {machine.ToolVersion} ({machine.RuntimeVersion}) |");
        builder.AppendLine($"| Изготовитель / модель | {Cell(Join(machine.Manufacturer, machine.Model))} |");
        builder.AppendLine($"| Windows | {Cell(machine.OsName + " " + machine.OsVersion)} |");
        builder.AppendLine($"| Разрядность | {machine.Architecture} |");
        builder.AppendLine($"| Права | {(machine.IsElevated ? "администратор (полная проверка)" : "ограниченные (часть проверок пропущена)")} |");
        builder.AppendLine($"| Время проверки | {Format.Duration(passport.Duration)} |");
        builder.AppendLine($"| Итоговый вердикт | {Format.VerdictSymbol(passport.Overall)} **{Format.VerdictWord(passport.Overall)}** |");
        builder.AppendLine();

        builder.AppendLine("## Что не так");
        builder.AppendLine();
        var problems = passport.Findings.Where(f => f.Verdict >= Verdict.Suspicious).ToList();
        if (problems.Count == 0)
        {
            builder.AppendLine("Противоречий между заявленным и реальным не найдено.");
        }
        else
        {
            int index = 1;
            foreach (var finding in problems.OrderByDescending(f => f.Verdict))
            {
                builder.AppendLine($"{index++}. **{finding.Title}** — {finding.Summary}");
            }
        }

        builder.AppendLine();
        builder.AppendLine("## Сводка");
        builder.AppendLine();
        builder.AppendLine("| Компонент | Заявлено | Реально | Вердикт |");
        builder.AppendLine("|---|---|---|---|");
        foreach (var finding in passport.Findings)
        {
            builder.AppendLine($"| {Cell(finding.Title)} | {Cell(finding.Claimed)} | {Cell(finding.Actual)} | {Format.VerdictSymbol(finding.Verdict)} {Format.VerdictWord(finding.Verdict)} |");
        }

        builder.AppendLine();
        foreach (var finding in passport.Findings)
        {
            builder.AppendLine($"## {finding.Title} — {Format.VerdictSymbol(finding.Verdict)} {Format.VerdictWord(finding.Verdict)}");
            builder.AppendLine();
            builder.AppendLine($"**Заявлено:** {finding.Claimed}");
            builder.AppendLine();
            builder.AppendLine($"**Реально:** {finding.Actual}");
            builder.AppendLine();
            builder.AppendLine($"**Что это значит:** {finding.Summary}");
            builder.AppendLine();
            if (finding.Evidence.Count > 0)
            {
                builder.AppendLine("**Улики:**");
                builder.AppendLine();
                foreach (var evidence in finding.Evidence)
                {
                    builder.AppendLine($"- **{evidence.Source}:** {evidence.Detail}");
                }

                builder.AppendLine();
            }

            if (finding.Limitations.Count > 0)
            {
                builder.AppendLine("**Ограничения проверки:**");
                builder.AppendLine();
                foreach (var limitation in finding.Limitations)
                {
                    builder.AppendLine($"- {limitation}");
                }

                builder.AppendLine();
            }
        }

        if (passport.Notes.Count > 0)
        {
            builder.AppendLine("## Примечания");
            builder.AppendLine();
            foreach (var note in passport.Notes)
            {
                builder.AppendLine($"- {note}");
            }

            builder.AppendLine();
        }

        builder.AppendLine("## Сырые данные");
        builder.AppendLine();
        builder.AppendLine("```json");
        builder.AppendLine(json);
        builder.AppendLine("```");
        builder.AppendLine();
        builder.AppendLine("## Контроль целостности");
        builder.AppendLine();
        builder.AppendLine($"SHA-256 данных (JSON выше): `{dataHash}`");
        builder.AppendLine();
        builder.AppendLine("Чтобы проверить, что отчёт не изменён: сохраните блок JSON в файл и вычислите SHA-256 — значение должно совпасть.");
        builder.AppendLine();
        builder.AppendLine("Отчёт создан локально. Серийные номера и ключи остаются в этом файле и не передаются в сеть.");
        builder.AppendLine();

        return builder.ToString();
    }

    public static string BuildText(Passport passport, string json, string dataHash)
    {
        var builder = new StringBuilder();
        var machine = passport.Machine;
        const int width = 92;

        builder.AppendLine(new string('=', width));
        builder.AppendLine(Center($"ПАСПОРТ ЖЕЛЕЗА — {machine.HostName}", width));
        builder.AppendLine(new string('=', width));
        builder.AppendLine($"Дата проверки   : {Format.DateTime(passport.StartedAt.ToLocalTime())}");
        builder.AppendLine($"Программа       : SysInfoDeep {machine.ToolVersion} ({machine.RuntimeVersion})");
        builder.AppendLine($"Машина          : {Join(machine.Manufacturer, machine.Model)}");
        builder.AppendLine($"Windows         : {machine.OsName} {machine.OsVersion} ({machine.Architecture})");
        builder.AppendLine($"Права           : {(machine.IsElevated ? "администратор (полная проверка)" : "ограниченные (часть проверок пропущена)")}");
        builder.AppendLine($"Время проверки  : {Format.Duration(passport.Duration)}");
        builder.AppendLine($"ИТОГ            : {Format.VerdictSymbol(passport.Overall)} {Format.VerdictWord(passport.Overall)}");
        builder.AppendLine();

        builder.AppendLine("СВОДКА");
        builder.AppendLine(new string('-', width));
        foreach (var finding in passport.Findings)
        {
            string line = $"{finding.Title} — {Format.VerdictWord(finding.Verdict)}";
            builder.AppendLine(line);
            builder.AppendLine(Wrap("   Заявлено: " + finding.Claimed, width));
            builder.AppendLine(Wrap("   Реально : " + finding.Actual, width));
            builder.AppendLine(Wrap("   Вердикт : " + finding.Summary, width));
            builder.AppendLine();
        }

        foreach (var finding in passport.Findings)
        {
            builder.AppendLine();
            builder.AppendLine($"{finding.Title.ToUpperInvariant()} — {Format.VerdictWord(finding.Verdict)}");
            builder.AppendLine(new string('-', width));
            builder.AppendLine(Wrap("Заявлено: " + finding.Claimed, width));
            builder.AppendLine(Wrap("Реально : " + finding.Actual, width));
            builder.AppendLine(Wrap("Вывод   : " + finding.Summary, width));
            if (finding.Evidence.Count > 0)
            {
                builder.AppendLine("Улики:");
                foreach (var evidence in finding.Evidence)
                {
                    builder.AppendLine(Wrap($"  - {evidence.Source}: {evidence.Detail}", width));
                }
            }

            if (finding.Limitations.Count > 0)
            {
                builder.AppendLine("Ограничения проверки:");
                foreach (var limitation in finding.Limitations)
                {
                    builder.AppendLine(Wrap("  - " + limitation, width));
                }
            }
        }

        if (passport.Notes.Count > 0)
        {
            builder.AppendLine();
            builder.AppendLine("ПРИМЕЧАНИЯ");
            builder.AppendLine(new string('-', width));
            foreach (var note in passport.Notes)
            {
                builder.AppendLine(Wrap("- " + note, width));
            }
        }

        builder.AppendLine();
        builder.AppendLine("СЫРЫЕ ДАННЫЕ (JSON)");
        builder.AppendLine(new string('-', width));
        builder.AppendLine(json);
        builder.AppendLine();
        builder.AppendLine("КОНТРОЛЬ ЦЕЛОСТНОСТИ");
        builder.AppendLine(new string('-', width));
        builder.AppendLine("SHA-256 данных: " + dataHash);
        builder.AppendLine("Отчёт создан локально; серийные номера и ключи остаются в этом файле.");
        builder.AppendLine();

        return builder.ToString();
    }

    private static string FileHash(string path)
    {
        try
        {
            using var stream = File.OpenRead(path);
            return Convert.ToHexString(SHA256.HashData(stream)).ToLowerInvariant();
        }
        catch (Exception)
        {
            return string.Empty;
        }
    }

    private static string Join(string left, string right)
    {
        if (string.IsNullOrWhiteSpace(left))
        {
            return string.IsNullOrWhiteSpace(right) ? "не указано" : right.Trim();
        }

        return string.IsNullOrWhiteSpace(right) ? left.Trim() : $"{left.Trim()} / {right.Trim()}";
    }

    private static string Cell(string value) => value.Replace("|", "\\|", StringComparison.Ordinal).Replace("\r", " ").Replace("\n", " ");

    private static string Center(string value, int width) =>
        value.Length >= width ? value : new string(' ', (width - value.Length) / 2) + value;

    private static string Wrap(string value, int width)
    {
        if (value.Length <= width)
        {
            return value;
        }

        var builder = new StringBuilder();
        var words = value.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        string indent = value.StartsWith("   ", StringComparison.Ordinal) ? "   " : string.Empty;
        int lineLength = 0;

        foreach (var word in words)
        {
            if (lineLength == 0)
            {
                builder.Append(indent).Append(word);
                lineLength = indent.Length + word.Length;
                continue;
            }

            if (lineLength + 1 + word.Length > width)
            {
                builder.AppendLine();
                builder.Append(indent).Append(word);
                lineLength = indent.Length + word.Length;
            }
            else
            {
                builder.Append(' ').Append(word);
                lineLength += 1 + word.Length;
            }
        }

        return builder.ToString();
    }

    /// <summary>Used by tests to check that the report carries every required section.</summary>
    public static IReadOnlyList<string> RequiredSections { get; } = new[]
    {
        "Сводка",
        "Заявлено",
        "Реально",
        "Контроль целостности",
        "SHA-256 данных",
    };

    internal static string FormatSeconds(double seconds) =>
        seconds.ToString("0.0", CultureInfo.InvariantCulture).Replace('.', ',');
}
