# Tasks — SysInfoDeep (по утверждённому плану)

Авторитетный план: [../docs/PLAN.md](../docs/PLAN.md). Требования: [../docs/SPEC.md](../docs/SPEC.md).
Исполнение: M0 → M1 → M2; M3/M4 не начинать до отдельного указания.

**Статус 2026-12-03:** M0 выполнен и проверен на текущей машине (портативный exe 38,4 МБ, 63 unit-теста, отчёты `.md`/`.txt`, портативный запуск и fallback папок); аудит M0 — правки по замечаниям F-01…F-05 внесены, идёт повторная проверка. M1 реализован частично (seed SKU, вердикты CPU/GPU, guard, batch, probe); проверки SC-001/SC-002/SC-005 на VHD и QEMU — в работе.

## M0 — каркас + идентификация + отчёт (день 1)
- [x] T001 [P] [US1]: Каркас .NET 8 (Core/Cli/Storage), single-file self-contained win-x64, встроенные FlashTester+SKU — FR-001, SC-004
  - Сделано: `SysInfoDeep.sln`, 4 проекта, `tools/build-release.ps1` → один файл `artifacts/win-x64/SysInfoDeep.exe` (38,4 МБ, self-contained).
- [x] T002 [P] [US1]: Bundled FlashTester v0.4.1 + SHA256 + info/probe --json — FR-009, FR-011
  - Сделано: `third_party/FlashTester/` (exe + LICENSE + SHA256SUMS + VENDOR.json), хэш сверен; извлечение во `%TEMP%` с проверкой хэша; `list --json` проверен на 6 дисках.
- [x] T003 [P] [US1]: CPUID-идентичность, кэш, ядра, гипервизор — FR-003, FR-006
  - Сделано: user-mode CPUID без драйвера (`X86Base.CpuId`), leaf 0/1/4/7/0x8000000x/0x40000000; проверено на Ryzen 7 5700X (family 19h, model 21h, L3 32 МБ, гипервизор Microsoft Hv).
- [x] T004 [US1]: Имя CPU из 4 уровней + матрица расхождений — FR-004
  - Сделано: CPUID/реестр/WMI/SMBIOS, сравнение по модель-токенам, unit-тесты на подменённое имя.
- [x] T005 [P] [US1]: RAM API-сверка (available/installed/SMBIOS17) — FR-007
  - Сделано: `GlobalMemoryStatusEx` + `GetPhysicallyInstalledSystemMemory` + SMBIOS Type 17/WMI; проверено: 32 ГБ установлено, 31,9 ГБ доступно.
- [x] T006 [P] [US1]: Диск IOCTL-паспорт + IDENTIFY/NVMe + SMART — FR-009, FR-010
  - Сделано: IOCTL-паспорт и объём работают; NVMe Identify/ATA IDENTIFY/SMART реализованы best-effort; паспортные строки принимаются только как печатный ASCII (иначе отбрасываются с ограничением); на тестовой машине NVMe Identify отдаёт нули/мусор, ATA за RAID-контроллером — ограничения честно записаны в отчёт.
- [x] T007 [US1,US2]: verdict v0 + отчёт **.md/.txt** + **читаемый CLI** — FR-016, FR-017, FR-023, SC-006, SC-009
  - Сделано: вердикты OK/ПОДОЗРИТЕЛЬНО/ПОДДЕЛКА, сводка сверху, улики; `.md` + `.txt` всегда, SHA-256 снимка; `--help` на русском.
- [x] T008 [US1]: Portable-запуск, отчёт рядом с exe, read-only fallback — FR-001, FR-024, SC-008, EC-006
  - Сделано: запуск из отдельной папки, отчёты рядом с exe; fallback-цепочка проверена (недоступная папка → временная). Проверка на реальной флешке владельца и live Win10 — M2.

## M1 — детект подделок (день 2)
- [x] T009 [P] [US1]: sku-data seed (CPU/GPU) — FR-005, FR-015
  - Сделано: `data/sku/sku.json` (12 сигнатур CPU, 13 заявленных моделей, 10 GPU), встроен в exe, загрузка покрыта тестами.
- [x] T010 [US1]: CPU-вердикт FAKE по базе + эвристикам — FR-005, SC-002, EC-002, EC-005
  - Сделано: правила FAKE/SUSPICIOUS и unit-сценарии (i9 на Jasper Lake, подмена бренда AMD, гипервизор); EC-001 применяется к любому гипервизору, включая Microsoft Hv/VBS (вопрос владельцу о смягчении — открыт). Прогон SC-002 на VHD/симуляции — остаётся.
- [ ] T011 [US1]: Storage probe объёма через FlashTester — FR-011, SC-001
  - Реализовано: `--probe <номер> --i-understand-data-loss`, guard, таймаут, разбор JSON. Проверка «2 ТБ → 64 ГБ за ≤5 мин» на VHD/симуляции не выполнена.
- [x] T012 [P] [US1]: GPU-вердикт (PCI vs DXGI vs feature level vs VRAM) — FR-015
  - Сделано: DXGI + D3D11, сверка с базой, unit-тесты (GT 710 под именем RTX 4090), проверено на RTX 3060.
- [ ] T013 [US2]: Batch-режим + идентификатор машины — FR-018
  - Реализовано (`--batch-dir`, `index.csv`); прогон партии — M2 (нужны машины).
- [x] T014 [US3]: Защита системного диска (никаких raw-записей) — FR-012, SC-005
  - Сделано: guard + независимый отказ FlashTester, unit-тесты; write-IOCTL в коде отсутствуют; системный диск открывается только на чтение (SMART/ATA на нём — ограничение). Тест на system-disk VHD — M1.
- [ ] T015 [P] [US1]: QEMU Win10/11 VM — чистая машина без .NET/сети — SC-004, SC-008
  - Блокер: на машине разработки нет QEMU и образа Windows; нужен образ владельца.

## M2 — обкатка на партии (день 3, к 06 дек)
- [ ] T016 [US2]: Прогон на первой партии, сбор отчётов .md/.txt — SC-007
- [ ] T017 [US1]: Деградация без админ-прав — FR-019, EC-003
- [ ] T018 [US2]: Quick-start инструкция для проверяющего (запуск, чтение отчёта, приложение к спору)
- [ ] T019 [US1]: Финальная portable-сборка + проверка на чистой QEMU-VM и live-флешке — SC-003, SC-004, SC-008, SC-009

## M3+ (после дедлайна, не в MVP)
- [ ] T020 [US4]: WPF GUI — FR-021
- [ ] T021 [US3]: Deep-тесты (поверхность диска, заполнение RAM) — FR-008, FR-013
- [ ] T022: PawnIO opt-in (MSR/SPD/температуры) — FR-020
- [ ] T023 [US4]: Rust-ядро + Linux live-USB — FR-022
