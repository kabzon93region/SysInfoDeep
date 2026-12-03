# Tasks — SysInfoDeep (по утверждённому плану)

Авторитетный план: [../docs/PLAN.md](../docs/PLAN.md). Требования: [../docs/SPEC.md](../docs/SPEC.md).
Исполнение: M0 → M1 → M2; M3/M4 не начинать до отдельного указания.

## M0 — каркас + идентификация + отчёт (день 1)
- [ ] T001 [P] [US1]: Каркас .NET 8 (Core/Cli/Storage), single-file self-contained win-x64, встроенные FlashTester+SKU — FR-001, SC-004
  - Acceptance: exe собирается, запускается без .NET на цели
  - Verify: dotnet publish + запуск на текущей машине и с флешки/в живом Win10
  - Files: src/*, *.sln
- [ ] T002 [P] [US1]: Bundled FlashTester v0.4.1 + SHA256 + info/probe --json — FR-009, FR-011
  - Acceptance: third_party/FlashTester/, LICENSE, SHA256SUMS; JSON парсится
  - Verify: flashtester info --json
  - Files: third_party/FlashTester/*, src/SysInfoDeep.Storage/*
- [ ] T003 [P] [US1]: CPUID через LHM (идентичность, кэш, ядра, гипервизор) — FR-003, FR-006
  - Verify: unit + сверка с CPU-Z 2.19+
  - Files: src/SysInfoDeep.Core/Cpu/*
- [ ] T004 [US1]: Имя CPU из 4 уровней + матрица расхождений — FR-004
  - Verify: unit с внедрённым расхождением
  - Files: src/SysInfoDeep.Core/Cpu/*
- [ ] T005 [P] [US1]: RAM API-сверка (available/installed/SMBIOS17) — FR-007
  - Verify: unit + реальная машина
  - Files: src/SysInfoDeep.Core/Ram/*
- [ ] T006 [P] [US1]: Диск IOCTL-паспорт + IDENTIFY/NVMe + SMART — FR-009, FR-010
  - Verify: реальная машина + сверка с CrystalDiskInfo
  - Files: src/SysInfoDeep.Storage/*
- [ ] T007 [US1,US2]: verdict v0 + отчёт **.md/.txt** + **читаемый CLI** — FR-016, FR-017, FR-023, SC-006, SC-009
  - Acceptance: .md и .txt сохраняются всегда; CLI понятен (сводка, вердикты словами, без hex в консоли)
  - Verify: открыть .md/.txt; дать прочитать нетехническому человеку
  - Files: src/SysInfoDeep.Core/Report/*, src/SysInfoDeep.Cli/*
- [ ] T008 [US1]: Portable-запуск с флешки / live Win10 / установленный Win10/11; отчёт на флешку; read-only fallback — FR-001, FR-024, SC-008, EC-006
  - Verify: запуск с флешки владельца в живом Win10 + копия на рабочий стол
  - Files: src/SysInfoDeep.Cli/*, src/SysInfoDeep.Core/Report/*

## M1 — детект подделок (день 2)
- [ ] T009 [P] [US1]: sku-data seed (CPU/GPU) — FR-005, FR-015
  - Files: data/sku/*
- [ ] T010 [US1]: CPU-вердикт FAKE по базе+эвристикам — FR-005, SC-002, EC-002, EC-005
  - Verify: unit-сценарий Chuwi (L3 2×4 ≠ 7430U)
  - Files: src/SysInfoDeep.Core/Cpu/*
- [ ] T011 [US1]: Storage probe объёма через FlashTester — FR-011, SC-001
  - Verify: VHD/симулированный фейк 2ТБ→64ГБ, ±10% ≤5мин
  - Files: src/SysInfoDeep.Storage/*
- [ ] T012 [P] [US1]: GPU-вердикт (PCI vs DXGI vs feature level vs VRAM) — FR-015
  - Files: src/SysInfoDeep.Core/Gpu/*
- [ ] T013 [US2]: Batch-режим + идентификатор машины — FR-018
  - Files: src/SysInfoDeep.Cli/*
- [ ] T014 [US3]: Защита системного диска (никаких raw-записей) — FR-012, SC-005
  - Verify: тест на system-disk VHD
  - Files: src/SysInfoDeep.Storage/*
- [ ] T015 [P] [US1]: QEMU Win10/11 VM — чистая машина без .NET/сети — SC-004, SC-008
  - Verify: запуск exe в QEMU VM (только QEMU, не Docker/WSL)
  - Files: tests/*, docs/*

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
