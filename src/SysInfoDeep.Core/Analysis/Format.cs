using System.Globalization;
using System.Text;
using SysInfoDeep.Core.Models;

namespace SysInfoDeep.Core.Analysis;

/// <summary>Russian words and number formatting shared by the console and the report files.</summary>
public static class Format
{
    public static string VerdictWord(Verdict verdict) => verdict switch
    {
        Verdict.Ok => "OK",
        Verdict.Suspicious => "ПОДОЗРИТЕЛЬНО",
        Verdict.Fake => "ПОДДЕЛКА",
        _ => "НЕ ПРОВЕРЕНО",
    };

    public static string VerdictSymbol(Verdict verdict) => verdict switch
    {
        Verdict.Ok => "✅",
        Verdict.Suspicious => "⚠️",
        Verdict.Fake => "❌",
        _ => "•",
    };

    /// <summary>ASCII fallback for consoles whose font cannot draw the symbols.</summary>
    public static string VerdictAscii(Verdict verdict) => verdict switch
    {
        Verdict.Ok => "[OK]",
        Verdict.Suspicious => "[!]",
        Verdict.Fake => "[X]",
        _ => "[?]",
    };

    public static string Bytes(long bytes)
    {
        if (bytes <= 0)
        {
            return "0 Б";
        }

        double value;
        string unit;
        if (bytes >= 1_000_000_000_000L)
        {
            value = bytes / 1e12;
            unit = "ТБ";
        }
        else if (bytes >= 1_000_000_000L)
        {
            value = bytes / 1e9;
            unit = "ГБ";
        }
        else if (bytes >= 1_000_000L)
        {
            value = bytes / 1e6;
            unit = "МБ";
        }
        else if (bytes >= 1_000L)
        {
            value = bytes / 1e3;
            unit = "КБ";
        }
        else
        {
            return bytes + " Б";
        }

        string number = value >= 100 ? value.ToString("0", CultureInfo.InvariantCulture)
            : value >= 10 ? value.ToString("0.#", CultureInfo.InvariantCulture)
            : value.ToString("0.##", CultureInfo.InvariantCulture);

        return number.Replace('.', ',') + " " + unit;
    }

    public static string BytesExact(long bytes) => bytes.ToString("N0", CultureInfo.InvariantCulture).Replace(',', ' ') + " байт";

    /// <summary>
    /// Memory and cache sizes as Windows shows them (1024-based). Drive makers use 1000-based
    /// units, so disks keep <see cref="Bytes"/> instead.
    /// </summary>
    public static string BytesBinary(long bytes)
    {
        if (bytes <= 0)
        {
            return "0 Б";
        }

        double value;
        string unit;
        if (bytes >= 1024L * 1024 * 1024)
        {
            value = bytes / (1024.0 * 1024 * 1024);
            unit = "ГБ";
        }
        else if (bytes >= 1024L * 1024)
        {
            value = bytes / (1024.0 * 1024);
            unit = "МБ";
        }
        else if (bytes >= 1024)
        {
            value = bytes / 1024.0;
            unit = "КБ";
        }
        else
        {
            return bytes + " Б";
        }

        string number = value >= 100 ? value.ToString("0", CultureInfo.InvariantCulture)
            : value >= 10 ? value.ToString("0.#", CultureInfo.InvariantCulture)
            : value.ToString("0.##", CultureInfo.InvariantCulture);

        return number.Replace('.', ',') + " " + unit;
    }

    public static string DateTime(DateTimeOffset value) =>
        value.ToString("dd.MM.yyyy HH:mm:ss", CultureInfo.InvariantCulture) + $" (UTC{value:zzz})";

    public static string Duration(TimeSpan value) =>
        value.TotalSeconds < 60
            ? value.TotalSeconds.ToString("0.0", CultureInfo.InvariantCulture).Replace('.', ',') + " с"
            : $"{(int)value.TotalMinutes} мин {value.Seconds} с";

    public static string List(IEnumerable<string> values)
    {
        var items = values.Where(v => !string.IsNullOrWhiteSpace(v)).ToList();
        return items.Count == 0 ? "—" : string.Join("; ", items);
    }

    public static string JoinLines(IEnumerable<string> values)
    {
        var builder = new StringBuilder();
        foreach (var value in values.Where(v => !string.IsNullOrWhiteSpace(v)))
        {
            builder.AppendLine("- " + value);
        }

        return builder.ToString();
    }
}
