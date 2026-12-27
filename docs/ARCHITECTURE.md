# Архитектура

## Пайплайн генерации (порядок строгий!)

`CityMapGenerator.Generate(settings)` (`src/CityMapGenerator/CityMapGenerator.cs`):

1. `settings.Validate()`.
2. Из `settings.Seed` выводятся **независимые** `DeterministicRandom`:
   terrain, hydrology, road, park, building, landscape + два шума Перлина
   (terrainNoise, layoutNoise). Изменение одной подсистемы не сдвигает другие.
3. `TerrainGenerator` — сетка высот: доменный варпинг + фрактальный Перлин +
   ридж-шум, hillExponent деформирует амплитуду.
4. `HydrologyGenerator` — озёра (впадины, outline 48 точек) и реки (центральные
   линии с профилем уровней); вырезает котловины в рельефе, возвращает новый
   `TerrainMesh` + словари профилей рек.
5. `RoadNetworkGenerator` (534 строки, ядро) — оркестрирует:
   `DistrictPlanner` → `DistrictRoadGenerator` → `InternalRoadGenerator` →
   `RoadAlignment` → кольцевые коридоры, эстакады/туннели, `InterchangePlanner`,
   `CentralSquareGenerator`, блоки (`BlockGenerator`), перекрёстки, тротуары,
   светофоры, переходы. Результат — весь дорожно-районный слой карты.
6. `WaterfrontGenerator` — набережные вдоль каждого водоёма с доступами к воде.
7. `LandscapeGenerator.GenerateParks` — парки по layoutNoise.
8. Площади → `LandUseArea` kind=plaza (treeDensity 55/га).
9. `BuildingGenerator` — участки (1:1 к зданиям) внутри `BuildableBoundary`
   блоков, с отступами от дорог/тротуаров, фронтами на улицы.
10. `LandscapeGenerator.GenerateNaturalAreasAndFurniture` — леса, луга,
    дворы, городская мебель вдоль улиц и в парках.
11. `GenerationStats` (время, радиус, длина дорог, жители).

Этап 5 внутри себя опирается на `RoadSpatialIndex` (пространственный поиск
дорог) и `CityGeometry` (центр города, `UrbanRadius`, нормированные расстояния,
`Urbanity` = exp(-d²·1.6) — градиент от центра к окраине).

## Детерминизм

- Единственный источник случайности — `DeterministicRandom` (собственный, Core/),
  PerlinNoise — собственный (`Core/PerlinNoise.cs`), без `System.Random`.
- Один и тот же `Seed` → побайтово одинаковая карта (тест `Deterministic`,
  сравнивает вершины рельефа и контрольные точки всех Безье).
- `GenerationStats.GenerationTime` — единственное недетерминированное поле.
- Следствие: нельзя вводить `new Random()`, `Guid.NewGuid()`, `DateTime.Now`,
  `OrderBy` без компаратора над плавающими ключами и т.п. в коде генерации.

## Структура каталогов библиотеки

```
src/CityMapGenerator/
  CityMapGenerator.cs        точка входа и оркестрация
  MapGenerationSettings.cs   все настройки + Validate()
  Core/                      DeterministicRandom, PerlinNoise
  Geometry/                  Point2/Point3, Polygon2, CubicBezier, Geometry2D
  Generation/                16 генераторов (см. пайплайн)
  Models/                    MapModels.cs — все DTO карты
  Export/                    MapJsonExporter, SvgMapExporter
```

Тесты — один файл `tests/CityMapGenerator.Tests/Program.cs` (22 проверки,
каждая — отдельный сид/настройки; падение любой → exit 1).

## Геометрические примитивы

- `Point2` — x, y (метры); `Point3` — x, y, z.
- `CubicBezier` — центральные линии дорог; `Sample(n)`, `Evaluate(t)`,
  `Tangent(t)`, `ApproximateLength(n)`.
- `Polygon2` — замкнутые контуры (blocks, parcels, footprints, outlines);
  `Area()`, `Centroid()`, `Bounds()`; ориентация не гарантируется —
  использовать `Geometry2D.Contains` для попадания точек.
- `Geometry2D` — Contains, DistanceToPolyline/Segment, Rectangle, PolygonsOverlap,
  PolylineLength и пр.

## Вспомогательные инструменты

- `tools/check_building_road_clearance.py` — внешняя проверка (Python, только
  стандартная библиотека): загружает `output/mixed-city/map.json`, строит
  сетку 60 м и проверяет допустимые зазоры между зданиями и дорогами.
  Путь к JSON зашит константой `MAP_PATH` в начале файла.

## Сборка и запуск (фактические команды, проверены 2026-12-27)

```bash
DOTNET="/c/Program Files/dotnet/dotnet.exe"
# restore в среде агента сломан (см. README «Особенности окружения») — assets уже есть
"$DOTNET" build tests/CityMapGenerator.Tests/CityMapGenerator.Tests.csproj -c Release --no-restore
DOTNET_ROLL_FORWARD=LatestMajor "$DOTNET" tests/CityMapGenerator.Tests/bin/Release/net8.0/CityMapGenerator.Tests.dll
```

Готовые артефакты генерации (сид 20261221 и др.): `output/small-city`,
`output/mixed-city`, `output/improved-city` — каждый ~35–47 МБ map.json.
