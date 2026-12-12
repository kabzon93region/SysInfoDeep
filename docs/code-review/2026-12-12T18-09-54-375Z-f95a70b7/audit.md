# CODE-AUDIT/1

## Основание

Проект: SysInfoDeep — офлайновый «паспорт железа» ноутбука на C#/.NET 8 (MVP — CLI). Три сборки: `SysInfoDeep.Core` (опрос CPUID/SMBIOS/WMI/реестра, движок вердиктов, запись отчётов .md/.txt/+json и хеш SHA-256), `SysInfoDeep.Storage` (паспорт диска через IOCTL/Identify/SMART и встроенный FlashTester v0.4.1), `SysInfoDeep.Cli` (разбор параметров, этапы проверки, консольный вывод). Тесты — xUnit. Правила проекта — `AGENTS.md`, назначение по слоям и требования FR/SC упомянуты в комментариях к исходникам.

Цель этого прогона: проверка качества исходников (читаемость, структура, переиспользование, связи и типы) и подготовка плана исправлений. Поведение продукта не меняется; правки не вносились, проект не запускался.

Источник правил — справочник чистого кода навыка проверки (`FMT`, `TXT`, `FLOW`, `ARCH`, `LINK`, `API`, `TYPE`, `BUG`, `TST`, `FIX`) и правило сохранения поведения (`refactor-evidence.md`).

## Охват

Прочитано полностью (этот прогон):
- `src/SysInfoDeep.Core` — 28 файлов: Models (Verdict, ComponentFinding, Passport, MachineInfo), Native (Smbios, Elevation, Win32Native), Probes (Cpuid, CpuIdentity, CpuBrandText, CpuNameSources, NameComparison, GpuProbe, RamProbe, RegistryProbe, SystemProbe, Wmi), Analysis (Format, CpuAnalyzer, RamAnalyzer, DiskAnalyzer, GpuAnalyzer), Report (PassportSnapshot, ReportPaths, ReportWriter), Sku (SkuDatabase, CpuSkuResolver), Storage/DiskContracts.
- `src/SysInfoDeep.Storage` — 8 файлов: FlashTesterLocator, FlashTesterJson, FlashTesterClient, CapacityProbeRunner, SystemDiskGuard, WindowsDiskInspector, StorageInventory, Native/DiskNative.
- `src/SysInfoDeep.Cli` — 5 файлов: Program, CliOptions, CheckRunner, BatchIndex, ConsoleUi.
- `tests/SysInfoDeep.Tests` — 13 файлов: CliOptionsTests, DiskAnalyzerTests, RamAnalyzerTests, GpuAnalyzerTests (вместе с NameComparisonTests), ReportWriterTests (вместе с ReportPathsTests), CpuAnalyzerTests, CpuModelNamingTests, SkuDatabaseTests, FlashTesterJsonTests (вместе со StorageInventoryMappingTests), MachineInfoTests, FakeLaptopReportTests, TestData, TestPaths.
- Манифесты: `Directory.Build.props`, три `.csproj`, `AGENTS.md`.

Исключено с причинами: `bin/`, `obj/` (сборочный вывод), `artifacts/`, `reports/`, `SysInfoDeep-reports/` (сгенерированные отчёты), `third_party/FlashTester` (вендорный exe, лицензия, README), `tools/` (python/ps1-утилиты), `data/sku/sku.json` (данные, не код), `docs/*.md` и `tasks/*.md` (документация и планы, не подтверждают текущее поведение), `.dsh/code-map` (карта, а не исходники).

Проверенные группы правил: FMT-01…06, TXT-01…08, FLOW-01…07, ARCH-01…10, LINK-01…06, API-01…05, TYPE-01…08, BUG-01…07, TST-01…06, FIX-01…05.

Не проверялось: внешние потребители публичных типов Core/Storage (WPF-клиент M3 и любые сборки вне репозитория); поиск по проекту без совпадений этого не доказывает. Ни сборка, ни тесты, ни exe не запускались — все выводы получены чтением исходников и тестов (чтение теста не равно запуску).

## Качество кода
Читаемость: нарушений правил читаемости не подтверждено.
Структура: слои разделены, повтор владения правилом в семи местах.
Переиспользование: у ключевых правил один владелец, дубли остались в мелких правилах.

### AUD-001 — Исправить — ARCH-02
Место: `src/SysInfoDeep.Cli/CheckRunner.cs:322-337` (BuildBaseName + SanitizeFile) и `src/SysInfoDeep.Core/Report/ReportPaths.cs:40`, `:183-188` (Sanitize).
Факт: правило «имя файла без запрещённых символов» записано дважды дословно — замена каждого символа из `Path.GetInvalidFileNameChars()` на `-`, затем `Trim()` и `Trim('.')`. Копия в CLI применяется к host name/short id, а `ReportPaths.Resolve` тем же методом санирует уже готовое base name, то есть второе место — повтор существующего правила.
Последствие: при изменении правила (ограничение длины, запрет пробелов, другой символ замены) правку нужно помнить в двух сборках; копия в CLI скрывает, что владелец уже есть, и правка только в Core оставит расхождение в имени партийного отчёта.
Допуск: готово
Риск: подстановка
Договор: сохранён — общий метод выполняет те же операции в том же порядке над теми же символами, поэтому имя отчёта совпадает для любого host name и short id, включая повторную санацию внутри Resolve.
Исправление и проверка: открыть существующий `ReportPaths.Sanitize` для вызова из CLI и вызвать его вместо `SanitizeFile`; приватную копию удалить, а не переписывать. Проверка — сценарии SC-001-01/02 и существующие тесты ReportPathsTests.

