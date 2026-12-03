# Переиспользование: что открыто, что закрыто, что берём

Ответ на вопрос «есть ли исходники CPU-Z / GPU-Z и можно ли собрать из них единый инструмент».

## Закрытые — исходников нет, слепить нельзя

| Инструмент | Лицензия | Исходники | Можно ли встроить |
|---|---|---|---|
| [CPU-Z](https://www.cpuid.com/softwares/cpu-z.html) | Freeware, закрытая | Нет | Нет. Только запуск как отдельного приложения (не единый инструмент) |
| [GPU-Z](https://www.techpowerup.com/gpuz/) | Freeware, закрытая | Нет | Нет |
| [HWiNFO](https://www.hwinfo.com/) | Закрытая (free/pro) | Нет | Нет |
| [AIDA64](https://www.aida64.com/) | Коммерческая, закрытая | Нет | Нет |

**Вывод:** из закрытых бинарников единый инструмент юридически и технически не собрать. Можно лишь сделать «оболочку-запускалку», которая открывает их по очереди — это не единый инструмент, зависит от их лицензий, обновлений и реакций антивируса. Поэтому делаем своё из открытых компонентов.

## Открытые — можно переиспользовать

| Компонент | Язык | Лицензия | Что даёт | Как берём |
|---|---|---|---|---|
| [LibreHardwareMonitor](https://github.com/LibreHardwareMonitor/LibreHardwareMonitor) | C# | **MPL-2.0** | CPUID, MSR, SMART, SPD, датчики, температуры | Библиотека (LHM Lib) в нашем C#-ядре; файлы LHM остаются под MPL (file-level copyleft, совместимо с MIT-проектом) |
| [FlashTester](https://github.com/Dissimilis/FlashTester) | Rust | **MIT** | Быстрый probe реального объёма, полный тест, вердикты, evidence-лист, база NAND, защита системного диска | Bundled `flashtester.exe` v0.4.1 как подпроцесс (JSON/exit-codes); позже — вендоринг кода probe в Rust-ядро (M4) |
| [CrystalDiskInfo](https://github.com/hiyohiyo/CrystalDiskInfo) | C++ | **MIT** | Паспорт диска, SMART, IDENTIFY (ATA/NVMe/RAID) | Референс алгоритмов; при C++-варианте — прямое переиспользование |
| [VMAware](https://github.com/NotRequiem/VMAware) | C++ | **MIT** | ~200 проверок VM/гипервизора | Референс/порт проверок гипервизора в cpu-check |
| [PawnIO](https://github.com/namazso/PawnIO) | Pawn/C | **GPL-2.0** (драйвер), модули LGPL-2.1 | Подписанный драйвер доступа к MSR/IO/SPD | Отдельный агрегат: неиспользуемый инсталлятор драйвера, opt-in (M3); GPL-драйвер как отдельная программа совместим с MIT-приложением |
| [f3](https://github.com/AltraMayor/f3) | C | GPL-3.0 | Тест флеш-мошенничества (Linux) | **Не линкуем** в MIT-проект (GPL-3.0); только референс. Используем FlashTester вместо |
| [CapacityTester](https://github.com/c0xc/CapacityTester) | C++ | GPL-3.0 | GUI тест фейковых USB | Только референс (GPL-3.0) |
| [py-cpuinfo](https://github.com/workhorsy/py-cpuinfo) | Python | MIT | CPUID чистым Python | **Исключён** владельцем (не Python) |

## Идеи без кода

- [FindTheLaptop](https://github.com/rashid-ahmad199/FindTheLaptop) — **All Rights Reserved**: код копировать/модифицировать нельзя. Берём только идеи (структура отчёта, вердикт, batch). Его тест диска слаб (временный файл, не probe объёма) — наше преимущество.
- [OpenHuizeBox / DETECTOR_COVERAGE.md](https://github.com/zhihuiyuze/OpenHuizeBox/blob/main/docs/DETECTOR_COVERAGE.md) — каталог «что подменяется на каком уровне» (взгляд противника). Референс для матрицы несоответствий.
- [cc-spec-checker](https://github.com/musetermind/cc-spec-checker) (MIT) — живой пример связки C# + LHM + PawnIO (opt-in). Референс интеграции.

## Лицензия нашего проекта

- Наш код: **MIT**.
- Bundled FlashTester: MIT (атрибуция, копия LICENSE в `third_party/FlashTester/`).
- LHM: MPL-2.0 (файлы LHM не меняем лицензию; наши файлы MIT).
- PawnIO: GPL-2.0 драйвер как отдельный агрегат, opt-in, неиспользуемый инсталлятор (прецедент cc-spec-checker).
- **Не берём GPL-3.0 код** (f3, CapacityTester) в линковку — только референс.
- Отчёты пользователей (серийники, ключи Windows) — **никогда в git**; `.gitignore` исключает `reports/`.
