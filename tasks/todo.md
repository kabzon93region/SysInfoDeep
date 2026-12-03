# Tasks (черновик) — SysInfoDeep

Статус: **ЧЕРНОВИК, ждёт утверждения SPEC.** Не выполнять до утверждения.
Ссылки на требования: [../docs/SPEC.md](../docs/SPEC.md).

## M0 — каркас и идентификация
- [ ] T001 [P] [US1]: Каркас .NET 8 (Core/Cli/Storage), single-file self-contained win-x64 — FR-001, SC-004
  - Acceptance: exe собирается и запускается на чистой VM без .NET/сети
  - Verify: dotnet publish + запуск на VM
  - Files: src/*, *.sln
- [ ] T002 [P] [US1]: Bundled FlashTester v0.4.1 + SHA256 + вызов info --json — FR-009
  - Acceptance: third_party/FlashTester/flashtester.exe, LICENSE, SHA256SUMS; info парсится
  - Verify: flashtester info --json на своей машине
  - Files: third_party/FlashTester/*, src/SysInfoDeep.Storage/*
- [ ] T003 [P] [US1]: CPUID через LHM (идентичность, кэш, ядра, гипервизор) — FR-003, FR-006
  - Acceptance: структура CpuIdentity заполнена из CPUID
  - Verify: unit + сверка с CPU-Z на своей машине
  - Files: src/SysInfoDeep.Core/Cpu/*
- [ ] T004 [US1]: Имя CPU из 4 уровней + матрица расхождений — FR-004
  - Acceptance: расхождение реестр/SMBIOS/CPUID отмечено
  - Verify: unit с внедрённым расхождением
  - Files: src/SysInfoDeep.Core/Cpu/*
- [ ] T005 [P] [US1]: RAM API-сверка (available/installed/SMBIOS17) — FR-007
  - Acceptance: «installed>available» сверх допуска flagged
  - Verify: unit + реальная машина
  - Files: src/SysInfoDeep.Core/Ram/*
- [ ] T006 [P] [US1]: Диск IOCTL-паспорт + IDENTIFY/NVMe + SMART — FR-009, FR-010
  - Acceptance: модель/шина/объём/SMART собраны; красные флаги
  - Verify: реальная машина + CrystalDiskInfo сверка
  - Files: src/SysInfoDeep.Storage/*
- [ ] T007 [US1,US2]: verdict-report v0 + HTML/JSON паспорт — FR-016, FR-017, SC-006
  - Acceptance: отчёт с таблицей заявлено/реально, хэш, время, версия
  - Verify: открыть HTML, проверить JSON
  - Files: src/SysInfoDeep.Core/Report/*

## M1 — детект подделок
- [ ] T008 [P] [US1]: sku-data seed (CPU/GPU) — FR-005, FR-015
  - Acceptance: JSON family/model/stepping→имя/ядра/кэш для частых моделей
  - Verify: unit-матчинг
  - Files: data/sku/*
- [ ] T009 [US1]: CPU-вердикт FAKE по базе+эвристикам — FR-005, SC-002, EC-002, EC-005
  - Acceptance: AMD brand-spoof сценарий → FAKE, реальная модель
  - Verify: unit-тест сценария Chuwi
  - Files: src/SysInfoDeep.Core/Cpu/*
- [ ] T010 [US1]: Storage probe объёма через FlashTester — FR-011, SC-001
  - Acceptance: фейковый VHD 2ТБ→64ГБ, probe даёт реальный ±10% ≤5мин
  - Verify: VHD-тест
  - Files: src/SysInfoDeep.Storage/*
- [ ] T011 [P] [US1]: GPU-вердикт (PCI vs DXGI vs feature level vs VRAM) — FR-015
  - Acceptance: расхождение ID/имени → FAKE
  - Verify: unit + реальная машина
  - Files: src/SysInfoDeep.Core/Gpu/*
- [ ] T012 [US2]: Batch-режим + идентификатор машины — FR-018
  - Acceptance: отчёт на машину, папка экспорта
  - Verify: прогон на 2+ машинах/VM
  - Files: src/SysInfoDeep.Cli/*
- [ ] T013 [US3]: Защита системного диска (никаких raw-записей) — FR-012, SC-005
  - Acceptance: system-disk VHD не пишется raw
  - Verify: тест безопасности
  - Files: src/SysInfoDeep.Storage/*

## M2 — обкатка на партии
- [ ] T014 [US2]: Прогон на первой партии, сбор отчётов — SC-007
- [ ] T015 [US1]: Деградация без админ-прав — FR-019, EC-003
- [ ] T016 [US2]: Quick-start инструкция для проверяющего
- [ ] T017 [US1]: Финальная portable-сборка + проверка на чистой машине — SC-003, SC-004

## M3+ (после дедлайна, не в MVP)
- [ ] T018 [US4]: WPF GUI — FR-021
- [ ] T019 [US3]: Deep-тесты (поверхность диска, заполнение RAM) — FR-008, FR-013
- [ ] T020: PawnIO opt-in (MSR/SPD/температуры) — FR-020
- [ ] T021 [US4]: Rust-ядро + Linux live-USB — FR-022
