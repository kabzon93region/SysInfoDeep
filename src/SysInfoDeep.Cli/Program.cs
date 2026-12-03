using System.Reflection;

namespace SysInfoDeep.Cli;

/// <summary>Entry point of the portable exe. Runs the check and returns a shell exit code.</summary>
internal static class Program
{
    /// <summary>Program version shown in reports and in --version.</summary>
    public static string Version { get; } = ReadVersion();

    public static async Task<int> Main(string[] args)
    {
        bool unicode = ConsoleUi.TryEnableUnicode();
        bool interactive = Environment.UserInteractive && !Console.IsInputRedirected;

        try
        {
            Console.Title = "SysInfoDeep — паспорт железа";
        }
        catch (Exception)
        {
            // The title is a nicety; some hosts do not allow it.
        }

        var options = CliOptions.Parse(args);
        if (options.ShowHelp)
        {
            ConsoleUi.WriteHelp();
            return 0;
        }

        if (options.ShowVersion)
        {
            ConsoleUi.WriteVersion(Version);
            return 0;
        }

        if (options.ShowLicenses)
        {
            ConsoleUi.WriteLicenses();
            return 0;
        }

        if (options.Error is not null)
        {
            ConsoleUi.WriteUsageError(options.Error);
            return 64;
        }

        var ui = new ConsoleUi(options.NoColor, options.Quiet, unicode);
        int exitCode;
        try
        {
            var runner = new CheckRunner(options, ui);
            exitCode = await runner.RunAsync(CancellationToken.None).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            ui.Error(ex.Message);
            return 3;
        }

        // A double click closes the console immediately; keep the result readable (FR-023).
        if (interactive && !options.NoPause && args.Length == 0)
        {
            Console.WriteLine();
            Console.WriteLine("Нажмите любую клавишу, чтобы закрыть окно...");
            Console.ReadKey(intercept: true);
        }

        return exitCode;
    }

    private static string ReadVersion()
    {
        var assembly = Assembly.GetEntryAssembly() ?? typeof(Program).Assembly;
        string informational = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? string.Empty;
        if (!string.IsNullOrWhiteSpace(informational))
        {
            int plus = informational.IndexOf('+');
            return plus > 0 ? informational[..plus] : informational;
        }

        return assembly.GetName().Version?.ToString(3) ?? "0.0.0";
    }
}
