# SysInfoDeep — правила проекта

Проектные правила **дополняют** глобальные (`C:\Users\Admin\.dsh\AGENTS.md`, R0–R34) и имеют приоритет при конфликте. Коротко: ≤150 строк.

## 1. Что это за проект

- Назначение: честный паспорт железа ноутбука (заявлено/реально), детект подделок CPU/RAM/SSD/GPU.
- Стек: **C# / .NET 8** (MVP **CLI** + отчёт **.md/.txt**), WPF позже; встроенный FlashTester (Rust, MIT); LHM Lib (MPL-2.0); Rust+Linux в M4.
- Точка входа: `src/SysInfoDeep.Cli` (MVP).
- Документация: STANDARD. Спека `docs/SPEC.md` (утверждена). **Авторитетный план: `docs/PLAN.md`.**
- Дедлайн первой партии: **2026-12-06**.

## 2. Команды (проверены на M0, 2026-12-03)

| Действие | Команда |
|---|---|
| Установка зависимостей | `dotnet restore SysInfoDeep.sln` (выполняется и при build/test) |
| Сборка портативного exe | `powershell -ExecutionPolicy Bypass -File tools\build-release.ps1` → `artifacts\win-x64\SysInfoDeep.exe` |
| Сборка напрямую | `dotnet publish src/SysInfoDeep.Cli -c Release -r win-x64 --self-contained -p:PublishSingleFile=true` |
| Запуск | `SysInfoDeep.exe` (быстрая проверка, отчёты `.md`/`.txt` рядом с exe) |
| Тесты | `dotnet test SysInfoDeep.sln` |
| Иконка | `python tools\make-icon.py` (рисует `assets/app.ico` + PNG; руками не редактировать) |
| Справочник CPU | `python tools\update-sku-cpu-details.py` (переносит `tools/data/cpu-details.json` в `data/sku/sku.json`; базу вручную не переформатировать) |
| Линт / формат | отдельного линтера нет; анализаторы .NET включены в `dotnet build` (предупреждения) |

PowerShell-скрипты запускать через `powershell.exe -ExecutionPolicy Bypass -File ...` (политика выполнения на машине блокирует прямой запуск). Скрипты в `tools/` — только ASCII и с логированием в `%TEMP%`.

## 3. Структура

```
src/SysInfoDeep.Core/      идентификация, движок вердиктов, отчёт (.md/.txt)
src/SysInfoDeep.Cli/       MVP entry (читаемый CLI)
src/SysInfoDeep.Storage/   интеграция FlashTester
src/SysInfoDeep.Gui/       WPF (M3)
data/sku/                  офлайн база моделей CPU/GPU
assets/                    иконка (app.ico, app-icon.png, app-preview.png) — только из скрипта
third_party/FlashTester/   bundled exe + LICENSE + SHA256SUMS
tests/                     xUnit
docs/                      research, spec, plan, architecture, roadmap, reuse, executor-prompt
tasks/                     plan.md, todo.md
```

- Что НЕ трогать: `third_party/` (вендорные бинарники/лицензии).
- Что не читать в контекст: `bin/`, `obj/`, `reports/`, `.vs/`.

## 4. Соглашения проекта

- Код/комментарии/идентификаторы — English; пользовательские строки и docs — Russian.
- **CLI понятен нетехническому пользователю** (FR-023): русский, сводка, вердикты словами, без hex-дампов в консоли.
- **Итоги всегда в .md и .txt** (FR-017); HTML/JSON опционально.
- **.txt — простой текст** (решение владельца 2026-12-03): без таблиц и выравнивания, без отступов; только абзацы и пункты, начинающиеся с `- `. Сырой JSON в конце сохраняет свои отступы.
- **Портативность** (FR-001/024): один self-contained exe, запуск с флешки/из живого Win10/из установленного Win10/11, без установки/.NET/сети.
- Лицензия нашего кода — MIT; LHM-файлы MPL-2.0; не линкуем GPL-3.0 (f3/CapacityTester) — референс.
- **Отчёты с серийниками/ключами никогда не коммитим** (`reports/` в .gitignore).
- Защита системного диска: никаких raw-записей; разрушающие тесты только с согласия.
- Offline; ничего не загружаем; драйверы только opt-in.
- Коммиты/PR ссылаются на FR/SC из SPEC.
- Реализация — по `docs/PLAN.md` (M0→M1→M2); M3/M4 не начинать до отдельного указания.

## 5. Отклонения от универсальных правил

Нет.

## 6. Особенности окружения

- .NET SDK на машине: 6/7/8/9/10/11 (8.0.422 — целевой).
- GitHub CLI авторизован: `kabzon93region`, репо публичный `SysInfoDeep`.
- FlashTester v0.4.1 (`flashtester.exe`, ~10 МБ) — bundled из релиза, проверять SHA256.
- **Тесты: текущая машина + QEMU (Win10/11) + live-флешка владельца. Только QEMU; Docker/WSL/Ollama запрещены.** Linux-сборки — на отдельном ПК.
- PowerShell 5.1 (не 7): синтаксис и кодировки по глобальным правилам.
