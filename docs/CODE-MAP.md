# Карта кода SysInfoDeep

Навигационный документ: где что лежит, какие контракты связывают модули и как данные идут от источника к отчёту. Источник истины — код; при расхождении верьте коду и обновите карту.

## Слои

```
src/SysInfoDeep.Core      опрос железа, вердикты, отчёты (без зависимости от Storage)
src/SysInfoDeep.Storage   паспорт диска (IOCTL/Identify/SMART), встроенный FlashTester
src/SysInfoDeep.Cli       точка входа, русский CLI, батч, сборка отчётов
tests/SysInfoDeep.Tests   xUnit: вердикты, отчёты, пути, JSON FlashTester, CLI-параметры
data/sku/sku.json         seed-база CPU/GPU (встраивается в Core)
third_party/FlashTester/  flashtester.exe v0.4.1 (MIT) + LICENSE + SHA256SUMS + VENDOR.json
```

Зависимости: `Cli → Storage → Core`; `Core` не знает о `Storage`. Контракты хранилища объявлены в Core (`Storage/DiskContracts.cs`), реализация — в Storage.

## Поток одного запуска

`Cli/Program.Main` → `CliOptions.Parse` → `CheckRunner.RunAsync`:

1. `SystemProbe.Read(version)` → `MachineInfo` (реестр BIOS, WMI, Windows-версия, права).
2. `CpuidReader.Read()` → `CpuIdentity` (CPUID: vendor, family/model/stepping, кэш, ядра, гипервизор).
   `CpuNameSources.Collect(identity)` → `CpuNameReport` (CPUID brand, реестр, WMI, SMBIOS Type 4 + матрица расхождений).
   `CpuAnalyzer.Analyze(identity, names, SkuDatabase.Default)` → `ComponentFinding`.
3. `RamProbe.Read()` → `RamReport` (GlobalMemoryStatusEx, GetPhysicallyInstalledSystemMemory, SMBIOS Type 17 / WMI).
   `RamAnalyzer.Analyze(report)` → `ComponentFinding`.
4. `FlashTesterLocator.Locate()` → `FlashTesterBinary` (встроенный exe → `%TEMP%\SysInfoDeep\flashtester-v0.4.1`, либо `flashtester.exe` рядом с программой).
   `StorageInventory.ReadAsync(client, inspector)`:
   - `FlashTesterClient.RunAsync(["list","--json"])` → `FlashTesterJson.ParseDiskList` → `StorageInventory.MapDisks` → `DiskInfo[]`;
   - `WindowsDiskInspector.Enrich(disks)` добавляет NVMe/ATA Identify, SMART, точный объём.
   По `--probe N`: `SystemDiskGuard.Check(disk, consent)` → `CapacityProbeRunner.ProbeAsync` → `flashTester probe --disk N --destroy --json` → `CapacityProbeResult` в `DiskInfo.Probe`.
   `DiskAnalyzer.Analyze(disks)` → `ComponentFinding`.
5. `GpuProbe.Read()` → `GpuReport` (DXGI adapter desc, D3D11 feature level, WMI-имена).
   `GpuAnalyzer.Analyze(report, SkuDatabase.Default)` → `ComponentFinding`.
6. `Passport` → `ReportPaths.Resolve` → `ReportWriter.Write`:
   `PassportSnapshot.FromPassport` → канонический JSON → SHA-256 → `.md`, `.txt` (+ `.json` по `--json`).
   В батче `BatchIndex.Append` дописывает строку в `index.csv`.
7. Код возврата: `Fake → 2`, `Suspicious → 1`, иначе `0`; ошибка запуска `3`; неверные параметры `64`.

## Контракты Core

