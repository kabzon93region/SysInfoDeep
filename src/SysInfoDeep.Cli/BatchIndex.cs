using System.Globalization;
using System.Text;

namespace SysInfoDeep.Cli;

/// <summary>Appends one line per machine to index.csv in batch mode (FR-018).</summary>
internal static class BatchIndex
{
    private static readonly UTF8Encoding Utf8WithBom = new(encoderShouldEmitUTF8Identifier: true);
    private static readonly UTF8Encoding Utf8NoBom = new(encoderShouldEmitUTF8Identifier: false);

    public static void Append(string directory, SysInfoDeep.Core.Models.Passport passport, SysInfoDeep.Core.Report.ReportFiles files)
    {
        Directory.CreateDirectory(directory);
        string path = Path.Combine(directory, "index.csv");
        bool exists = File.Exists(path);

        var builder = new StringBuilder();
        if (!exists)
        {
            builder.AppendLine("time;machine;host;overall;cpu;ram;storage;gpu;md;txt;json;dataSha256");
        }

        builder.Append(Quote(passport.StartedAt.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture))).Append(';');
        builder.Append(Quote(passport.Machine.ShortId)).Append(';');
        builder.Append(Quote(passport.Machine.HostName)).Append(';');
        builder.Append(Quote(SysInfoDeep.Core.Analysis.Format.VerdictWord(passport.Overall))).Append(';');
        foreach (var component in new[]
                 {
                     SysInfoDeep.Core.Models.ComponentId.Cpu,
                     SysInfoDeep.Core.Models.ComponentId.Ram,
                     SysInfoDeep.Core.Models.ComponentId.Storage,
                     SysInfoDeep.Core.Models.ComponentId.Gpu,
                 })
        {
            var finding = passport.Findings.FirstOrDefault(f => f.Component == component);
            builder.Append(Quote(finding is null ? "нет данных" : SysInfoDeep.Core.Analysis.Format.VerdictWord(finding.Verdict))).Append(';');
        }

        builder.Append(Quote(files.MarkdownPath)).Append(';');
        builder.Append(Quote(files.TextPath)).Append(';');
        builder.Append(Quote(files.JsonPath ?? string.Empty)).Append(';');
        builder.Append(Quote(files.DataHash));
        builder.AppendLine();

        if (exists)
        {
            File.AppendAllText(path, builder.ToString(), Utf8NoBom);
        }
        else
        {
            File.WriteAllText(path, builder.ToString(), Utf8WithBom);
        }
    }

    private static string Quote(string value) => "\"" + value.Replace("\"", "\"\"", StringComparison.Ordinal) + "\"";
}
