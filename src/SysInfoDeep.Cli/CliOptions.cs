using System.Globalization;

namespace SysInfoDeep.Cli;

/// <summary>
/// Command line of the portable exe. Defaults are chosen so that a double click does the right
/// thing: a quick, non-destructive check with reports saved next to the exe (FR-001, FR-023, FR-024).
/// </summary>
internal sealed class CliOptions
{
    public bool ShowHelp { get; private set; }

    public bool ShowVersion { get; private set; }

    public bool ShowLicenses { get; private set; }

    public string? Error { get; private set; }

    public string? OutDirectory { get; private set; }

    public string? ReportFile { get; private set; }

    public string? BatchDirectory { get; private set; }

    public bool AlsoJson { get; private set; }

    public bool NoColor { get; private set; }

    public bool Quiet { get; private set; }

    public bool NoPause { get; private set; }

    public bool ListDisks { get; private set; }

    public int? ProbeDisk { get; private set; }

    public bool ConsentGiven { get; private set; }

    public TimeSpan ProbeTimeout { get; private set; } = TimeSpan.FromMinutes(5);

    public bool IsBatch => !string.IsNullOrWhiteSpace(BatchDirectory);

    public static CliOptions Parse(string[] args)
    {
        var options = new CliOptions();

        for (int i = 0; i < args.Length; i++)
        {
            string arg = args[i];
            switch (arg)
            {
                case "--help":
                case "-h":
                case "/?":
                case "/help":
                    options.ShowHelp = true;
                    continue;

                case "--version":
                case "-v":
                    options.ShowVersion = true;
                    continue;

                case "--licenses":
                    options.ShowLicenses = true;
                    continue;

                case "--quick":
                    continue;

                case "--json":
                    options.AlsoJson = true;
                    continue;

                case "--no-color":
                    options.NoColor = true;
                    continue;

                case "--quiet":
                    options.Quiet = true;
                    continue;

                case "--no-pause":
                    options.NoPause = true;
                    continue;

                case "--list":
                    options.ListDisks = true;
                    continue;

                // The flag text is the contract between the parser, the guard and the help screen,
                // so it is read from the one constant instead of being copied here.
                case SysInfoDeep.Storage.SystemDiskGuard.ConsentFlag:
                    options.ConsentGiven = true;
                    continue;

                case "--out":
                    if (!TryTakeValue(args, ref i, out string outValue, options))
                    {
                        return options;
                    }

                    options.OutDirectory = outValue;
                    continue;

                case "--report":
                    if (!TryTakeValue(args, ref i, out string reportValue, options))
                    {
                        return options;
                    }

                    options.ReportFile = reportValue;
                    continue;

                case "--batch-dir":
                    if (!TryTakeValue(args, ref i, out string batchValue, options))
                    {
                        return options;
                    }

                    options.BatchDirectory = batchValue;
                    continue;

                case "--probe":
                case "--probe-disk":
                    if (!TryTakeValue(args, ref i, out string diskValue, options))
                    {
                        return options;
                    }

                    if (!int.TryParse(diskValue, NumberStyles.Integer, CultureInfo.InvariantCulture, out int diskNumber) || diskNumber < 0)
                    {
                        options.Error = $"После {arg} нужен номер диска, например: {arg} 1 (список дисков: --list).";
                        return options;
                    }

                    options.ProbeDisk = diskNumber;
                    continue;

                case "--probe-timeout":
                    if (!TryTakeValue(args, ref i, out string timeoutValue, options))
                    {
                        return options;
                    }

                    if (!int.TryParse(timeoutValue, NumberStyles.Integer, CultureInfo.InvariantCulture, out int seconds) || seconds <= 0)
                    {
                        options.Error = "После --probe-timeout нужно число секунд, например: --probe-timeout 300.";
                        return options;
                    }

                    options.ProbeTimeout = TimeSpan.FromSeconds(seconds);
                    continue;

                default:
                    options.Error = $"Неизвестный параметр «{arg}». Запустите SysInfoDeep.exe --help, чтобы увидеть список.";
                    return options;
            }
        }

        if (options.ProbeDisk is not null && !options.ConsentGiven)
        {
            options.Error = "Проверка реального объёма перезаписывает диск. Добавьте " +
                            SysInfoDeep.Storage.SystemDiskGuard.ConsentFlag +
                            ", если это ваш диск и данные не нужны.";
            return options;
        }

        if (options.IsBatch && !string.IsNullOrWhiteSpace(options.ReportFile))
        {
            options.Error = "Нельзя одновременно --report и --batch-dir: в режиме партии имя отчёта строится по машине.";
            return options;
        }

        return options;
    }

    private static bool TryTakeValue(string[] args, ref int index, out string value, CliOptions options)
    {
        if (index + 1 >= args.Length || args[index + 1].StartsWith("--", StringComparison.Ordinal))
        {
            options.Error = $"Параметр {args[index]} требует значения.";
            value = string.Empty;
            return false;
        }

        value = args[index + 1];
        index++;
        return true;
    }
}
