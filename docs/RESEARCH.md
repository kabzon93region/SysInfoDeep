# SysInfoDeep — исследование: как выявлять поддельные характеристики ноутбуков

Дата: 2026-12-03. Этап: только исследование и концепция, без реализации.

**Краткий вывод:** зрелой открытой программы «один запуск — честный вердикт по всему ноутбуку» практически нет. Ближайший аналог — свежий проект [FindTheLaptop](https://github.com/rashid-ahmad199/FindTheLaptop) (ноябрь 2026), но он сырой, с закрытой лицензией и слабо ловит главную подделку — завышенный объём диска. По отдельным компонентам есть отличные бесплатные инструменты (CPU-Z 2.19+, GPU-Z, FlashTester, ValiDrive, CrystalDiskInfo). Ниша для собственной программы свободна, технически она вполне реализуема: базовая проверка работает без драйверов и занимает около минуты.

---

## 1. Проблема и реальные случаи

Дешёвые ноутбуки с маркетплейсов (AliExpress, Ozon, WB и т.п.) часто показывают в Windows «i9 / 48 ГБ / 2 ТБ SSD», а внутри — Celeron N95 или старый i3, 8 ГБ памяти и 64 ГБ eMMC. Обманывают не наклейкой, а системными данными: покупатель открывает «Сведения о системе» или диспетчер задач и видит заявленное.

Подтверждённые публичные случаи:

- **Chuwi CoreBook X / CoreBook Plus / мини-ПК Ubox (март 2026):** продавались как Ryzen 5 7430U (Zen 3), внутри стоял Ryzen 5 5500U (Zen 2). Производитель **модифицировал BIOS**, поэтому Windows, AIDA64 и даже старые версии CPU-Z показывали «7430U». Подлог вскрыли только при разборке (маркировка чипа OPN 100-000000375) и по несовпадению кэша L3 (2×4 МБ вместо 2×8 МБ) и слабым бенчмаркам. Дистрибьютор объявил отзыв и возвраты. Источники: [Хабр / Tech Debunker](https://habr.com/ru/articles/1012362/), [TechPowerUp](https://www.techpowerup.com/347336/chinese-laptop-maker-chuwi-advertised-amd-ryzen-5-7430u-soc-but-shipped-the-older-ryzen-5-5500u), [Notebookcheck](https://www.notebookcheck.net/CPU-fraud-next-round-Chuwi-CoreBook-Plus-with-supposed-AMD-Ryzen-5-7430U-also-affected.1248660.0.html), [igor'sLAB об отзыве](https://www.igorslab.de/en/chuwi-is-recalling-defective-ryzen-components-corebook-x-and-corebook-plus-models-can-be-returned-until-the-end-of-may/).
- **Ninkear A15 Pro:** та же материнская плата, та же подмена. Скриншоты AIDA64 и CPU-Z расходились в имени, но сходились в кэше L3 2×4 МБ — это и выдало 5500U. [Хабр](https://habr.com/ru/articles/1012362/), [Notebookcheck](https://www.notebookcheck.net/Another-laptop-brand-affected-by-CPU-fraud-Manufacturer-promises-clarification.1256384.0.html).
- **CPU-Z 2.19** после скандала научился распознавать эту подмену и показывает настоящее имя 5500U. [ComputerBase](https://www.computerbase.de/news/apps/nach-update-cpu-z-2-19-meldet-fake-7430u-jetzt-als-ryzen-5-5500u.96560/), [VideoCardz](https://videocardz.com/newz/chuwi-fake-ryzen-5-7430u-case-widens-distributor-offers-full-refunds-cpu-z-updated).
- **РФ-контекст:** Hi-Tech Mail / РБК со ссылкой на разработчика Артёма Кротова предупреждают о подмене процессоров на маркетплейсах; рекомендуется проверять BIOS, маркировку и грузиться с независимой ОС. Важная оговорка Кротова: **бенчмарки сами по себе не доказательство** — разные процессоры могут давать близкие результаты. [РБК](https://www.rbc.ru/rbcfreenews/6b0ef6663266fe99d09fe03c).
- **Поддельные флеш-накопители «2 ТБ»:** Стив Гибсон (GRC) купил 12 дешёвых «1–2 ТБ» флешек на Amazon — **все 12 оказались подделками** (реально ~64 ГБ). [GRC ValiDrive](https://www.grc.com/validrive.htm), [Tom's Hardware](https://www.tomshardware.com/news/new-freeware-detects-fake-usb-drives-with-inflated-capacity).
- **Поддельные видеокарты:** старые чипы NVIDIA (G84/G92/GT215/GF108 и т.п.) с перешитым VBIOS продаются как новые модели; GPU-Z с версии 2.12 помечает их **[FAKE]**. [TechPowerUp](https://www.techpowerup.com/248487/techpowerup-gpu-z-v2-12-0-released), [форум NVIDIA](https://www.nvidia.com/en-us/geforce/forums/game-ready-drivers/13/284398/gpu-z-released-with-fake-card-detection/).

---

## 2. Как именно подделывают данные (уровни обмана)

Ключ к пониманию: Windows берёт «характеристики» из нескольких источников, и каждый можно обмануть по-своему. Чем глубже уровень, тем больше инструментов врёт.

| Уровень | Что делают | Что начинает врать | Чем ловится |
|---|---|---|---|
| **1. Реестр / Windows** | Правят `HKLM\HARDWARE\DESCRIPTION\System\CentralProcessor\0\ProcessorNameString`, OEM-данные; ставят модифицированный образ Windows | Диспетчер задач, «Параметры → О системе», dxdiag, msinfo32 | CPU-Z (читает CPUID напрямую), сверка источников |
| **2. SMBIOS / BIOS** | Прошивают таблицы DMI (тип 4 — CPU, тип 17 — модули памяти, тип 1 — система) утилитами вроде AMIDEWIN; на AMI-платах — [SmbiosChanger](https://github.com/Acrozi/SmbiosChanger) на этапе UEFI | msinfo32, AIDA64, HWiNFO (частично), «Установленная память» в Параметрах | Прямой CPUID, тесты поведения, сверка с базой моделей |
| **3. Имя CPU через MSR (AMD)** | На AMD Family 10h–19h BIOS может переписать строку имени процессора через регистры `Core::X86::Msr::ProcNameString` — это штатная возможность, которой пользуются мошенники. Готовая утилита: [amd-brand-string-edit](https://github.com/InvoxiPlayGames/amd-brand-string-edit) | **Всё, включая CPU-Z ≤ 2.18**, диспетчер задач, Параметры | Кэш/топология из CPUID (их так не подменить), база SKU, бенчмарки, маркировка чипа; CPU-Z 2.19+ |
| **4. Прошивка контроллера диска** | Дешёвая NAND / microSD / eMMC на 64 ГБ, контроллер перепрошит рапортовать 2 ТБ. Запись за пределы реального объёма **молча теряется или заворачивается по кругу** (wrap-around). Каталог файловой системы помещается в реальные 64 ГБ, поэтому файлы «видны», но содержимое пустое | Все программы: объём диска везде «2 ТБ» | Только тест записью-чтением по всему диапазону адресов (h2testw / f3 / FlashTester / ValiDrive), IDENTIFY, тип шины, скорость |
| **5. GPU** | Перешитый VBIOS старой карты, подменённые строки драйвера | Диспетчер устройств, dxdiag, игры «по названию» | GPU-Z: PCI ID против имени, шейдерные блоки, feature level DirectX |
| **6. Гипервизор / руткит (редко)** | Модифицированная Windows с прослойкой, подменяющей даже CPUID | Теоретически всё | Бит гипервизора в CPUID, загрузка с чистого внешнего носителя |

Важные нюансы:

- **Intel:** строка имени зашита в сам процессор, подменить её на уровне CPUID нельзя (без гипервизора). Поэтому типичная подделка Intel — правка реестра: диспетчер задач врёт, CPU-Z показывает правду.
- **AMD:** имя можно подменить легальным механизмом MSR (уровень 3) — именно так обманули CPU-Z в случае Chuwi. Но **кэш и топология ядер** остаются настоящими: у 5500U L3 = 2×4 МБ, у 7430U = 2×8 МБ. Это и есть «неподделываемый» признак.
- **Память:** «Установленная память» в Параметрах Windows берётся из SMBIOS (`GetPhysicallyInstalledSystemMemory`) и может быть завышена, а диспетчер задач показывает реальную доступную память (`GlobalMemoryStatusEx`). Классическая картина подделки: «48 ГБ установлено, 8 ГБ доступно». Если врёт **и диспетчер задач** — это уже модифицированная Windows или гипервизор, лечится только чистой загрузкой. Источник: [Microsoft Learn](https://learn.microsoft.com/en-us/windows/win32/api/sysinfoapi/nf-sysinfoapi-getphysicallyinstalledsystemmemory), [случай на Reddit](https://www.reddit.com/r/techsupport/comments/1wwqq2o/only_585_gb_of_my_12_gb_ram_is_usable_61_gb/).
- **Диск:** ОС не проверяет, что записанные данные действительно записались — она верит устройству. Поддельный контроллер ошибок не рапортует, поэтому «всё работает», пока не попробовать прочитать файлы за пределами реального объёма. Источник: [GRC](https://www.grc.com/validrive.htm), [How-To Geek](https://www.howtogeek.com/how-to-spot-a-fake-ssd-before-it-corrupts-your-data/).

---

## 3. Иерархия доверия к источникам данных

От самого надёжного к самому ненадёжному:

1. **Поведение железа (тесты):** запись-чтение-сверка по всему диапазону диска, заполнение памяти паттернами, бенчмарки. Подделать можно только ценой реальной работы — мошеннику это невыгодно.
2. **Прямые инструкции CPU:** CPUID (family/model/stepping, кэш, топология, набор инструкций), MSR (реальная частота через APERF/MPERF), RDTSC. Исключение — строка имени на AMD (см. выше). Подделывается только гипервизором; бит гипервизора проверяется отдельно.
3. **Самоидентификация устройств по шине:** ATA IDENTIFY DEVICE, NVMe Identify Controller/Namespace, PCI config space (VEN/DEV/SUBSYS), USB-дескрипторы, EDID монитора. Прошивка может врать (поддельные SSD), поэтому сверяется с тестами и базой моделей.
4. **Таблицы прошивки:** SMBIOS/DMI (`GetSystemFirmwareTable('RSMB')`), ACPI. Перепрошиваются/правятся на этапе загрузки.
5. **Отчёты ОС:** WMI/CIM, реестр, DXGI-имена, «Сведения о системе». Подделываются проще всего.

**Главный принцип детектора:** один источник не доказательство. Вердикт строится на **несоответствиях между уровнями** и на **тестах поведения**. Даже если все программные уровни согласованно врут (полный BIOS-спуф), остаются CPUID-топология, база SKU и тесты.

Каталог «что можно подменить на каком уровне» подробно разобран в исследовательском проекте [OpenHuizeBox / DETECTOR_COVERAGE.md](https://github.com/zhihuiyuze/OpenHuizeBox/blob/main/docs/DETECTOR_COVERAGE.md) (это форк VirtualBox для privacy-аудита, т.е. взгляд «со стороны противника»): там прямо перечислены CPUID brand, SMBIOS типы 7/17, ACPI OEM, реестр, WMI, PCI ID — и отмечено, что **точные биты кэш-топологии CPUID (leaf 4 / 0x80000006) и MSR-утечки подделать труднее всего**.

---

## 4. Готовые решения: что уже есть

### 4.1. «Всё в одном» — почти нет

| Проект | Что делает | Плюсы | Минусы / пробелы |
|---|---|---|---|
| [FindTheLaptop](https://github.com/rashid-ahmad199/FindTheLaptop) (Python+C/C+++PS, ноябрь 2026) | Один двойной клик → HTML-отчёт: здоровье, вердикт, фейк-спеки (сверка firmware/WMI/registry/CPUID), безопасность, возраст, тесты RAM/CPU/диска | Ближе всего к нашей задаче; есть сверка источников и нативные CPUID/RAM-пробы | Лицензия **All Rights Reserved** (нельзя модифицировать/переиспользовать); 1 звезда, один автор, не проверен временем; тест диска — лишь запись временного файла, **не ловит завышенный объём**; нет базы SKU и проверки кэш-топологии; требует доустановки Python и компилятора на целевой машине |
| [cc-spec-checker](https://github.com/musetermind/cc-spec-checker) (C#, MIT, ноябрь 2026) | «Честный просмотрщик»: VRAM через DXGI, температуры через LibreHardwareMonitor + подписанный драйвер PawnIO (opt-in) | Хороший пример современного стека; MIT | Только просмотр, без вердиктов и тестов; не детектор подделок |
| [gist mckabue / laptop-hardware-verify.py](https://gist.github.com/mckabue/e8c05a13bdadfdf654bb279fb9b37d55) (Python, август 2026) | Профиль ноутбука + сверка с ожиданиями (`--expect-ram 16 --expect-cpu 4600U` → PASS/FAIL) | Простой, кроссплатформенный, нулевые зависимости | Читает **WMI/PowerShell** — т.е. именно то, что подделывают; против BIOS-спуфа бессилен |

**Вывод:** зрелого открытого all-in-one детектора с вердиктом «настоящее против заявленного», тестом реального объёма диска и базой моделей CPU/GPU — нет. Ниша свободна.

### 4.2. По компонентам (проверенные инструменты)

**Процессор:**
- [CPU-Z](https://www.cpuid.com/softwares/cpu-z.html) **2.19+** — читает CPUID напрямую; с 2.19 ловит подмену AMD 7430U→5500U. Главная быстрая проверка CPU.
- [HWiNFO](https://www.hwinfo.com/) / [AIDA64](https://www.aida64.com/) — подробный обзор, но при BIOS-спуфе могут врать вместе с системой (случай Chuwi).
- [py-cpuinfo](https://github.com/workhorsy/py-cpuinfo) (MIT, Python) — CPUID чистым Python, удобно для прототипа.
- [LibreHardwareMonitor](https://github.com/LibreHardwareMonitor/LibreHardwareMonitor) (MPL-2.0, C#, ~9.5k звёзд) — открытая библиотека: CPUID, MSR, SMART, SPD, температуры; готовый фундамент для своей программы.

**Память:**
- CPU-Z (вкладка SPD), [Thaiphoon Burner](https://www.softnology.biz/) — чтение SPD модулей (производитель, парт-номер, ранги).
- [MemTest86](https://www.memtest86.com/) / TestMem5 / [MemTest64](https://www.techpowerup.com/memtest64/) — тесты стабильности; для выявления «фейкового объёма» нужен именно тест заполнением с проверкой паттернов.
- Сверка API: `GlobalMemoryStatusEx` (реально доступно) против `GetPhysicallyInstalledSystemMemory` (SMBIOS, может врать).

**Диск / накопители:**
- [FlashTester](https://github.com/Dissimilis/FlashTester) (Rust, **MIT**, октябрь–ноябрь 2026, Win/Linux/FreeBSD) — **лучший современный инструмент**: быстрый probe реального объёма за минуты (~1000 точек 4 КБ по степенной сетке, запись в обе стороны, обнаружение wrap-around), полный тест как h2testw с ранним прерыванием, seeded-данные (нельзя пройти на старых данных), raw- и файловый режимы, карта блоков и график скорости, вердикты OK/FAKE/DEFECTIVE/READ-ONLY/UNRELIABLE, **одностраничный evidence-лист для возврата денег**, база NAND на 1457 записей, «починка» переразметкой под реальный объём, бэкап/восстановление. Защита системного диска от записи.
- [ValiDrive](https://www.grc.com/validrive.htm) (GRC, бесплатно, 96 КБ, portable) — быстрый случайный spot-check всего заявленного объёма **без разрушения данных**, случайные «неподделываемые» данные, статистика времени доступа. Ориентирован на USB-накопители.
- [h2testw](https://www.heise.de/download/product/h2testw-50539) — классика: заполнить свободное место и проверить чтением. Медленно, но надёжно.
- [f3 — Fight Flash Fraud](https://github.com/AltraMayor/f3) (GPL-3.0, C, ~3.5k звёзд, Linux) + [f3-qt](https://github.com/zwpwjwtz/f3-qt), [F3XSwift](https://github.com/vrunkel/F3XSwift) (macOS).
- [CapacityTester](https://github.com/c0xc/CapacityTester) (C++, GPL-3.0, GUI).
- [CrystalDiskInfo](https://github.com/hiyohiyo/CrystalDiskInfo) — паспорт диска (IDENTIFY), SMART, температура, тип шины; открыт.
- ChipGenius / USB Flash Drive Information Extractor — определение контроллера и NAND по ID (FlashTester встроил их базу).
- Victoria — поверхностный скан и паспорт (популярна в РФ).

**Видеокарта:**
- [GPU-Z](https://www.techpowerup.com/gpuz/) — с v2.12 детектит поддельные NVIDIA ([FAKE] + треугольник), с v2.72 для неизвестных GPU определяет feature level DirectX — дополнительный признак подмены. [Релиз 2.12](https://www.techpowerup.com/248487/techpowerup-gpu-z-v2-12-0-released), [2.72](https://windowsforum.com/news/gpu-z-2-72-0-adds-rtx-spark-and-4090-ti-es-detection-improves-gpu-sensors.453500/).

**Вспомогательное / «сторона противника»:**
- [VMAware](https://github.com/NotRequiem/VMAware) (MIT, C++, ~1.5k звёзд, ~200 проверок) — детект VM/гипервизора; полезен для проверки «не спрятано ли железо под прослойкой».
- [OpenHuizeBox](https://github.com/zhihuiyuze/OpenHuizeBox) — исследовательский форк VBox с картой покрытия детекторов (что и на каком уровне подменяется).
- [SmbiosChanger](https://github.com/Acrozi/SmbiosChanger), [EASY-HWID-SPOOFER](https://deepwiki.com/FiYHer/EASY-HWID-SPOOFER/4.4-smbios-spoofing), [amd-brand-string-edit](https://github.com/InvoxiPlayGames/amd-brand-string-edit) — инструменты спуфинга; изучать, чтобы понимать противника (сами по себе для анти-чита, не для мошенничества, но механизмы те же).
- [PawnIO](https://github.com/namazso/PawnIO) (GPL-2.0, **подписанный** драйвер, ~485 звёзд) + [модули](https://github.com/namazso/PawnIO.Modules) — современная замена WinRing0 для доступа к MSR/IO/SPD; используется LibreHardwareMonitor и cc-spec-checker. Решает проблему «уязвимых драйверов», которые блокирует Windows/антивирусы.

### 4.3. Пробелы, которые закрывает своя программа

1. Нет единого **вердикта по ноутбуку** «заявлено / реально / подделка» с доказательной базой для спора с продавцом.
2. Нет связки **CPUID-топология + офлайн-база SKU** против AMD-спуфа имени (CPU-Z это делает, но закрыт и только для CPU).
3. Нет **быстрого неразрушающего** теста объёма для **внутренних** дисков ноутбука в составе общего отчёта (ValiDrive — USB, FlashTester — отдельно).
4. Нет проверки **«установлено / доступно» по памяти** с тестом заполнением в одном окне.
5. Нет режима **«запустился при старте Windows → за минуту показал честный паспорт»** без установки Python/компиляторов.

---

## 5. Концепция собственной программы (SysInfoDeep)

### 5.1. Принцип

**«Не верь отчётам — спроси железо и проверь поведением».** Для каждого компонента собираем три независимых источника (отчёты ОС / самоидентификация / тест), строим матрицу несоответствий и выносим вердикт. Итог — «паспорт ноутбука»: что заявлено, что реально, где ложь, с доказательствами.

### 5.2. Модули проверки

**CPU:**
- Читаем CPUID напрямую (user-mode, без драйвера): vendor, family/model/stepping, кэш и топология (leaf 4 / 0x8000001D / 0xB / 0x1F), ядра/потоки, наборы инструкций (AVX2 и т.д.), бит гипервизора (leaf 1 ECX[31], leaf 0x40000000).
- Сверяем строку имени из четырёх мест: CPUID brand, реестр `ProcessorNameString`, WMI `Win32_Processor.Name`, SMBIOS тип 4. Расхождение → указываем, какой уровень врёт.
- **Офлайн-база SKU:** family/model/stepping + кэш + ядра → настоящее имя модели. Имя из отчётов не совпадает с вычисленным по CPUID → вердикт FAKE (случай Chuwi ловится именно так: L3 2×4 МБ ≠ 7430U).
- Микро-бенчмарк (1 поток + все потоки, ~3–5 с) и реальная частота (APERF/MPERF или TSC) против ожидаемого диапазона модели — **как улика, не как доказательство** (оговорка Кротова).
- Бит гипервизора установлен → предупреждение «возможна VM или скрытая подмена, рекомендуется чистая загрузка».

**RAM:**
- `GlobalMemoryStatusEx` (реально) против `GetPhysicallyInstalledSystemMemory` (SMBIOS) против SMBIOS тип 17 (модули: объём/частота/производитель/парт-номер) против WMI.
- «Установлено 48 / доступно 8» → классическая подделка, вердикт FAKE.
- Тест заполнением: выделить бо́льшую часть реальной памяти, записать позиционно-зависимые паттерны, прочитать, сверить — ловит несуществующую/сбойную память.
- Опционально (с PawnIO): чтение SPD, пропускная способность памяти против ожидаемой для заявленного типа/канальности.

**Диск:**
- Паспорт: `IOCTL_STORAGE_QUERY_PROPERTY` (модель, прошивка, **тип шины**: NVMe/SATA/USB/eMMC/SD), ATA IDENTIFY / NVMe Identify (реальный LBA-объём, серийник), SMART (часы наработки, переназначенные секторы, износ), скорость линка PCIe.
- Красные флаги: «NVMe SSD 2 ТБ», а шина eMMC/SD/USB2; модель «Samsung 990 Pro», а IDENTIFY отдаёт безымянный «SSD 2TB»; 0 часов наработки у «нового» диска с подозрительным SMART.
- **Тест истины по объёму** (решающий):
  - *Быстрый probe* (алгоритм ValiDrive/FlashTester): ~1000 точек по степенной сетке во всём заявленном диапазоне, 4 КБ блоки со случайной меткой, запись по возрастанию и убыванию, чтение-сверка. Wrap-around попадает в соседнюю точку → реальный объём вычисляется за минуты.
  - *Полный тест* (h2testw/f3): заполнить и проверить всё свободное место (или весь raw-диск), seeded-данные, раннее прерывание при первом алиасе.
  - *Скорость:* последовательная запись/чтение + случайные 4K; «2 ТБ NVMe» на 40 МБ/с → класс eMMC/SD; просадка после SLC-кэша → дешёвый QLC.
- **Безопасность:** системный диск — только чтение и файловый режим с предупреждением (на фейковом диске запись в свободное место может завернуться на существующие файлы!); raw-запись — только несистемные диски, с явным согласием и предложением бэкапа.

**GPU:**
- PCI VEN/DEV/SUBSYS против имени DXGI/драйвера против базы GPU; реальный feature level DirectX, объём VRAM.
- Device ID старого чипа при имени нового → вердикт [FAKE] (как GPU-Z).
- Опционально: короткий рендер/вычислительный тест против ожидаемого класса.

**Экран и батарея (вторично):**
- EDID → настоящая модель панели, разрешение, диагональ против заявленных «16″ 2.5K 165 Гц».
- Батарея: design capacity против full charge capacity (`IOCTL_BATTERY_QUERY_INFORMATION`) → фейковые «99 Вт·ч» или убитая батарея.

### 5.3. Вердикты и отчёт

- По каждому компоненту: **OK / ПОДОЗРИТЕЛЬНО / ПОДДЕЛКА** + что именно не сошлось.
- Общий «паспорт»: таблица «заявлено (из отчётов ОС) / реально (из железа и тестов)».
- **Evidence-отчёт** (HTML/JSON, опционально PDF): сырые данные, хэши, время, версия программы — пригодно для спора на маркетплейсе и возврата денег (идея evidence-листа взята у FlashTester).
- Отчёт локальный, ничего никуда не отправляется.

### 5.4. Режимы работы

| Режим | Когда | Права | Длительность | Что делает |
|---|---|---|---|---|
| **Быстрый** | при запуске Windows / по кнопке | обычные (база), админ для части IOCTL | ~1 мин | Идентификация, сверка источников, быстрый probe диска, микро-бенч CPU |
| **Глубокий** | по требованию | админ | минуты–часы | Полный тест диска, заполнение RAM, SPD, расширенные бенчмарки |
| **Внешний** (позже) | решающая проверка | загрузка с флешки | — | Чистая WinPE/Linux-среда: исключает модифицированную Windows и гипервизор-подмену |

### 5.5. Стек и архитектура (варианты)

- **A (рекомендуется): C# / .NET 8+ + WPF/WinUI + LibreHardwareMonitorLib + PawnIO (opt-in).** Готовые CPUID/MSR/SMART/SPD из LHM, storage-IOCTL через P/Invoke, свой probe-движок или интеграция FlashTester (MIT совместим). Пример живой связки — cc-spec-checker. Single-file publish, portable exe.
- **B: C++ (MSVC) + Qt/Win32.** Максимальный контроль, без рантайма; дольше делать GUI.
- **C: Rust + egui.** Один статический exe, кроссплатформенность; можно напрямую заимствовать MIT-код FlashTester (probe, вердикты, отчёты).
- **D: Python (py-cpuinfo + PyHardwareMonitor).** Только для быстрого прототипа проверки гипотез; для продукта неудобны упаковка и права.

**Важно:** базовый MVP **не требует своего драйвера**: CPUID — user-mode инструкция; диски — штатные IOCTL (нужен админ, но не драйвер); память — API. Драйвер (подписанный PawnIO) нужен только для MSR/SPD/температур — делать опциональным, как в cc-spec-checker. WinRing0 не использовать (заблокирован списком уязвимых драйверов Windows).

### 5.6. Данные

- Офлайн-база CPU/GPU SKU: family/model/stepping → имя, ядра, кэш, частоты, ориентировочная производительность. Источники для наполнения: базы [TechPowerUp CPU](https://www.techpowerup.com/cpu-specs/)/[GPU](https://www.techpowerup.com/gpu-specs/), WikiChip, дампы instlatx64; собственные измерения.
- База «ожидаемых» скоростей дисков по классам (NVMe/SATA/eMMC/SD) — для sanity-проверок.
- Обновление базы — отдельным файлом, программа работает офлайн.

### 5.7. Риски и ограничения (честно)

1. **Гипервизор/руткит** может подменить даже CPUID → бит гипервизора + рекомендация чистой загрузки; режим «Внешний» закрывает полностью.
2. **Бенчмарки не доказательство** (Кротов): широкие допуски, только как улика в совокупности.
3. **Ложные срабатывания:** OEM-ребренды (AMD сама продаёт старые кристаллы под новыми именами), инженерные образцы, легитимные апгрейды → база должна опираться на family/model/stepping, а не на маркетинговое имя; вердикт «ПОДОЗРИТЕЛЬНО» вместо «ПОДДЕЛКА» при неполных данных.
4. **Разрушающие тесты:** только с согласием, с защитой системного диска и бэкапом; файловый режим на фейковом диске опасен для существующих файлов (wrap-around) — предупреждать.
5. **Антивирусы:** программы с raw-доступом к диску и MSR могут эвристически ругаться; подписанный PawnIO и отсутствие WinRing0 снижают риск; не просить отключать антивирус.
6. **Права администратора** для IOCTL/SPD — деградировать gracefully без них.
7. **Троттлинг/сон** ноутбука во время тестов — удерживать систему awake, учитывать тепловые ограничения в бенчмарках.

### 5.8. План MVP (этапы, без оценки сроков)

1. **PoC:** консольный сборщик (C# или Python): CPUID-идентичность + сверка реестр/WMI/SMBIOS + паспорт диска (IDENTIFY/шина/SMART) + сверка памяти API → JSON/HTML «заявлено/реально». Прогнать на своих машинах.
2. **Движок диска:** быстрый grid-probe + полный тест, seeded-данные, wrap-детект, защита системного диска (или интеграция FlashTester CLI).
3. **База SKU + бенчмарк-sanity для CPU; проверка GPU; тест заполнением RAM.**
4. **GUI + автозапуск + evidence-отчёт + RU/EN.**
5. **Внешний режим (WinPE/Linux-флешка)** — решающая проверка против модифицированной Windows.

Что можно заимствовать легально: **FlashTester (MIT)** — алгоритм probe, вердикты, evidence; **VMAware (MIT)** — проверки гипервизора; **cc-spec-checker (MIT)** — пример LHM+PawnIO; **LibreHardwareMonitor (MPL-2.0)** — библиотека. FindTheLaptop — только идеи (код закрыт ARR).

---

## 6. Что делать прямо сейчас, без своей программы

Быстрая проверка купленного ноутбука (всё бесплатно, portable):

1. **CPU-Z 2.19+** — настоящее имя CPU, кэш, ядра; сверить с заявленным.
2. **GPU-Z** — нет ли пометки [FAKE], реальный чип и VRAM.
3. **CrystalDiskInfo** — паспорт диска, SMART, тип шины, часы наработки.
4. **FlashTester** (быстрый probe / полный тест) или **ValiDrive** (для USB) — реальный объём накопителя.
5. **HWiNFO** — общий обзор; сверить «Установленная память» в Параметрах с реальной в диспетчере задач.
6. Решающий тест при подозрении на модифицированную Windows: **загрузка с чистой флешки** (WinPE/Linux) и повтор проверок; при возможности — осмотр маркировки чипов.

---

## 7. Источники

Скандал и механизмы:
- https://habr.com/ru/articles/1012362/ (Chuwi/Ninkear, CPU-Z 2.19, кэш L3)
- https://www.techpowerup.com/347336/chinese-laptop-maker-chuwi-advertised-amd-ryzen-5-7430u-soc-but-shipped-the-older-ryzen-5-5500u
- https://www.notebookcheck.net/Another-laptop-brand-affected-by-CPU-fraud-Manufacturer-promises-clarification.1256384.0.html
- https://www.computerbase.de/news/apps/nach-update-cpu-z-2-19-meldet-fake-7430u-jetzt-als-ryzen-5-5500u.96560/
- https://www.igorslab.de/en/chuwi-is-recalling-defective-ryzen-components-corebook-x-and-corebook-plus-models-can-be-returned-until-the-end-of-may/
- https://videocardz.com/newz/chuwi-fake-ryzen-5-7430u-case-widens-distributor-offers-full-refunds-cpu-z-updated
- https://www.rbc.ru/rbcfreenews/6b0ef6663266fe99d09fe03c (Кротов: проверки и оговорка про бенчмарки)
- https://github.com/InvoxiPlayGames/amd-brand-string-edit (ProcNameString MSR)
- https://github.com/Acrozi/SmbiosChanger (UEFI SMBIOS changer)
- https://deepwiki.com/FiYHer/EASY-HWID-SPOOFER/4.4-smbios-spoofing (kernel SMBIOS spoof)
- https://www.techpowerup.com/forums/threads/spoofer-modified-smbios-bios-%E2%80%93-need-help-restoring-original-motherboard-info-tuf-gaming-b550-plus-wifi-ii.335656/
- https://learn.microsoft.com/en-us/windows/win32/api/sysinfoapi/nf-sysinfoapi-getphysicallyinstalledsystemmemory
- https://www.reddit.com/r/techsupport/comments/1wwqq2o/only_585_gb_of_my_12_gb_ram_is_usable_61_gb/
- https://www.youtube.com/watch?v=MTniCM1xILo (подмена имени CPU через реестр)

Диски и тесты:
- https://www.grc.com/validrive.htm
- https://www.tomshardware.com/news/new-freeware-detects-fake-usb-drives-with-inflated-capacity
- https://github.com/Dissimilis/FlashTester
- https://github.com/AltraMayor/f3
- https://github.com/c0xc/CapacityTester
- https://www.howtogeek.com/how-to-spot-a-fake-ssd-before-it-corrupts-your-data/
- https://www.stellarinfo.com/article/how-to-spot-a-fake-ssd.php
- https://graphicscardhub.com/fake-ssd-detection/

GPU:
- https://www.techpowerup.com/248487/techpowerup-gpu-z-v2-12-0-released
- https://www.nvidia.com/en-us/geforce/forums/game-ready-drivers/13/284398/gpu-z-released-with-fake-card-detection/
- https://windowsforum.com/news/gpu-z-2-72-0-adds-rtx-spark-and-4090-ti-es-detection-improves-gpu-sensors.453500/

Инструменты-фундамент и аналоги:
- https://github.com/rashid-ahmad199/FindTheLaptop (+ docs/HOW_IT_WORKS.md)
- https://github.com/musetermind/cc-spec-checker
- https://gist.github.com/mckabue/e8c05a13bdadfdf654bb279fb9b37d55
- https://github.com/LibreHardwareMonitor/LibreHardwareMonitor
- https://github.com/workhorsy/py-cpuinfo
- https://github.com/hiyohiyo/CrystalDiskInfo
- https://github.com/NotRequiem/VMAware
- https://github.com/namazso/PawnIO (+ PawnIO.Modules)
- https://github.com/zhihuiyuze/OpenHuizeBox (+ docs/DETECTOR_COVERAGE.md)
- https://www.cpuid.com/softwares/cpu-z.html
