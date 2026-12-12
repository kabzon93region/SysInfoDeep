using System.Text;
using SysInfoDeep.Core.Analysis;
using SysInfoDeep.Core.Models;
using SysInfoDeep.Core.Report;

namespace SysInfoDeep.Cli;

/// <summary>
/// Console rendering (FR-023, SC-009): Russian, a summary at the top, verdicts in words plus a
/// symbol, no hex dumps. Colours and Unicode symbols fall back to plain ASCII when the console
/// cannot show them.
/// </summary>
internal sealed class ConsoleUi
{
    private const int DotsWidth = 34;
    private readonly bool _color;
    private readonly bool _unicode;
    private readonly bool _quiet;

    public ConsoleUi(bool noColor, bool quiet, bool unicode)
    {
        _quiet = quiet;
        _unicode = unicode;
        _color = !noColor && !Console.IsOutputRedirected;
    }

    /// <summary>Switches the console to UTF-8 so Russian and ✅/⚠️/❌ render where possible.</summary>
    public static bool TryEnableUnicode()
    {
        try
        {
            Console.OutputEncoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
            return true;
        }
        catch (Exception)
        {
            return false;
        }
    }

    public void Banner(string version, MachineInfo machine)
    {
        WriteLine();
        WriteColored(" SysInfoDeep " + version + " — честный паспорт железа", ConsoleColor.Cyan);
        WriteColored(" Машина: " + machine.HostName + (string.IsNullOrWhiteSpace(machine.Model) ? string.Empty : " (" + machine.Model + ")"), ConsoleColor.DarkGray);
        WriteColored(" Windows: " + machine.OsName + ", " + machine.OsVersion, ConsoleColor.DarkGray);
        if (!machine.IsElevated)
        {
            WriteColored(" Права: ограниченные — часть проверок будет пропущена (запустите от администратора для полной проверки).", ConsoleColor.Yellow);
        }

        WriteLine();
    }

    public void Stage(int index, int total, string title, string result, TimeSpan elapsed)
    {
        if (_quiet)
        {
            return;
        }

        string prefix = $"[{index}/{total}] {title} ";
        string dots = new('.', Math.Max(3, DotsWidth - prefix.Length));
        string suffix = $" {result}  {Format.Duration(elapsed)}";
        WriteLine(prefix + dots + suffix);
    }

    public void Summary(Passport passport)
    {
        WriteLine();
        WriteColored("========================= СВОДКА =========================", ConsoleColor.Cyan);
        foreach (var finding in passport.Findings)
        {
            WriteLine();
            WriteColored($"{finding.Title.ToUpperInvariant()} — {VerdictText(finding.Verdict)}", ColorFor(finding.Verdict));
            WriteLine("   Заявлено: " + finding.Claimed);
            WriteLine("   Реально : " + finding.Actual);
            WriteLine("   Почему  : " + finding.Summary);
            if (finding.Evidence.Count > 0)
            {
                WriteLine("   Улика   : " + finding.Evidence[0].Source + ": " + finding.Evidence[0].Detail);
            }

            if (finding.Limited)
            {
                WriteColored("   Ограничено: проверка неполная, подробности в отчёте.", ConsoleColor.DarkYellow);
            }
        }

        WriteLine();
        WriteColored("========================= ИТОГ ==========================", ConsoleColor.Cyan);
        string verdictLine = Format.VerdictWord(passport.Overall);
        WriteColored("  " + VerdictText(passport.Overall) + "   (" + Format.Duration(passport.Duration) + ")", ColorFor(passport.Overall));
        switch (passport.Overall)
        {
            case Verdict.Fake:
                WriteLine("  Железо не соответствует заявленному. Покажите отчёт продавцу —");
                WriteLine("  в нём записаны заявленные и реальные значения и контрольная сумма.");
                break;
            case Verdict.Suspicious:
                WriteLine("  Есть расхождения. Проверьте отчёт: возможно, нужна повторная проверка");
                WriteLine("  с правами администратора или с чистой загрузкой Windows.");
                break;
            case Verdict.Ok:
                WriteLine("  Противоречий не найдено.");
                break;
            default:
                WriteLine("  Проверка не дала достаточных данных — смотрите отчёт.");
                break;
        }
    }

    public void ReportSaved(ReportFiles files, ReportTarget target)
    {
        WriteLine();
        WriteColored("Отчёт сохранён:", ConsoleColor.Cyan);
        WriteLine("  " + files.MarkdownPath);
        WriteLine("  " + files.TextPath);
        if (files.JsonPath is not null)
        {
            WriteLine("  " + files.JsonPath);
        }

        WriteColored("  SHA-256 данных: " + files.DataHash, ConsoleColor.DarkGray);
        if (target.FallbackUsed)
        {
            WriteColored("  " + target.FallbackReason, ConsoleColor.Yellow);
        }
    }

    public void Info(string text) => WriteLine(text);

    public void Note(string text) => WriteColored("  " + text, ConsoleColor.DarkGray);

    public void Warning(string text) => WriteColored("  " + text, ConsoleColor.Yellow);

