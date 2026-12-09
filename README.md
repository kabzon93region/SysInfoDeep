# SysInfoDeep

<img src="assets/app-icon.png" width="96" align="right" alt="SysInfoDeep icon">

**Честный паспорт железа ноутбука: что заявлено в Windows против того, что реально.**
Выявление подделок CPU / RAM / SSD / GPU в дешёвых ноутбуках с маркетплейсов.

> Статус: **MVP-сборка 0.1.1** — портативный exe, идентификация CPU/RAM/диска/GPU, вердикты и отчёты `.md` + `.txt`.
> В офлайн-базе 53 семейства процессоров и 382 видеокарты; 138 автотестов. Дальше: обкатка на первой партии ноутбуков (M2).
> Лицензия: MIT.

**Скачать:** готовый `SysInfoDeep.exe` — в разделе [Releases](../../releases/latest). Установка не нужна, .NET на проверяемой машине не требуется.

## Зачем

Дешёвые ноутбуки часто показывают в Windows «i9 / 48 ГБ / 2 ТБ SSD», а внутри — Celeron N95, 8 ГБ и 64 ГБ eMMC. Обманывают на уровне реестра, BIOS, имени процессора (AMD MSR) и прошивки контроллера диска. SysInfoDeep опрашивает железо напрямую, сверяет источники и проверяет поведением — и выдаёт вердикт с доказательствами для спора.

Программа называет процессор так, как его видит сама: «Intel Celeron J4105 (Gemini Lake, 2017) — 4 ядра, 4 потока, 1,5 ГГц, кэш 4 МБ», плюс справка о семействе (графика, память, TDP) — искать модель в интернете не нужно.

Подтверждённые случаи и механизмы: [docs/RESEARCH.md](docs/RESEARCH.md).

## Как пользоваться

1. Скопируйте `SysInfoDeep.exe` на флешку или на рабочий стол проверяемого ноутбука.
2. Запустите двойным кликом. Через несколько секунд появится сводка: заявлено → реально и вердикт по каждому компоненту.
3. Рядом с программой появятся два файла отчёта: `.md` и `.txt`. Их можно показать продавцу или приложить к спору.

Проверка работает без установки, без .NET на целевой машине и без сети. Системный диск никогда не записывается.

Подробная инструкция для проверяющего (что нажимать, как читать вердикты, как приложить отчёт к спору): [docs/QUICKSTART.md](docs/QUICKSTART.md).

```
SysInfoDeep.exe                         быстрая проверка (по умолчанию)
SysInfoDeep.exe --list                  показать диски и их номера
SysInfoDeep.exe --probe 1 --i-understand-data-loss
                                        проверить реальный объём диска (СТИРАЕТ данные на нём)
SysInfoDeep.exe --out D:\reports        сохранить отчёты в папку
SysInfoDeep.exe --batch-dir D:\batch    режим партии: отчёт на каждую машину + index.csv
SysInfoDeep.exe --help                  справка на русском
```

Отчёты всегда сохраняются в `.md` и `.txt` (FR-017). По умолчанию — рядом с программой; если задана папка (`--out`/`--report`), то в неё. Когда папка недоступна для записи, программа пробует временную папку, затем папку программы и текущую папку, и сообщает фактический путь. Коды возврата: `0` — всё в порядке, `1` — подозрительно, `2` — подделка, `3` — ошибка, `64` — неверные параметры.

## Сборка и тесты

```
dotnet test SysInfoDeep.sln
powershell -ExecutionPolicy Bypass -File tools\build-release.ps1
```

`build-release.ps1` делает `dotnet publish` в режиме `--self-contained -r win-x64 -p:PublishSingleFile=true` и печатает SHA-256 готового exe. Сборка одной командой вручную:

```
dotnet publish src/SysInfoDeep.Cli -c Release -r win-x64 --self-contained -p:PublishSingleFile=true
```

## Устройство

- `src/SysInfoDeep.Core` — опрос CPU (CPUID в пользовательском режиме), памяти, GPU (DXGI + D3D11), сборка вердиктов, отчёты.
- `src/SysInfoDeep.Storage` — паспорт диска (IOCTL, NVMe/ATA Identify, SMART), встроенный FlashTester (извлекается во временную папку), защита системного диска.
- `src/SysInfoDeep.Cli` — читаемый CLI на русском, батч-режим, портативная сборка.
- `data/sku/` — офлайн-база моделей CPU/GPU, встроена в exe; справка по семействам и модели внутри семейств.
- `third_party/FlashTester/` — вендоренный `flashtester.exe` v0.4.1 (MIT) + лицензия + SHA-256.

Карта кода: [docs/CODE-MAP.md](docs/CODE-MAP.md). Архитектура и решения: [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md).

## Документы

- [docs/PLAN.md](docs/PLAN.md) — **актуализированный план исполнения** (авторитетный).
- [docs/SPEC.md](docs/SPEC.md) — **требования** (FR/SC/EC, capability map, границы).
- [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md) — архитектура и фактические решения M0.
- [docs/CODE-MAP.md](docs/CODE-MAP.md) — карта кода (модули, контракты, поток данных).
- [docs/ROADMAP.md](docs/ROADMAP.md) — обзор вех.
- [docs/RESEARCH.md](docs/RESEARCH.md) — исследование (механизмы обмана, инструменты, источники).
- [docs/REUSE.md](docs/REUSE.md) — лицензии и переиспользование.
- [tasks/plan.md](tasks/plan.md), [tasks/todo.md](tasks/todo.md) — технический план и задачи.

## Лицензии

Наш код — MIT (см. [LICENSE](LICENSE)). Встроенный FlashTester — MIT, текст лицензии лежит в `third_party/FlashTester/LICENSE` и доступен из программы (`--licenses`). GPL-3.0 код (f3, CapacityTester) не линкуется. Отчёты с серийными номерами не коммитятся (`reports/` в `.gitignore`).

---

# SysInfoDeep (EN)

**Honest hardware passport for laptops: claimed vs real.** Detects fake CPU / RAM / SSD / GPU specs in cheap marketplace laptops by querying hardware directly, cross-checking sources, and verifying with behavior tests — producing an evidence report for disputes.

Status: MVP build 0.1.1 (portable single-file exe, CPU/RAM/disk/GPU identification, verdicts, `.md` + `.txt` reports; 53 CPU families and 382 GPUs in the offline database; 138 tests). Next: first-batch validation (M2). MIT license. Download: [Releases](../../releases/latest).

Closed tools (CPU-Z, GPU-Z, HWiNFO, AIDA64) have no source; we build from open components (FlashTester, CrystalDiskInfo, VMAware) plus our own code. See [docs/REUSE.md](docs/REUSE.md).
