# SysInfoDeep

**Честный паспорт железа ноутбука: что заявлено в Windows против того, что реально.**
Выявление подделок CPU / RAM / SSD / GPU в дешёвых ноутбуках с маркетплейсов.

> Статус: **спецификация / план (реализация не начата).** MVP на C#/.NET 8 к 2026-12-06.
> Лицензия: MIT.

## Зачем

Дешёвые ноутбуки часто показывают в Windows «i9 / 48 ГБ / 2 ТБ SSD», а внутри — Celeron N95, 8 ГБ и 64 ГБ eMMC. Обманывают на уровне реестра, BIOS, имени процессора (AMD MSR) и прошивки контроллера диска. SysInfoDeep опрашивает железо напрямую, сверяет источники и проверяет поведением — и выдаёт вердикт с доказательствами для спора.

Подтверждённые случаи и механизмы: [docs/RESEARCH.md](docs/RESEARCH.md).

## Что можно переиспользовать

CPU-Z, GPU-Z, HWiNFO, AIDA64 — **закрытые**, исходников нет. Но их функции есть в открытом виде: LibreHardwareMonitor (C#, MPL-2.0), FlashTester (Rust, MIT), CrystalDiskInfo (C++, MIT), VMAware (C++, MIT). Из них + свой код собираем единый инструмент. Разбор лицензий: [docs/REUSE.md](docs/REUSE.md).

## Документы

- [docs/PLAN.md](docs/PLAN.md) — **актуализированный план исполнения** (авторитетный).
- [docs/SPEC.md](docs/SPEC.md) — **требования** (FR/SC/EC, capability map, границы).
- [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md) — **описание** (модули, иерархия доверия, интеграции).
- [docs/ROADMAP.md](docs/ROADMAP.md) — обзор вех (3-дневный MVP + M3/M4).
- [docs/EXECUTOR-PROMPT.md](docs/EXECUTOR-PROMPT.md) — промпт для ИИ-исполнителя плана.
- [docs/RESEARCH.md](docs/RESEARCH.md) — исследование (механизмы обмана, инструменты, источники).
- [docs/REUSE.md](docs/REUSE.md) — лицензии и переиспользование.
- [tasks/plan.md](tasks/plan.md), [tasks/todo.md](tasks/todo.md) — технический план и задачи (черновик).

## Стек (MVP)

C# / .NET 8 · CLI + HTML/JSON-отчёт · LibreHardwareMonitorLib · bundled FlashTester · WPF GUI позже · Rust + Linux в будущем.

## Быстрый старт (план, после M0)

```
SysInfoDeep.exe --quick --report passport.html
```

Portable self-contained exe, offline, без установки. Базовая проверка — без админ-прав; тесты диска — с админ и согласия.

---

# SysInfoDeep (EN)

**Honest hardware passport for laptops: claimed vs real.** Detects fake CPU / RAM / SSD / GPU specs in cheap marketplace laptops by querying hardware directly, cross-checking sources, and verifying with behavior tests — producing an evidence report for disputes.

Status: specification / plan (implementation not started). MVP in C#/.NET 8 by 2026-12-06. MIT license.

Closed tools (CPU-Z, GPU-Z, HWiNFO, AIDA64) have no source; we build from open components (LibreHardwareMonitor, FlashTester, CrystalDiskInfo, VMAware) plus our own code. See [docs/REUSE.md](docs/REUSE.md).