| Тип | Файл | Роль |
|---|---|---|
| `Verdict` | `Models/Verdict.cs` | `Unknown < Ok < Suspicious < Fake`; `Max` даёт худший вердикт |
| `ComponentFinding` | `Models/ComponentFinding.cs` | заявлено/реально/вердикт/улики/сырьё/ограничения |
| `MachineInfo` | `Models/MachineInfo.cs` | машина, ОС, серийники (только в отчёт), `ShortId` для батча |
| `Passport` | `Models/Passport.cs` | снимок запуска: машина, находки, примечания, `Overall` |
| `CpuIdentity` | `Probes/CpuIdentity.cs` | CPUID-факты; `LastLevelCacheBytes`, `Signature`, `ModelName`, `BaseFrequencyMhz` |
| `CpuBrandText` | `Probes/CpuBrandText.cs` | строка имени → модель («Intel Celeron J4105») и базовая частота |
| `CpuNameReport` | `Probes/CpuNameSources.cs` | 4 уровня имени, расхождения, `OsCores`/`OsThreads`, SMBIOS-ядра |
| `RamReport` | `Probes/RamProbe.cs` | доступно Windows, установлено, модули, ограничения |
| `GpuReport` / `GpuAdapterInfo` | `Probes/GpuProbe.cs` | адаптеры DXGI, feature level, PCI id, имя Windows |
| `DiskInfo` | `Storage/DiskContracts.cs` | паспорт диска + `Probe` + `Smart` + `Limitations` |
| `CapacityProbeResult` | `Storage/DiskContracts.cs` | статус/заявлено/реально/модуль/детали FlashTester |
| `IDiskInventory` | `Storage/DiskContracts.cs` | обогащение списка дисков (без записи) |
| `ICapacityProbe` | `Storage/DiskContracts.cs` | разрушительная проверка объёма (реализация в Storage) |
| `SkuDatabase` | `Sku/SkuDatabase.cs` | офлайн seed: сигнатуры CPU (+`Details`, `Skus`), заявленные модели, GPU по PCI id |
| `CpuSkuResolver` | `Sku/CpuSkuResolver.cs` | подбор моделей внутри семейства по ядрам, потокам и базовой частоте |
| `ReportTarget` / `ReportFiles` | `Report/ReportPaths.cs`, `Report/ReportWriter.cs` | куда писать и что записалось (хэши); `SanitizeFileName` — единственное правило имени файла отчёта |
| `PassportSnapshot` | `Report/PassportSnapshot.cs` | канонический JSON, `ComputeHash` (данные) и `ComputeFileHash` (файлы: отчёт, встроенный FlashTester) |

## Правила вердиктов

- CPU (`CpuAnalyzer`): строка «Реально» называет модель из строки имени процессора (`CpuBrandText`), пока она не противоречит подписи CPUID; к модели добавляется кодовое имя и год семейства. Имя из прошивки никогда не выдаётся за реальное, если не сходится с семейством. FAKE при противоречии имени производителю CPUID, при нехватке ядер относительно заявленной модели (когда нет гипервизора) или кэша ниже заявленного, при «слабом» семействе с сильным именем; под чужим гипервизором FAKE понижается до SUSPICIOUS (EC-001). SUSPICIOUS при несоответствии имени семейству, расхождении уровней, а также под чужим гипервизором (KVM/VMware/…). Под Microsoft Hv/VBS вердикт не понижается, но добавляется ограничение про виртуализацию (EC-001, уточнение 2026-12-03); число ядер тогда берётся из Windows. Если строка имени пустая или переписана, `CpuSkuResolver` подбирает модели по ядрам и частоте (улика «Подбор модели»), а улика «Справка» даёт год, графику, память и TDP семейства.
- RAM (`RamAnalyzer`): FAKE, если доступно Windows меньше половины установленного; SUSPICIOUS при большом резерве, расхождении с суммой модулей или доступном объёме больше установленного.
- Диск (`DiskAnalyzer`): FAKE при `probe.usable < 90% claimed` или статусе `fake`; SUSPICIOUS при `defective`/`read-only`/`unreliable`, красных флагах шины, заглушке серийника, расхождении модели/объёма с Identify, плохом SMART. Без probe — OK + ограничение.
- GPU (`GpuAnalyzer`): FAKE, если PCI id принадлежит слабой карте, а имя заявляет топовую; SUSPICIOUS при несовпадении имени с базой, малом VRAM, низком feature level для заявленного класса. DXGI может вернуть одну карту несколько раз (по записи на выход дисплея) — адаптеры схлопываются по vendor/device/VRAM/имени, иначе улики дублируются. Уровень возможностей — D3D11, полная поддержка DX12 не проверяется (так и написано в улике).
- Пустой/недоступный источник → `Verdict.Unknown`, `Limited = true`, без выдуманных данных.

## Инварианты

- Ни одного write-IOCTL к диску в коде. Единственная запись — `flashtester probe --destroy`, и только после `SystemDiskGuard` (системный/защищённый диск запрещён всегда) и явного `--i-understand-data-loss`.
- Отчёты `.md` и `.txt` пишутся всегда. Папка по умолчанию — рядом с exe; если задана явная папка, пишем туда. При отказе записи цепочка: `явная папка → %TEMP% → папка exe → CWD` (причина отказа попадает в отчёт).
- Сеть не используется; внешние данные не загружаются.
- Серийники попадают только в локальные отчёты (`reports/`, `SysInfoDeep-*` в `.gitignore`).

