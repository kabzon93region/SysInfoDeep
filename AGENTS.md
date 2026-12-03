# SysInfoDeep — правила проекта

Проектные правила **дополняют** глобальные (`C:\Users\Admin\.dsh\AGENTS.md`, R0–R34) и имеют приоритет при конфликте. Коротко: ≤150 строк.

## 1. Что это за проект

- Назначение: честный паспорт железа ноутбука (заявлено/реально), детект подделок CPU/RAM/SSD/GPU.
- Стек: **C# / .NET 8** (MVP CLI + HTML/JSON), WPF позже; bundled FlashTester (Rust, MIT); LHM Lib (MPL-2.0); Rust+Linux в M4.
- Точка входа: `src/SysInfoDeep.Cli` (MVP).
- Уровень документации: STANDARD. Спека: `docs/SPEC.md` (утверждение до реализации).
- Дедлайн первой партии: 2026-12-06.

## 2. Команды (фиксируются и проверяются на M0 — пока не выдумывать)

| Действие | Команда |
|---|---|
| Установка зависимостей | уточнить на M0 (NuGet restore) |
| Сборка | план: `dotnet publish src/SysInfoDeep.Cli -c Release -r win-x64 --self-contained -p:PublishSingleFile=true` |
| Запуск | план: `SysInfoDeep.exe --quick --report out.html` |
| Тесты | план: `dotnet test` |
| Линт / формат | уточнить на M0 |

Команды выше — **план**, не проверены запуском. После M0 заменить на проверенные.

## 3. Структура

```
src/SysInfoDeep.Core/      идентификация, движок вердиктов, отчёт
src/SysInfoDeep.Cli/       MVP entry
src/SysInfoDeep.Storage/   интеграция FlashTester
src/SysInfoDeep.Gui/       WPF (M3)
data/sku/                  офлайн база моделей CPU/GPU
third_party/FlashTester/   bundled exe + LICENSE + SHA256SUMS
tests/                     xUnit
docs/                      research, spec, architecture, roadmap, reuse
tasks/                     plan.md, todo.md
```

- Что НЕ трогать: `third_party/` (вендорные бинарники/лицензии).
- Что не читать в контекст: `bin/`, `obj/`, `reports/`, `.vs/`.

## 4. Соглашения проекта

- Код/комментарии/идентификаторы — English; пользовательские строки и docs — Russian.
- Лицензия нашего кода — MIT; LHM-файлы остаются MPL-2.0; не линкуем GPL-3.0 (f3/CapacityTester) — только референс.
- **Отчёты с серийниками/ключами никогда не коммитим** (`reports/` в .gitignore).
- Защита системного диска: никаких raw-записей; разрушающие тесты только с согласия.
- Offline; ничего не загружаем; драйверы только opt-in.
- Коммиты/PR ссылаются на FR-###/SC-### из SPEC.
- Реализация не начинается до утверждения SPEC владельцем.

## 5. Отклонения от универсальных правил

Нет.

## 6. Особенности окружения

- .NET SDK на машине: 6/7/8/9/10/11 (8.0.422 — целевой).
- GitHub CLI авторизован: аккаунт `kabzon93region`, репо публичный `SysInfoDeep`.
- FlashTester v0.4.1 (`flashtester.exe`, ~10 МБ) — bundled из релиза, проверять SHA256.
- Не использовать: Docker, WSL, Ollama (запрет окружения). Linux-сборки — на отдельном ПК.
- PowerShell 5.1 (не 7): синтаксис и кодировки по глобальным правилам.