#### EV-001-01
Источник: `../../../src/SysInfoDeep.Cli/CheckRunner.cs:332-337`
Подтверждает: копия правила в CLI — те же недопустимые символы, та же замена и те же два Trim.

        private static string SanitizeFile(string value)
        {
            var invalid = Path.GetInvalidFileNameChars();
            var cleaned = new string(value.Select(c => invalid.Contains(c) ? '-' : c).ToArray());
            return cleaned.Trim().Trim('.');
        }

#### EV-001-02
Источник: `../../../src/SysInfoDeep.Core/Report/ReportPaths.cs:183-188`
Подтверждает: второй экземпляр того же правила, уже у владельца имени отчёта.

        private static string Sanitize(string name)
        {
            var invalid = Path.GetInvalidFileNameChars();
            var cleaned = new string(name.Select(c => invalid.Contains(c) ? '-' : c).ToArray());
            return cleaned.Trim().Trim('.');
        }

#### EV-001-03
Источник: `../../../src/SysInfoDeep.Core/Report/ReportPaths.cs:39-40`
Подтверждает: Resolve сам санирует base name, поэтому у правила уже есть владелец.

            string directory;
            string baseName = Sanitize(defaultBaseName);

#### EV-001-04
Источник: `../../../src/SysInfoDeep.Cli/CheckRunner.cs:322-330`
Подтверждает: CLI подставляет санированные short id/host name в base name.

        private string BuildBaseName()
        {
            if (_options.IsBatch)
            {
                return "SysInfoDeep-" + SanitizeFile(_machine.ShortId);
            }

            return $"SysInfoDeep-{SanitizeFile(_machine.HostName)}-{DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture)}";
        }

#### SC-001-01
Сценарий: обычный
Вход: HostName «TEST-LAPTOP», режим не партийный, время 2026-12-12 20:51:31.
Получатель: base name отчёта (`ReportTarget.BaseName`).
Способ: разбор
- EV-001-04: имя собирается как «SysInfoDeep-» + SanitizeFile(HostName) + «-20261212-205131».
- EV-001-01: в «TEST-LAPTOP» нет недопустимых символов, оба Trim ничего не меняют.
- EV-001-03: имя повторно проходит Sanitize внутри Resolve и не меняется.
Результат: «SysInfoDeep-TEST-LAPTOP-20261212-205131»
Сохранение: общий ReportPaths.Sanitize содержит ровно те же операции, поэтому оба вызова дают ту же строку, что раньше.

#### SC-001-02
Сценарий: граница
Вход: HostName « ПК:01. » (ведущий пробел, «:», завершающая точка).
Получатель: base name отчёта.
Способ: разбор
- EV-001-01: «:» заменяется на «-», Trim убирает пробелы по краям, Trim('.') — точку; получается «ПК-01».
- EV-001-04: имя «SysInfoDeep-ПК-01-20261212-205131».
- EV-001-03: повторная санация внутри Resolve строку не меняет.
Результат: «SysInfoDeep-ПК-01-20261212-205131»
Сохранение: правка подставляет существующий метод вместо копии, поэтому санация остаётся двухступенчатой; наивный вариант «просто убрать вызов в CLI» дал бы здесь «SysInfoDeep- ПК:01. -20261212-205131» и был бы пойман этим сценарием.

### AUD-002 — Исправить — ARCH-02
Место: `src/SysInfoDeep.Core/Report/ReportPaths.cs:119-147` (DescribeWriteProblem) и `:149-181` (IsWritable).
Факт: обе функции выполняют одну и ту же пробу записи: путь `.sysinfodeep-write-probe-<guid>`, Directory.CreateDirectory, FileStream в режиме CreateNew, один байт, удаление файла в finally. Различается только результат — bool против текста причины.
Последствие: правило «как проверить папку на запись» и имя файла-пробы дублируются; изменение (другой префикс файла, дополнительные права, другая очистка) вносят дважды, а режимы успеха и сообщения о сбое могут разойтись.
Допуск: готово
Риск: подстановка
Договор: сохранён — IsWritable по-прежнему возвращает true/false; DescribeWriteProblem по-прежнему отдаёт «запись прошла» при успехе и «<Тип исключения>: <сообщение>» при сбое; порядок операций, записываемый байт и имя файла-пробы те же.
Исправление и проверка: один приватный метод TryProbe(string directory, out string problem); IsWritable возвращает признак успеха, DescribeWriteProblem — «запись прошла» либо problem. Проверка — SC-002-01…03 и существующие тесты IsWritable_*.

