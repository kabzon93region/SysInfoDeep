using System.Diagnostics;
using System.Globalization;
using SysInfoDeep.Core.Analysis;
using SysInfoDeep.Core.Models;
using SysInfoDeep.Core.Probes;
using SysInfoDeep.Core.Report;
using SysInfoDeep.Core.Sku;
using SysInfoDeep.Core.Storage;
using SysInfoDeep.Storage;

namespace SysInfoDeep.Cli;

/// <summary>
/// Runs the check stages, builds the passport and writes the reports. Every stage is isolated:
/// a failing probe becomes an "unknown" finding instead of losing the whole run (FR-017).
/// </summary>
internal sealed class CheckRunner
{
    private const int TotalStages = 6;

    private readonly CliOptions _options;
    private readonly ConsoleUi _ui;
    private MachineInfo _machine = null!;
    private int _stage;

    public CheckRunner(CliOptions options, ConsoleUi ui)
    {
        _options = options;
        _ui = ui;
    }

    public async Task<int> RunAsync(CancellationToken cancellationToken)
    {
        var started = DateTimeOffset.Now;
        var notes = new List<string>();
        var findings = new List<ComponentFinding>();
        var total = Stopwatch.StartNew();

        var stageWatch = Stopwatch.StartNew();
        _machine = SystemProbe.Read(Program.Version);
        _ui.Banner(Program.Version, _machine);
        _ui.Stage(++_stage, TotalStages, "Система", "готова", stageWatch.Elapsed);

        if (!_machine.IsElevated)
        {
            notes.Add("Проверка без прав администратора: паспорт диска, SMART и SMBIOS могут быть недоступны (EC-003).");
        }

        if (_options.ListDisks)
        {
            await ListDisksAsync(cancellationToken).ConfigureAwait(false);
            return 0;
        }

        findings.Add(SafeFinding("Процессор", ComponentId.Cpu, () =>
        {
            var identity = CpuidReader.Read();
            var names = CpuNameSources.Collect(identity);
            return CpuAnalyzer.Analyze(identity, names, SkuDatabase.Default);
        }));

        findings.Add(SafeFinding("Оперативная память", ComponentId.Ram, () => RamAnalyzer.Analyze(RamProbe.Read())));

        var (diskFinding, diskNotes) = await RunStorageAsync(cancellationToken).ConfigureAwait(false);
        findings.Add(diskFinding);
        notes.AddRange(diskNotes);

        findings.Add(SafeFinding("Видеокарта", ComponentId.Gpu, () => GpuAnalyzer.Analyze(GpuProbe.Read(), SkuDatabase.Default)));

        var passport = new Passport
        {
            Machine = _machine,
            StartedAt = started,
            FinishedAt = DateTimeOffset.Now,
            Findings = findings,
            Notes = notes.Distinct(StringComparer.Ordinal).ToList(),
        };

        _ui.Summary(passport);

        var reportWatch = Stopwatch.StartNew();
        ReportTarget target;
        try
        {
            target = ReportPaths.Resolve(
                _options.OutDirectory ?? _options.BatchDirectory,
                _options.ReportFile,
                BuildBaseName(),
                _options.AlsoJson);
        }
        catch (IOException ex)
        {
            _ui.Error(ex.Message);
            return 3;
        }

        ReportFiles files;
        try
        {
            files = ReportWriter.Write(passport, target);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _ui.Error("Отчёт не сохранён: " + ex.Message);
            return 3;
        }

        _ui.Stage(++_stage, TotalStages, "Отчёт", "сохранён", reportWatch.Elapsed);
        _ui.ReportSaved(files, target);

        if (_options.IsBatch)
        {
            try
            {
                BatchIndex.Append(_options.BatchDirectory!, passport, files);
                _ui.Note("Строка добавлена в index.csv рядом с отчётами.");
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                _ui.Warning("index.csv не обновлён: " + ex.Message);
            }
        }

        total.Stop();
        if (total.Elapsed > TimeSpan.FromSeconds(90))
        {
            _ui.Warning($"Проверка заняла {Format.Duration(total.Elapsed)} — больше целевых 90 секунд (SC-003).");
        }

        return passport.Overall switch
        {
            Verdict.Fake => 2,
            Verdict.Suspicious => 1,
            _ => 0,
        };
    }

