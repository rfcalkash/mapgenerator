# MapGenerator — детерминированный генератор городских карт

Процедурный генератор городов в виде .NET-библиотеки: по сиду и настройкам строит
рельеф, гидрографию, дорожную сеть, районы, кварталы, здания, набережные, парки и
городскую мебель. Выдаёт полную модель города в JSON + SVG-превью сверху.
Без внешних зависимостей (NuGet-пакеты не используются), engine-independent.

Эталонный визуальный стиль — `reference/map-reference.png` (спутниковая карта
подмосковья: мягкий зелёный фон, белые дороги, голубая вода, сдержанные пятна застройки).

## Состав решения

| Проект | Тип | Назначение |
|---|---|---|
| `src/CityMapGenerator` | библиотека (net8.0) | весь генератор, публичный API: `CityMapGenerator`, `MapGenerationSettings`, экспортёры |
| `samples/CityMapGenerator.Demo` | консольное приложение | CLI-обёртка: парсит аргументы, генерирует, пишет `map.json` + `preview.svg` |
| `tests/CityMapGenerator.Tests` | консольное приложение | 22 самопроверки (см. ниже), exit code 0/1 |

## Быстрый старт

```bash
# генерация (из корня решения)
dotnet run --project samples/CityMapGenerator.Demo --configuration Release -- \
  --seed 20261221 --population 25000 --rivers 1 --lakes 1 \
  --output output/my-city

# тесты
dotnet run --project tests/CityMapGenerator.Tests --configuration Release
```

Демо пишет в `--output` (по умолчанию `output/small-city` относительно текущего
каталога): `map.json` (полная модель) и `preview.svg` (превью, первичный выход — JSON).
PNG-превью в `output/*/preview.png` получены конвертацией SVG внешним инструментом.

## Проверенное состояние (2026-12-27)

- Сборка `Release` — успешна, предупреждений нет.
- Тесты: **22/22 PASS** (сборка `--no-restore` + запуск с `DOTNET_ROLL_FORWARD=LatestMajor`).

## Особенности окружения (важно!)

- В системе установлен только .NET SDK **10.0.301** (`C:\Program Files\dotnet`),
  проект таргетирует **net8.0**, а runtime 8.x не установлен. Запуск собранных
  приложений требует `DOTNET_ROLL_FORWARD=LatestMajor` (проверено, тесты зелёные)
  либо установки .NET 8 runtime.
- NuGet- restore в окружении агента сломан машинно: падает с
  `Value cannot be null. (Parameter 'path1')` в `NuGetEnvironment.CalculateFolderPath`
  (NuGet не определяет `CommonApplicationData`). Обходные пути:
  - сборка/запуск с `--no-restore` — assets от 21.12.2026 лежат в `obj/`, пакеты в `.nuget/packages`;
  - либо выполнять restore в обычном терминале пользователя (вне оболочки агента).
- Restore изначально делался с `NUGET_PACKAGES=<корень>\.nuget\packages`
  (локальный кэш, в `.g.props` прописан путь с пробелом — это нормально).
- Git-репозитория нет; `bin/`/`obj/` лежат в рабочей копии.

## Документация

- [docs/INPUT.md](docs/INPUT.md) — входной контракт: настройки, диапазоны валидации, CLI-флаги.
- [docs/OUTPUT.md](docs/OUTPUT.md) — выходной контракт: схема map.json, SVG, статистика.
- [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md) — пайплайн генерации, модули, координаты, детерминизм.
- [docs/RULES.md](docs/RULES.md) — правила использования и внесения изменений.