## Storage: детали реализации

- `FlashTesterLocator` — встроенный ресурс `SysInfoDeep.Storage.flashtester.exe`, проверка SHA-256 `32426283…b835`, извлечение в `%TEMP%\SysInfoDeep\flashtester-v0.4.1`, fallback — файл рядом с exe.
- `FlashTesterClient` — запуск с `-q`, таймаут, `Kill(entireProcessTree)`; коды 0/1/2/3/130.
- `FlashTesterJson` — терпимый парсер (ищет первый полный JSON-объект/массив, игнорируя текст вокруг).
- `StorageInventory.MapDisks` — системный диск определяется по `%SystemDrive%` и полю `protected` FlashTester.
- `WindowsDiskInspector` — `IOCTL_STORAGE_QUERY_PROPERTY` (модель/шина/серийник), `IOCTL_DISK_GET_LENGTH_INFO`, `IOCTL_VOLUME_GET_VOLUME_DISK_EXTENTS`, NVMe Identify (protocol-specific), ATA IDENTIFY, SMART READ DATA; всё best-effort с записью причины в `Limitations`. Паспортные строки принимаются только как печатный ASCII (0x20–0x7E, длина ≥ 4), иначе отбрасываются — иначе прошивка-подделка подсовывает «????» и ломает сверку моделей. Системный диск открывается только на чтение (SC-005), поэтому ATA IDENTIFY/SMART на нём недоступны и это попадает в ограничения. Журнал SMART NVMe (02h) не реализован — для NVMe-дисков в отчёт идёт явное ограничение.
- `StorageInventory.MapDisks` — если один том виден на нескольких физических дисках (Storage Space/RAID/динамический диск), обоим дискам добавляется ограничение «принадлежность томов приблизительна». Слоты памяти подписываются «канал / DIMM» (прошивка называет слоты одинаково внутри разных каналов).
- `SystemDiskGuard` — `Allowed` только для несистемного, незащищённого диска с согласием.

## CLI

- `CliOptions` — ручной разбор без внешних зависимостей; `--probe` требует `--i-understand-data-loss`; `--batch-dir` несовместим с `--report`.
- `ConsoleUi` — русский вывод, сводка сверху, символы ✅/⚠️/❌ с ASCII-fallback, без сырья в консоли.
- `CheckRunner` — изоляция стадий: ошибка одного компонента → `Unknown`, отчёт всё равно пишется; пауза в конце только при двойном клике (нет аргументов, интерактивная консоль).

## Тесты (что покрыто)

`CpuAnalyzerTests` (i9 на Jasper Lake, spoof бренда, гипервизор, неизвестная сигнатура), `CpuModelNamingTests` (модель из строки имени, частота, подбор J4105/J5005 по ядрам и 1,5 ГГц, пустая строка, полнота справки в базе), `RamAnalyzerTests` (48/8, резерв, модули), `DiskAnalyzerTests` + `SystemDiskGuardTests` (2 ТБ → 64 ГБ, системный диск, USB-подмена), `GpuAnalyzerTests` (GT 710 под именем RTX 4090), `NameComparisonTests` (в `GpuAnalyzerTests.cs`), `SkuDatabaseTests`, `FlashTesterJsonTests`, `StorageInventoryMappingTests` (в `FlashTesterJsonTests.cs`), `ReportWriterTests` + `ReportPathsTests` (в `ReportWriterTests.cs`), `MachineInfoTests` (DMI-заглушки серийника), `CliOptionsTests`.

## Данные и утилиты

- `data/sku/sku.json` — встроенная база (v4): сигнатуры CPU с `details` (кодовое имя, год, графика, память, TDP) и `skus` (модели внутри семейства с ядрами и базовой частотой), заявленные модели, GPU по PCI id.
- `tools/data/cpu-details.json` — источник справки и моделей по семействам; правится руками.
- `tools/update-sku-cpu-details.py` — переносит `cpu-details.json` в `sku.json` точечной вставкой строк (формат файла сохраняется), идемпотентен, пишет лог в `%TEMP%`.

## Обновление карты

Карта обновляется в том же diff, что и изменение контракта (новый публичный тип, изменённая сигнатура, новый источник данных, изменение правил вердикта). Проверяйте, что символ существует в коде, прежде чем добавлять строку.