    private ComponentFinding SafeFinding(string title, ComponentId component, Func<ComponentFinding> action)
    {
        var watch = Stopwatch.StartNew();
        try
        {
            var finding = action();
            watch.Stop();
            _ui.Stage(++_stage, TotalStages, title, _ui.VerdictText(finding.Verdict), watch.Elapsed);
            return finding;
        }
        catch (Exception ex)
        {
            watch.Stop();
            _ui.Stage(++_stage, TotalStages, title, "ошибка", watch.Elapsed);
            return new ComponentFinding
            {
                Component = component,
                Title = title,
                Verdict = Verdict.Unknown,
                Claimed = "не удалось прочитать",
                Actual = "не удалось прочитать",
                Summary = "Проверка не удалась: " + ex.Message,
                Limited = true,
                Limitations = new[] { "Компонент пропущен из-за ошибки: " + ex.Message },
            };
        }
    }

    private async Task<(ComponentFinding Finding, List<string> Notes)> RunStorageAsync(CancellationToken cancellationToken)
    {
        var watch = Stopwatch.StartNew();
        var notes = new List<string>();
        var findings = new List<string>();
        IReadOnlyList<DiskInfo> disks = Array.Empty<DiskInfo>();

        try
        {
            var binary = FlashTesterLocator.Locate(out string locateNote);
            if (!string.IsNullOrWhiteSpace(locateNote))
            {
                notes.Add("FlashTester: " + locateNote);
            }

            FlashTesterClient? client = null;
            if (binary is not null)
            {
                client = new FlashTesterClient(binary);
                notes.Add($"Движок проверки диска: FlashTester {binary.Version} ({binary.Source}).");
            }

            var inspector = new WindowsDiskInspector(_machine.IsElevated);
            var scan = await StorageInventory.ReadAsync(client, inspector, cancellationToken).ConfigureAwait(false);
            disks = scan.Disks;
            if (!string.IsNullOrWhiteSpace(scan.Error))
            {
                notes.Add("Список дисков: " + scan.Error);
            }

            if (_options.ProbeDisk is int number)
            {
                disks = await ProbeDiskAsync(number, disks, client, notes, cancellationToken).ConfigureAwait(false);
            }
        }
        catch (Exception ex)
        {
            watch.Stop();
            _ui.Stage(++_stage, TotalStages, "Накопитель", "ошибка", watch.Elapsed);
            return (new ComponentFinding
            {
                Component = ComponentId.Storage,
                Title = "Накопитель",
                Verdict = Verdict.Unknown,
                Claimed = "не удалось прочитать",
                Actual = "не удалось прочитать",
                Summary = "Проверка накопителя не удалась: " + ex.Message,
                Limited = true,
                Limitations = new[] { "Накопитель пропущен из-за ошибки: " + ex.Message },
            }, notes);
        }

        var finding = DiskAnalyzer.Analyze(disks);
        watch.Stop();
        _ui.Stage(++_stage, TotalStages, "Накопитель", _ui.VerdictText(finding.Verdict), watch.Elapsed);

        foreach (var disk in disks)
        {
            findings.Add(disk.Probe is null
                ? $"  диск {disk.Number}: {disk.Model}, {Format.Bytes(disk.SizeBytes)}, {DiskAnalyzer.BusName(disk.Bus)}"
                : $"  диск {disk.Number}: {disk.Model}, реально {Format.Bytes(disk.Probe.UsableBytes)} из {Format.Bytes(disk.Probe.ClaimedBytes)}");
        }

        foreach (var line in findings)
        {
            _ui.Note(line.Trim());
        }

        return (finding, notes);
    }