    public void Error(string text)
    {
        if (_color)
        {
            Console.ForegroundColor = ConsoleColor.Red;
        }

        Console.Error.WriteLine("Ошибка: " + text);
        if (_color)
        {
            Console.ResetColor();
        }
    }

    public bool Confirm(string question)
    {
        if (Console.IsInputRedirected)
        {
            return false;
        }

        WriteColored(question, ConsoleColor.Yellow);
        string? answer = Console.ReadLine();
        return string.Equals(answer?.Trim(), "ДА", StringComparison.OrdinalIgnoreCase)
            || string.Equals(answer?.Trim(), "YES", StringComparison.OrdinalIgnoreCase);
    }

    public string VerdictText(Verdict verdict)
    {
        string word = Format.VerdictWord(verdict);
        return _unicode ? Format.VerdictSymbol(verdict) + " " + word : Format.VerdictAscii(verdict) + " " + word;
    }

    private ConsoleColor ColorFor(Verdict verdict) => verdict switch
    {
        Verdict.Ok => ConsoleColor.Green,
        Verdict.Suspicious => ConsoleColor.Yellow,
        Verdict.Fake => ConsoleColor.Red,
        _ => ConsoleColor.Gray,
    };

    private void WriteLine(string text = "")
    {
        if (_quiet && text.Length > 0 && text.Trim().Length == 0)
        {
            return;
        }

        Console.WriteLine(text);
    }

    private void WriteColored(string text, ConsoleColor color)
    {
        if (_color)
        {
            Console.ForegroundColor = color;
            Console.WriteLine(text);
            Console.ResetColor();
            return;
        }

        Console.WriteLine(text);
    }

    public static void WriteHelp()
    {
        Console.WriteLine("SysInfoDeep — честный паспорт железа ноутбука.");
        Console.WriteLine();
        Console.WriteLine("Запуск без параметров: быстрая проверка (около минуты), отчёт .md и .txt рядом с программой.");
        Console.WriteLine();
        Console.WriteLine("Использование: SysInfoDeep.exe [параметры]");
        Console.WriteLine();
        Console.WriteLine("Проверка:");
        Console.WriteLine("  --quick                 быстрая проверка без записи на диск (по умолчанию)");
        Console.WriteLine("  --list                  показать диски и выйти (номер нужен для --probe)");
        Console.WriteLine("  --probe <номер>         проверить реальный объём диска (СТИРАЕТ ВСЁ на диске)");
        Console.WriteLine($"  {Storage.SystemDiskGuard.ConsentFlag}  обязательное подтверждение для --probe");
        Console.WriteLine("  --probe-timeout <сек>   предел времени проверки диска (по умолчанию 300)");
        Console.WriteLine();
        Console.WriteLine("Куда сохранять:");
        Console.WriteLine("  --out <папка>           сохранить отчёты в папку");
        Console.WriteLine("  --report <файл>         своё имя отчёта (расширение можно не указывать)");
        Console.WriteLine("  --batch-dir <папка>     режим партии: отчёт на каждую машину с её идентификатором");
        Console.WriteLine("  --json                  дополнительно сохранить .json");
        Console.WriteLine();
        Console.WriteLine("Прочее:");
        Console.WriteLine("  --no-color              без цветов");
        Console.WriteLine("  --no-pause              не ждать нажатия клавиши в конце");
        Console.WriteLine("  --quiet                 только итоги");
        Console.WriteLine("  --licenses              лицензии встроенных компонентов");
        Console.WriteLine("  --version               версия программы");
        Console.WriteLine("  --help                  эта справка");
        Console.WriteLine();
        Console.WriteLine("Безопасность: системный диск никогда не записывается. Проверка объёма --probe");
        Console.WriteLine("перезаписывает выбранный диск и разрешена только для несистемных дисков.");
        Console.WriteLine("Программа работает без сети и ничего не устанавливает.");
        Console.WriteLine();
        Console.WriteLine("Коды возврата: 0 — всё в порядке, 1 — подозрительно, 2 — подделка, 3 — ошибка, 64 — неверные параметры.");
    }

    public static void WriteVersion(string version) => Console.WriteLine("SysInfoDeep " + version);

    public static void WriteUsageError(string message)
    {
        Console.Error.WriteLine("Ошибка в параметрах: " + message);
        Console.Error.WriteLine();
        Console.Error.WriteLine("Краткая справка: SysInfoDeep.exe --help");
    }

    public static void WriteLicenses()
    {
        Console.WriteLine("SysInfoDeep — MIT License.");
        Console.WriteLine("Встроенный движок проверки диска: FlashTester v0.4.1, MIT License (c) FlashTester contributors.");
        Console.WriteLine();
        Console.WriteLine("Текст лицензии FlashTester:");
        Console.WriteLine();
        Console.WriteLine(Storage.FlashTesterLocator.GetLicenseText());
        Console.WriteLine();
        Console.WriteLine("Опрос железа: собственная реализация (CPUID, IOCTL, DXGI).");
        Console.WriteLine("В будущих версиях планируется LibreHardwareMonitorLib (MPL-2.0) для SMART и датчиков —");
        Console.WriteLine("по требованию владельца он подключается только по явному согласию и с драйвером (M3).");
    }
}
