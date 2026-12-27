# Входной контракт

Единственная точка входа библиотеки:

```csharp
CityMap map = new CityMapGenerator.CityMapGenerator().Generate(MapGenerationSettings settings);
```

`Generate` сначала вызывает `settings.Validate()` — при нарушении диапазонов
бросает `ArgumentOutOfRangeException`, карта не строится. Все подсекции настроек
(`Terrain`, `Hydrology`, `City`, `Buildings`, `Landscape`) создаются конструктором
со значениями по умолчанию — минимальный валидный вызов: `new MapGenerationSettings()`.

## MapGenerationSettings

| Поле | По умолчанию | Допустимый диапазон |
|---|---|---|
| `Seed` | 20261221 | любой int |
| `WidthMeters` | 6000 | 1000 … 100 000 |
| `HeightMeters` | 4200 | 1000 … 100 000 |
| `Population` | 25 000 | 100 … 20 000 000 (калибровочная цель для оценки жителей, см. OUTPUT.md) |

## TerrainSettings

| Поле | По умолчанию | Диапазон |
|---|---|---|
| `GridSpacingMeters` | 35 | 5 … 500 |
| `BaseElevationMeters` | 145 | — |
| `HeightAmplitudeMeters` | 105 | ≥ 0 |
| `NoiseScaleMeters` | 1800 | > 0 |
| `Roughness` | 0.55 | — |
| `DomainWarpStrengthMeters` | 240 | — |
| `HillExponent` | 1.35 | — |
| `Octaves` | 6 | — |

## HydrologySettings

| Поле | По умолчанию | Диапазон |
|---|---|---|
| `RiverCount` | 1 | 0 … 12 |
| `LakeCount` | 1 | 0 … 40 |
| `RiverWidthMeters` | 32 | — |
| `RiverDepthMeters` | 3.5 | — |
| `LakeMinRadiusMeters` | 90 | — |
| `LakeMaxRadiusMeters` | 230 | — |
| `LakeDepthMeters` | 5 | — |

## CitySettings

| Поле | По умолчанию | Диапазон / примечание |
|---|---|---|
| `CenterX`, `CenterY` | 0.5, 0.52 | нормированные 0…1 (внутри клампятся 0.05…0.95) |
| `UrbanRadiusMeters` | 0 (авто) | > 0 — явный радиус; иначе `clamp(550 + √Population·6.5, 650, min(W,H)·0.44)` |
| `CenterEllipticity` | 0.82 | < 1 — город вытянут по Y |
| `Layout` | `Mixed` | любой `UrbanLayoutKind`; `Mixed` = авто-набор из 5 районов |
| `Districts` | пусто | заданные вручную районы (если не пусто и Layout = Mixed) |
| `RoadDensity` | 0.72 | 0.05 … 1 |
| `BuildingDensity` | 0.76 | 0 … 1 |
| `ArterialRoadCount` | 4 | 2 … 16 |
| `RingRoadCount` | 1 | 0 … 5 |
| `ArterialWidthMeters` / `CollectorWidthMeters` / `LocalRoadWidthMeters` | 18 / 12 / 7 | — |
| `SidewalkWidthMeters` | 2.2 | — |
| `MaxBuildingSlope` | 0.16 | — |
| `GenerateSidewalks` / `GenerateTrafficLights` / `GenerateGradeSeparatedCrossings` / `GenerateInterchanges` / `GenerateCentralSquare` / `GenerateWaterfronts` | true | выключатели этапов |
| `CentralRoundaboutRadiusMeters` | 64 | ≤ 250, ≥ `CentralSquareRadiusMeters` + 12 |
| `CentralSquareRadiusMeters` | 38 | ≥ 12 |
| `WaterfrontWidthMeters` / `WaterfrontSetbackMeters` / `WaterAccessSpacingMeters` | 12 / 4 / 260 | 4…40 / 1…30 / 80…1000 |
| `InterchangeProbability` | 0.60 | 0 … 1 |
| `MinimumMajorIntersectionAngleDegrees` | 55 | 20 … 85 |
| `InterchangeClearanceMeters` | 6.5 | ≥ 4 |
| `ShorelineSetbackMeters` | 28 | — |

### UrbanLayoutKind

`RadialRing`, `OrthogonalGrid`, `DiagonalGrid`, `Organic`, `CurvilinearSuburb`,
`Linear`, `Mixed`. Для единого города (Layout ≠ Mixed) создаётся один район.
При `Mixed` без заданных `Districts` авто-шаблон ставит 5 районов: RadialRing в
центре, DiagonalGrid СЗ, OrthogonalGrid СВ, Organic ЮЗ, CurvilinearSuburb ЮЗ-ЮВ.

### DistrictSettings (ручные районы)

| Поле | По умолчанию | Ограничение |
|---|---|---|
| `Layout` | OrthogonalGrid | конкретный, не `Mixed` |
| `CenterX`, `CenterY` | 0.5, 0.5 | нормированные 0…1 |
| `RadiusX`, `RadiusY` | 0.65 | > 0, ≤ 3 (в единицах городского радиуса) |
| `RotationDegrees` | 0 | любое конечное |
| `RoadSpacingMeters` | 0 (авто) | 0 или 40 … 1000 |
| `DevelopmentDensity` | 1 | 0 … 2 |

## BuildingSettings

`AverageFloors` 4.2 · `MaxFloors` 16 (1…200) · `FloorHeightMeters` 3.1 ·
`MinFrontageMeters` 12 · `MaxFrontageMeters` 42 · `MinDepthMeters` 10 ·
`MaxDepthMeters` 28 · `SetbackMeters` 5 · `DowntownRadiusMeters` 550 ·
`IrregularFootprintProbability` 0.14.

## LandscapeSettings

`ParkCount` 7 · `ForestCoverage` 0.32 (0…1) · `StreetTreeSpacingMeters` 34 ·
`StreetLightSpacingMeters` 48 · `GenerateStreetFurniture` true.

## CLI-флаги демо (samples/CityMapGenerator.Demo)

```
--output <dir>        каталог результатов (по умолчанию output/small-city)
--seed <int>
--population <int>
--rivers <int>        RiverCount
--lakes <int>         LakeCount
--width <m>           WidthMeters
--height <m>          HeightMeters
--relief <m>          Terrain.HeightAmplitudeMeters
--road-density <0..1> City.RoadDensity
--layout <kind>       UrbanLayoutKind (case-insensitive)
--floors <double>     Buildings.AverageFloors
```

Неизвестный флаг → `ArgumentException`. После генерации демо печатает сводку
(число дорог, кварталов, зданий, жителей, время генерации).