    private async Task<IReadOnlyList<DiskInfo>> ProbeDiskAsync(
        int number,
        IReadOnlyList<DiskInfo> disks,
        FlashTesterClient? client,
        List<string> notes,
        CancellationToken cancellationToken)
    {
        var disk = disks.FirstOrDefault(d => d.Number == number);
        if (disk is null)
        {
            _ui.Warning($"Диск {number} не найден; проверка объёма пропущена.");
            notes.Add($"Проверка объёма: диск {number} не найден.");
            return disks;
        }

        var decision = SystemDiskGuard.Check(disk, _options.ConsentGiven);
        if (!decision.Allowed)
        {
            _ui.Warning(decision.Reason);
            notes.Add("Проверка объёма запрещена: " + decision.Reason);
            return disks;
        }

        if (!_machine.IsElevated)
        {
            _ui.Warning("Для записи на диск нужны права администратора: запустите программу от имени администратора.");
            notes.Add("Проверка объёма пропущена: нужны права администратора.");
            return disks;
        }

        if (client is null)
        {
            _ui.Warning("FlashTester недоступен, проверка объёма невозможна.");
            notes.Add("Проверка объёма пропущена: FlashTester недоступен.");
            return disks;
        }

        if (!_ui.Confirm($"Диск {number} ({disk.Model}, {Format.Bytes(disk.SizeBytes)}) будет полностью перезаписан. Введите ДА для продолжения: "))
        {
            _ui.Warning("Проверка отменена.");
            notes.Add("Проверка объёма отменена пользователем.");
            return disks;
        }

        _ui.Info($"  Проверяю реальный объём диска {number}; предел времени — {_options.ProbeTimeout.TotalMinutes:0} мин.");
        var runner = new CapacityProbeRunner(client);
        var probe = await runner.ProbeAsync(disk, _options.ProbeTimeout, cancellationToken).ConfigureAwait(false);

        notes.Add($"Проверка объёма диска {number}: {probe.Status} — {probe.Headline}");
        if (probe.UsableBytes > 0)
        {
            notes.Add($"Реальный объём диска {number}: {Format.Bytes(probe.UsableBytes)}; заявлено {Format.Bytes(probe.ClaimedBytes)}.");
        }

        return disks.Select(d => d.Number == number ? d with { Probe = probe } : d).ToList();
    }

    private async Task ListDisksAsync(CancellationToken cancellationToken)
    {
        var binary = FlashTesterLocator.Locate(out string locateNote);
        FlashTesterClient? client = binary is null ? null : new FlashTesterClient(binary);
        var inspector = new WindowsDiskInspector(_machine.IsElevated);
        var scan = await StorageInventory.ReadAsync(client, inspector, cancellationToken).ConfigureAwait(false);

        _ui.Info("Диски на этой машине:");
        foreach (var disk in scan.Disks)
        {
            string protection = string.IsNullOrWhiteSpace(disk.Protection) ? string.Empty : "  [защищён: " + disk.Protection + "]";
            string volumes = disk.Volumes.Count > 0 ? "  тома: " + string.Join(" ", disk.Volumes) : string.Empty;
            _ui.Info($"  {disk.Number}: {disk.Model} — {Format.Bytes(disk.SizeBytes)}, {DiskAnalyzer.BusName(disk.Bus)}{volumes}{protection}");
        }

        _ui.Info(string.Empty);
        _ui.Info("Проверить реальный объём (стирает диск!): SysInfoDeep.exe --probe <номер> --i-understand-data-loss");
        if (!string.IsNullOrWhiteSpace(locateNote))
        {
            _ui.Note(locateNote);
        }

        if (!_machine.IsElevated)
        {
            _ui.Warning("Список может быть неполным: без прав администратора виден не весь паспорт дисков.");
        }
    }

    private string BuildBaseName()
    {
        if (_options.IsBatch)
        {
            return "SysInfoDeep-" + SanitizeFile(_machine.ShortId);
        }

        return $"SysInfoDeep-{SanitizeFile(_machine.HostName)}-{DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture)}";
    }

    private static string SanitizeFile(string value)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var cleaned = new string(value.Select(c => invalid.Contains(c) ? '-' : c).ToArray());
        return cleaned.Trim().Trim('.');
    }
}