#### EV-002-01
Источник: `../../../src/SysInfoDeep.Core/Report/ReportPaths.cs:122-131`
Подтверждает: создание папки и файла-пробы, один байт, успех и текст причины из исключения.

            try
            {
                System.IO.Directory.CreateDirectory(directory);
                using var stream = new FileStream(probe, FileMode.CreateNew, FileAccess.Write, FileShare.None);
                stream.WriteByte(0x20);
                return "запись прошла";
            }
            catch (Exception ex)
            {
                return ex.GetType().Name + ": " + ex.Message;

#### EV-002-02
Источник: `../../../src/SysInfoDeep.Core/Report/ReportPaths.cs:152-161`
Подтверждает: те же шаги второй раз, но с возвратом признака успеха.

            string probe = Path.Combine(directory, ".sysinfodeep-write-probe-" + Guid.NewGuid().ToString("N"));
            try
            {
                System.IO.Directory.CreateDirectory(directory);
                using (var stream = new FileStream(probe, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    stream.WriteByte(0x20);
                }

                return true;

#### EV-002-03
Источник: `../../../src/SysInfoDeep.Core/Report/ReportPaths.cs:163-166`
Подтверждает: любое исключение пробы превращается в false.

            catch (Exception)
            {
                return false;
            }

#### EV-002-04
Источник: `../../../tests/SysInfoDeep.Tests/ReportWriterTests.cs:161-166`
Подтверждает: тест фиксирует true для свежей папки.

        public void IsWritable_ReturnsTrueForFreshFolder()
        {
            string directory = TestPaths.CreateTempDirectory();
            try
            {
                Assert.True(ReportPaths.IsWritable(directory));

#### EV-002-05
Источник: `../../../tests/SysInfoDeep.Tests/ReportWriterTests.cs:175-182`
Подтверждает: тест фиксирует false, когда по пути лежит файл.

        public void IsWritable_ReturnsFalseWhenPathIsAFile()
        {
            string directory = TestPaths.CreateTempDirectory();
            string file = Path.Combine(directory, "not-a-folder");
            File.WriteAllText(file, "x");
            try
            {
                Assert.False(ReportPaths.IsWritable(file));

#### SC-002-01
Сценарий: обычный
Вход: только что созданная пустая папка.
Получатель: ReportPaths.IsWritable.
Способ: точное выражение EV-002-04
- EV-002-02: проба создаёт папку и файл-пробу, пишет один байт и возвращает признак успеха.
- EV-002-04: тест утверждает результат для этого входа.
Результат: Assert.True(ReportPaths.IsWritable(directory));
Сохранение: общий метод делает те же шаги и возвращает тот же признак; IsWritable отдаёт его без преобразований.

#### SC-002-02
Сценарий: граница
Вход: путь «<temp>/not-a-folder», по которому уже лежит файл.
Получатель: ReportPaths.IsWritable.
Способ: точное выражение EV-002-05
- EV-002-03: сбой пробы даёт false.
- EV-002-05: тест утверждает результат для этого входа.
Результат: Assert.False(ReportPaths.IsWritable(file));
Сохранение: общий метод ловит то же исключение на том же шаге и возвращает признак неуспеха.

#### SC-002-03
Сценарий: граница
Вход: тот же путь-файл.
Получатель: ReportPaths.DescribeWriteProblem, текст FallbackReason.
Способ: разбор
- EV-002-01: CreateDirectory по пути-файлу бросает исключение, catch возвращает «<Тип исключения>: <сообщение>».
Результат: непустая строка вида «IOException: <системный текст>».
Сохранение: общий метод сообщает ту же пару тип/сообщение, а DescribeWriteProblem подставляет её в прежний шаблон; строка «запись прошла» остаётся для успешной пробы.

### AUD-003 — Исправить — ARCH-02
Место: `src/SysInfoDeep.Core/Report/ReportWriter.cs:264-275` (FileHash) и `src/SysInfoDeep.Storage/FlashTesterLocator.cs:123-136` (Hash/HashFile).
Факт: правило «SHA-256 файла = 64 hex-символа в нижнем регистре, при сбое — пустая строка» записано дважды дословно в двух сборках: File.OpenRead + SHA256.HashData(stream) + Convert.ToHexString(...).ToLowerInvariant() + catch в string.Empty.
Последствие: два владельца одного представления хеша; смена представления (регистр, префикс, другой алгоритм) должна пройти по обеим сборкам, иначе отчёт и проверка встроенного бинарника начнут говорить на разных языках.
Допуск: готово
Риск: подстановка
Договор: сохранён — байты файла, алгоритм, регистр и обработка ошибки те же; потребители (MarkdownHash/TextHash и сравнение с ExpectedSha256) получают те же строки.
Исправление и проверка: один помощник в Core (рядом с PassportSnapshot.ComputeHash), Storage вызывает его; локальные копии удалить. Проверка — SC-003-01/02.

#### EV-003-01
Источник: `../../../src/SysInfoDeep.Core/Report/ReportWriter.cs:264-275`
Подтверждает: хеш файла считается по потоку и приводится к нижнему регистру, при сбое — пустая строка.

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

#### EV-003-02
Источник: `../../../src/SysInfoDeep.Storage/FlashTesterLocator.cs:125-136`
Подтверждает: второй экземпляр того же правила в другой сборке.

        private static string HashFile(string path)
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

#### EV-003-03
Источник: `../../../tests/SysInfoDeep.Tests/ReportWriterTests.cs:45-47`
Подтверждает: тест фиксирует непустой MarkdownHash, отличный от хеша данных.

                Assert.Equal(64, files.DataHash.Length);
                Assert.False(string.IsNullOrWhiteSpace(files.MarkdownHash));
                Assert.NotEqual(files.DataHash, files.MarkdownHash);

#### EV-003-04
Источник: `../../../src/SysInfoDeep.Storage/FlashTesterLocator.cs:44-51`
Подтверждает: результат хеша сравнивается с закреплённым SHA-256, иначе берётся встроенная копия.

                string siblingHash = HashFile(sibling);
                if (siblingHash == ExpectedSha256)
                {
                    return new FlashTesterBinary(sibling, "портативная папка", siblingHash, ExpectedVersion);
                }

                note = "Рядом с exe лежит flashtester.exe с другим SHA-256; используется встроенная копия.";
            }

#### SC-003-01
Сценарий: обычный
Вход: отчёт записан в свежую папку, файл .md существует и читается.
Получатель: ReportFiles.MarkdownHash.
Способ: точное выражение EV-003-03
- EV-003-01: хеш считается по потоку файла и переводится в нижний регистр.
- EV-003-03: тест утверждает непустой MarkdownHash, отличный от DataHash.
Результат: Assert.False(string.IsNullOrWhiteSpace(files.MarkdownHash));
Сохранение: перенесённый помощник вычисляет SHA-256 тех же байтов файла и возвращает то же представление.

#### SC-003-02
Сценарий: граница
Вход: рядом с exe лежит flashtester.exe, который не открывается на чтение.
Получатель: FlashTesterLocator.Locate (выбор FlashTesterBinary).
Способ: разбор
- EV-003-02: при исключении возвращается пустая строка.
- EV-003-04: пустая строка не равна ExpectedSha256, поэтому включается ветка «другой SHA-256» и работа продолжается с встроенной копией.
Результат: используется встроенная копия, в note добавляется «Рядом с exe лежит flashtester.exe с другим SHA-256; используется встроенная копия.»
Сохранение: помощник при том же сбое возвращает ту же пустую строку, поэтому сравнение и ветка остаются прежними.

### AUD-004 — Исправить — ARCH-02
Место: `src/SysInfoDeep.Core/Probes/NameComparison.cs:25-31` (Normalize) и `:42-46` (ForDisplay).
Факт: обе функции выполняют одну и ту же нормализацию строки CPU: в обеих записана цепочка замен «(R)», «(TM)», «(C)» (строки 26-29 и 42-44), и в обеих одинаково схлопываются пробелы (строки 30 и 45); различие — только шаг приведения регистра в Normalize и удаление слова «CPU».
Последствие: операция «убрать метки производителя» живёт в двух местах; новая метка (например «®» или «(TM2)») требует двух правок, и легко получить имя, где метки убраны только в сравнении, но не в показе.
Допуск: готово
Риск: подстановка
Договор: сохранён — Normalize по-прежнему приводит к верхнему регистру, убирает три метки и слово «CPU», затем схлопывает пробелы; ForDisplay по-прежнему не меняет регистр и убирает только три метки.
Исправление и проверка: приватный StripVendorMarks(string) с тремя case-чувствительными заменами, вызываемый в обоих методах; шаг ToUpperInvariant и удаление «CPU» остаются в Normalize. Проверка — SC-004-01…03.

#### EV-004-01
Источник: `../../../src/SysInfoDeep.Core/Probes/NameComparison.cs:26`
Подтверждает: Normalize удаляет метку «(R)».

            value = value.Replace("(R)", string.Empty, StringComparison.Ordinal)

#### EV-004-02
Источник: `../../../src/SysInfoDeep.Core/Probes/NameComparison.cs:42`
Подтверждает: ForDisplay делает ту же замену «(R)», но без приведения регистра.

            string value = name.Replace("(R)", string.Empty, StringComparison.Ordinal)

#### EV-004-03
Источник: `../../../src/SysInfoDeep.Core/Probes/NameComparison.cs:30-31`
Подтверждает: завершение Normalize — то же схлопывание пробелов и возврат.

            value = WhitespaceRegex().Replace(value, " ").Trim();
            return value;

#### EV-004-04
Источник: `../../../src/SysInfoDeep.Core/Probes/NameComparison.cs:45-46`
Подтверждает: ForDisplay заканчивается тем же самым схлопыванием пробелов.

            return WhitespaceRegex().Replace(value, " ").Trim();
        }

#### EV-004-05
Источник: `../../../tests/SysInfoDeep.Tests/GpuAnalyzerTests.cs:133-136`
Подтверждает: тест фиксирует сравнение имени с метками и без них.

        {
            Assert.True(NameComparison.SharesModelToken(
                "Intel(R) Core(TM) i9-13900H CPU @ 2.60GHz",
                "Intel Core i9-13900H"));

#### SC-004-01
Сценарий: обычный
Вход: «Intel(R) Core(TM) i9-13900H CPU @ 2.60GHz» и «Intel Core i9-13900H».
Получатель: NameComparison.SharesModelToken через ModelTokens и Normalize.
Способ: точное выражение EV-004-05
- EV-004-01: имя приводится к верхнему регистру, метка «(R)» и следом «(TM)», «(C)», «CPU» удаляются.
- EV-004-05: тест утверждает результат сравнения этой пары.
Результат: Assert.True(NameComparison.SharesModelToken(
Сохранение: общий помощник несёт ровно те три замены; приведение регистра и удаление «CPU» остаются в Normalize.

#### SC-004-02
Сценарий: граница
Вход: «amd ryzen (r) 5700x» (метки в нижнем регистре).
Получатель: NameComparison.Normalize и ModelTokens.
Способ: разбор
- EV-004-01: ToUpperInvariant даёт «AMD RYZEN (R) 5700X», затем замена «(R)» — «AMD RYZEN 5700X».
Результат: «AMD RYZEN 5700X», модель-токен «5700X»
Сохранение: помощник вызывается после приведения регистра, как и раньше, поэтому нижний регистр метки по-прежнему не мешает.

#### SC-004-03
Сценарий: граница
Вход: «amd ryzen (r) 5700x».
Получатель: NameComparison.ForDisplay.
Способ: разбор
- EV-004-02: регистр не меняется, поэтому замена «(R)» не срабатывает и строка остаётся как есть.
Результат: «amd ryzen (r) 5700x»
Сохранение: помощник применяется к исходному регистру; если бы он включал приведение регистра, получатель показа получил бы другой текст — сценарий это ловит.

### AUD-005 — Исправить — ARCH-02
Место: `src/SysInfoDeep.Core/Analysis/Format.cs:69-73` и `:111-115`.
Факт: одинаковый блок выбора точности числа (>=100 даёт «0», >=10 даёт «0.#», иначе «0.##») и замена десятичной точки на запятую записаны дважды — в Bytes (1000-based) и BytesBinary (1024-based).
Последствие: правило отображения дробной части в двух местах: изменение точности, разделителя или округления нужно повторять, и объёмы дисков и объёмы памяти разойдутся по формату.
Допуск: готово
Риск: подстановка
Договор: сохранён — выбор единицы и деление остаются в каждой функции; общий помощник отвечает только за число и запятую, поэтому строки для тех же значений совпадают.
Исправление и проверка: приватный FormatNumber(double value) с тем же тернарным выбором формата и Replace('.', ','), вызываемый из обеих функций. Проверка — SC-005-01…03.

#### EV-005-01
Источник: `../../../src/SysInfoDeep.Core/Analysis/Format.cs:69-73`
Подтверждает: первый экземпляр правила форматирования числа.

            string number = value >= 100 ? value.ToString("0", CultureInfo.InvariantCulture)
                : value >= 10 ? value.ToString("0.#", CultureInfo.InvariantCulture)
                : value.ToString("0.##", CultureInfo.InvariantCulture);

            return number.Replace('.', ',') + " " + unit;

#### EV-005-02
Источник: `../../../src/SysInfoDeep.Core/Analysis/Format.cs:111-115`
Подтверждает: второй экземпляр того же правила в соседней функции.

            string number = value >= 100 ? value.ToString("0", CultureInfo.InvariantCulture)
                : value >= 10 ? value.ToString("0.#", CultureInfo.InvariantCulture)
                : value.ToString("0.##", CultureInfo.InvariantCulture);

            return number.Replace('.', ',') + " " + unit;

#### SC-005-01
Сценарий: обычный
Вход: 500_107_862_016 байт.
Получатель: Format.Bytes.
Способ: разбор
- EV-005-01: value = 500,107862016, срабатывает ветка большого числа, формат «0» даёт «500», запятой в строке нет.
Результат: «500 ГБ»
Сохранение: деление на 1e9 и выбор единицы остаются в Bytes, помощник возвращает то же число.

#### SC-005-02
Сценарий: граница
Вход: 1_500_000_000 байт.
Получатель: Format.Bytes.
Способ: разбор
- EV-005-01: value = 1,5, срабатывает последняя ветка «0.##» — «1,5», точка меняется на запятую, её уже нет.
Результат: «1,5 МБ»
Сохранение: ветки выбора точности переезжают без изменений, поэтому дробная часть печатается так же.

#### SC-005-03
Сценарий: граница
Вход: 16_106_127_360 байт.
Получатель: Format.BytesBinary.
Способ: разбор
- EV-005-02: value = 15,0, срабатывает средняя ветка «0.#», что даёт «15».
Результат: «15 ГБ»
Сохранение: деление на 1024 в кубе и выбор единицы остаются в BytesBinary; общий помощник не знает о единицах измерения.

### AUD-006 — Исправить — ARCH-02
Место: `src/SysInfoDeep.Cli/CheckRunner.cs:148-163` (SafeFinding) и `:201-216` (RunStorageAsync).
Факт: два catch вручную собирают один и тот же «пропущенный компонент»: Verdict.Unknown, «не удалось прочитать» в Claimed и Actual, Limited = true и одна строка в Limitations; различаются только два текста — общий и «накопителя».
Последствие: форма результата при сбое определена в двух местах; добавление поля (например Evidence или примечания) придётся повторить, и ветки разойдутся.
Допуск: готово
Риск: подстановка
Договор: сохранён — сборщик принимает компонент, заголовок и оба текста, поэтому «Проверка не удалась: …» и «Компонент пропущен из-за ошибки: …» с одной стороны и «Проверка накопителя не удалась: …» с «Накопитель пропущен из-за ошибки: …» с другой остаются дословно; строка стадии и стоп-вотч остаются у вызывающих, накопленные примечания этапа возвращаются как раньше.
Исправление и проверка: приватный FailedFinding(ComponentId component, string title, string summary, string limitation); оба catch вызывают его со своими текстами. Проверка — SC-006-01/02.

#### EV-006-01
Источник: `../../../src/SysInfoDeep.Cli/CheckRunner.cs:152-162`
Подтверждает: первый экземпляр формы «компонент пропущен из-за ошибки».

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

#### EV-006-02
Источник: `../../../src/SysInfoDeep.Cli/CheckRunner.cs:205-215`
Подтверждает: второй экземпляр с теми же полями и другими двумя текстами.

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

#### EV-006-03
Источник: `../../../src/SysInfoDeep.Core/Probes/CpuIdentity.cs:94-97`
Подтверждает: вход обычного сценария — без CPUID чтение процессора бросает исключение.

            if (!Cpuid.IsSupported)
            {
                throw new PlatformNotSupportedException("CPUID is not supported on this CPU.");
            }

#### SC-006-01
Сценарий: обычный
Вход: CPUID не поддерживается, CpuidReader.Read бросает PlatformNotSupportedException.
Получатель: ComponentFinding процессора, собранный в SafeFinding.
Способ: разбор
- EV-006-03: метод бросает исключение с текстом «CPUID is not supported on this CPU.»
- EV-006-01: catch собирает Unknown, «не удалось прочитать» в обоих полях, Limited = true и одну строку ограничения с тем же текстом исключения.
Результат: Verdict.Unknown, Summary «Проверка не удалась: CPUID is not supported on this CPU.», Limitations из одной строки «Компонент пропущен из-за ошибки: CPUID is not supported on this CPU.»
Сохранение: сборщик получает те же компонент, заголовок и оба текста, поэтому результат совпадает; стадия «ошибка» и стоп-вотч остаются в вызывающем коде.

#### SC-006-02
Сценарий: ошибка
Вход: сбой этапа накопителя — исключение выходит из StorageInventory.ReadAsync (например, процесс FlashTester не запускается).
Получатель: ComponentFinding накопителя, собранный в RunStorageAsync.
Способ: разбор
- EV-006-02: catch собирает Unknown с текстами «Проверка накопителя не удалась: …» и «Накопитель пропущен из-за ошибки: …» и возвращает их вместе с накопленными примечаниями.
Результат: Verdict.Unknown, Summary с префиксом «Проверка накопителя не удалась: », Limitations из строки «Накопитель пропущен из-за ошибки: …», примечания этапа сохранены.
Сохранение: сборщик вызывается с этими же двумя текстами, поэтому префиксы, набор ограничений и возврат примечаний не меняются.

### AUD-007 — На усмотрение — ARCH-02
Место: `src/SysInfoDeep.Storage/SystemDiskGuard.cs:14` и `src/SysInfoDeep.Cli/CliOptions.cs:91-93`, `:159-163`.
Факт: имя флага согласия «--i-understand-data-loss» хранится константой в SystemDiskGuard и одновременно литералами в разборе параметров (метка case) и в сообщении об ошибке; Cli уже ссылается на Storage.
Последствие: текст флага — часть договора между парсером, гвардом и справкой; при переименовании нужно помнить несколько мест, а при рассинхроне парсер примет старый флаг, тогда как гвард назовёт новый.
Допуск: готово
Риск: подстановка
Договор: сохранён — значение константы то же, поэтому метка case остаётся достижимой, тексты сообщений не меняются, существующие проверки на приём и отказ остаются истинными.
Исправление и проверка: в CliOptions использовать SystemDiskGuard.ConsentFlag в метке case и в сообщении об ошибке. Проверка — SC-007-01/02.

#### EV-007-01
Источник: `../../../src/SysInfoDeep.Storage/SystemDiskGuard.cs:12-14`
Подтверждает: у флага согласия есть именованный владелец.

    public static class SystemDiskGuard
    {
        public const string ConsentFlag = "--i-understand-data-loss";

#### EV-007-02
Источник: `../../../src/SysInfoDeep.Cli/CliOptions.cs:91-93`
Подтверждает: парсер сравнивает параметр с литералом того же флага.

                    case "--i-understand-data-loss":
                        options.ConsentGiven = true;
                        continue;

#### EV-007-03
Источник: `../../../src/SysInfoDeep.Cli/CliOptions.cs:159-163`
Подтверждает: сообщение об отказе ещё раз повторяет текст флага.

            if (options.ProbeDisk is not null && !options.ConsentGiven)
            {
                options.Error = "Проверка реального объёма перезаписывает диск. Добавьте --i-understand-data-loss, если это ваш диск и данные не нужны.";
                return options;
            }

#### EV-007-04
Источник: `../../../tests/SysInfoDeep.Tests/CliOptionsTests.cs:30-36`
Подтверждает: тест фиксирует приём флага вместе с номером диска.

        public void ProbeWithConsent_IsAccepted()
        {
            var options = CliOptions.Parse(new[] { "--probe", "1", "--i-understand-data-loss" });

            Assert.Null(options.Error);
            Assert.Equal(1, options.ProbeDisk);
            Assert.True(options.ConsentGiven);

#### EV-007-05
Источник: `../../../tests/SysInfoDeep.Tests/CliOptionsTests.cs:23-26`
Подтверждает: тест фиксирует отказ и упоминание флага в тексте ошибки.

            var options = CliOptions.Parse(new[] { "--probe", "1" });

            Assert.NotNull(options.Error);
            Assert.Contains("--i-understand-data-loss", options.Error);

#### SC-007-01
Сценарий: обычный
Вход: --probe 1 --i-understand-data-loss.
Получатель: CliOptions.ConsentGiven.
Способ: точное выражение EV-007-04
- EV-007-02: метка case сравнивает параметр с текстом флага и ставит ConsentGiven.
- EV-007-04: тест утверждает согласие для этого запуска.
Результат: Assert.True(options.ConsentGiven);
Сохранение: константа содержит ту же строку (EV-007-01), поэтому метка остаётся достижимой и проверка не меняется.

#### SC-007-02
Сценарий: граница
Вход: --probe 1 без флага.
Получатель: CliOptions.Error.
Способ: точное выражение EV-007-05
- EV-007-03: сообщение об ошибке называет флаг текстом.
- EV-007-05: тест утверждает, что текст ошибки содержит флаг.
Результат: Assert.Contains("--i-understand-data-loss", options.Error);
Сохранение: подстановка константы даёт тот же текст, поэтому утверждение теста остаётся истинным.

### AUD-008 — Нужно уточнить — ARCH-10, TXT-07
Место: `src/SysInfoDeep.Core/Report/ReportWriter.cs:333-344`, `src/SysInfoDeep.Core/Native/Elevation.cs:36-49`, `src/SysInfoDeep.Storage/FlashTesterJson.cs:304-314`, `FlashTesterLocator.cs:100-102`, `Native/DiskNative.cs:180`, `src/SysInfoDeep.Core/Native/Win32Native.cs:10-12`, `src/SysInfoDeep.Core/Storage/DiskContracts.cs:69-78`.
Факт: в публичных сборках объявлены члены без потребителей внутри проекта: ReportWriter.RequiredSections (комментарий утверждает «Used by tests», но ни тесты, ни исходники к нему не обращаются), internal FormatSeconds, FlashTesterJson.Describe (повторяет сборку имени модели из StorageInventory.MapDisks), FlashTesterLocator.GetReadmeText, Elevation.TryRun, DiskNative.MapBusType, константы ErrorSuccess/ErrorInsufficientBuffer/ErrorAccessDenied, интерфейс IDiskInventory без реализации и ICapacityProbe, который реализован, но нигде не используется как тип.
Последствие: публичная поверхность обещает больше, чем используется; читатель не отличает рабочий путь от заготовки, а комментарий «используется тестами» прямо вводит в заблуждение при следующей правке отчёта.
Допуск: сверка
Ограничение: не проверено внешнее использование публичных членов Core и Storage (WPF-клиент M3 и потребители вне репозитория); отсутствие обращений в проекте этого не доказывает, поэтому решение об удалении или сохранении — отдельный шаг.

#### EV-008-01
Источник: `../../../src/SysInfoDeep.Core/Report/ReportWriter.cs:333-344`
Подтверждает: комментарий обещает использование тестами, а рядом стоит неиспользуемый внутренний помощник.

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

#### EV-008-02
Источник: `../../../src/SysInfoDeep.Storage/FlashTesterJson.cs:304-314`
Подтверждает: второй способ собрать «vendor product» для того же типа, что и в MapDisks.

        public static string Describe(FlashTesterDisk disk)
        {
            string model = string.Join(" ", new[] { disk.Vendor, disk.Product }.Where(s => !string.IsNullOrWhiteSpace(s)));
            var builder = new StringBuilder(model);
            if (disk.Usb?.Link is { Length: > 0 } link)
            {
                builder.Append(" (").Append(link).Append(')');
            }

            return builder.ToString();
        }

#### EV-008-03
Источник: `../../../src/SysInfoDeep.Storage/FlashTesterLocator.cs:100-102`
Подтверждает: второй ресурсный текст читается методом без вызывающих.

        public static string GetLicenseText() => ReadResourceText(LicenseResource);

        public static string GetReadmeText() => ReadResourceText(ReadmeResource);

#### EV-008-04
Источник: `../../../src/SysInfoDeep.Core/Native/Elevation.cs:36-43`
Подтверждает: публичный помощник запуска нативной операции без обращений.

        public static bool TryRun(Action action, out string error)
        {
            try
            {
                action();
                error = string.Empty;
                return true;
            }

#### EV-008-05
Источник: `../../../src/SysInfoDeep.Storage/Native/DiskNative.cs:180`
Подтверждает: помощник, который только повторяет приведение типа.

        public static int MapBusType(uint busType) => (int)busType;

#### EV-008-06
Источник: `../../../src/SysInfoDeep.Core/Native/Win32Native.cs:10-12`
Подтверждает: объявленные коды ошибок нигде не сравниваются.

        public const int ErrorSuccess = 0;
        public const int ErrorInsufficientBuffer = 122;
        public const int ErrorAccessDenied = 5;

#### EV-008-07
Источник: `../../../src/SysInfoDeep.Core/Storage/DiskContracts.cs:74-78`
Подтверждает: интерфейс пробы объявлен, но вызывающий код работает с конкретным классом.

    /// <summary>Runs the bundled FlashTester probe on an explicitly chosen, non-system disk.</summary>
    public interface ICapacityProbe
    {
        Task<CapacityProbeResult> ProbeAsync(DiskInfo disk, TimeSpan timeout, CancellationToken cancellationToken);
    }

### AUD-009 — Нужно уточнить — TYPE-02, API-01
Место: `src/SysInfoDeep.Core/Probes/GpuProbe.cs:120-125`, `:134-140`; `src/SysInfoDeep.Core/Analysis/GpuAnalyzer.cs:15-17`, `:26-33`; `src/SysInfoDeep.Core/Report/ReportWriter.cs:31-34`, `:57-60`.
Факт: собранные данные не доходят до получателя в двух местах. Во-первых, GpuProbe.Read наполняет словарь ключами wmi.video[i].* и кладёт его в GpuReport.Raw, но GpuAnalyzer.Analyze строит собственный словарь из ключей dxgi.* и report.Raw не читает, поэтому WMI-значения GPU в «сырых данных» отчёта отсутствуют. Во-вторых, ReportFiles.Warnings объявлен и всегда пуст: локальный список warnings в Write создаётся, но ни разу не пополняется.
Последствие: диагностика, за которую заплатили опросом WMI, молча теряется на полпути, а поле Warnings обещает сведения, которых не бывает; потребитель не отличает «предупреждений нет» от «их не собирали».
Допуск: сверка
Ограничение: не установлено, должен ли raw WMI попадать в отчёт и кто заполняет Warnings — это решение о договоре отчёта; без него правка изменит содержимое «сырых данных» или форму результата Write.

#### EV-009-01
Источник: `../../../src/SysInfoDeep.Core/Probes/GpuProbe.cs:120-125`
Подтверждает: собранный словарь уходит в результат пробы.

            return new GpuReport
            {
                Adapters = adapters,
                Limitations = limitations,
                Raw = raw,
            };

#### EV-009-02
Источник: `../../../src/SysInfoDeep.Core/Probes/GpuProbe.cs:134-140`
Подтверждает: в этот словарь попадают значения WMI по адаптерам.

            for (int i = 0; i < rows.Count; i++)
            {
                foreach (var pair in rows[i])
                {
                    raw[$"wmi.video[{i}].{pair.Key}"] = pair.Value;
                }
            }

#### EV-009-03
Источник: `../../../src/SysInfoDeep.Core/Analysis/GpuAnalyzer.cs:15-17`
Подтверждает: анализатор заводит свой словарь и берёт из отчёта только ограничения, то есть report.Raw не читается.

            var evidence = new List<Evidence>();
            var raw = new Dictionary<string, string>(StringComparer.Ordinal);
            var limitations = new List<string>(report.Limitations);

#### EV-009-04
Источник: `../../../src/SysInfoDeep.Core/Analysis/GpuAnalyzer.cs:26-33`
Подтверждает: в отчёт идут только ключи dxgi.*, собранные заново.

            foreach (var adapter in report.Adapters)
            {
                string key = $"dxgi.{adapter.BusName}";
                raw[key + ".name"] = adapter.DxgiName;
                raw[key + ".luid"] = adapter.AdapterLuid.ToString();
                raw[key + ".subsystem"] = adapter.SubSystemId.ToString("X8");
                raw[key + ".revision"] = adapter.Revision.ToString("X2");
                raw[key + ".dedicatedVideoMemoryBytes"] = adapter.DedicatedVideoMemory.ToString();

#### EV-009-05
Источник: `../../../src/SysInfoDeep.Core/Report/ReportWriter.cs:31-34`
Подтверждает: список предупреждений создаётся и дальше не пополняется.

            var warnings = new List<string>();
            var snapshot = PassportSnapshot.FromPassport(passport);
            string json = snapshot.ToJson();
            string dataHash = PassportSnapshot.ComputeHash(json);

#### EV-009-06
Источник: `../../../src/SysInfoDeep.Core/Report/ReportWriter.cs:57-60`
Подтверждает: наружу отдаётся именно этот, всегда пустой список.

                MarkdownHash = FileHash(target.MarkdownPath),
                TextHash = FileHash(target.TextPath),
                Warnings = warnings,
            };

## Вне плана: поведение

Ниже — замеченное по чтению расхождение поведения; это не шаги правки и не проверено запуском:
- CapacityProbeRunner.ProbeAsync передаёт в SystemDiskGuard.Check жёсткое consentGiven: true, то есть при прямом вызове гвард не может отказать по согласию; сейчас согласие проверяется в CLI до вызова.
- Wmi.Query по таймауту возвращает пустой результат, но запущенная задача не отменяется и продолжает работать в фоне.
- RamProbe приводит частоту модуля из WMI к int без проверки диапазона, поэтому некорректное значение теоретически может переполниться.
