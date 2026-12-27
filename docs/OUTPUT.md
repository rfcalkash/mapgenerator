# Выходной контракт

## Файлы

Демо-программа пишет в каталог `--output`:

- **`map.json`** — первичный, полная модель города. Сериализация:
  camelCase, enums строками (camelCase), `WriteIndented = true`,
  `DefaultIgnoreCondition = Never` (все поля присутствуют всегда).
  Раунд-трип `Save`/`Load` покрыт тестом `JSON round trip`.
- **`preview.svg`** — топовое превью шириной 1400 px, без зависимостей
  (`SvgMapExporter`). Порядок отрисовки: рельеф → сельхоз/луга → леса → парки →
  дворы → площади → вода → набережные → дороги (по уровням, от мостов к
  локальным) → тротуары → прочее. PNG-версии в `output/*/preview.png` —
  внешняя конвертация, кодом не создаются.

JSON строится прямой сериализацией `CityMap` (System.Text.Json), поэтому схема
файла = публичным свойствам классов из `src/CityMapGenerator/Models/MapModels.cs`
и `src/CityMapGenerator/MapGenerationSettings.cs`.

## Координаты и единицы

- Все плоские координаты — **метры**, X на восток, Y на север, начало отсчёта —
  **юго-западный угол** карты.
- Высоты — метры над уровнем моря (Z), профили элевации — `Point3` (x, y, z).
- Сетка рельефа `TerrainMesh`: row-major от SW-угла, `Vertices[row*Columns+col]`,
  ближайшая bilinear-интерполяция через `HeightAt`, уклон через `SlopeAt`.
- Уровни дорог (`Road.Level`): 0 — наземный, > 0 — надземные (эстакады, мосты).
- Время `GenerationTime` — реальное, остальное детерминировано (см. ARCHITECTURE.md).

## Корневой объект CityMap

| Коллекция | Элемент | Содержимое |
|---|---|---|
| `settings` | MapGenerationSettings | эхо входных настроек |
| `terrain` | TerrainMesh | columns, rows, width, height, spacingX/Y, vertices[] |
| `waterBodies` | WaterBody | реки (kind=river: centerline + levelProfile) и озёра (kind=lake: outline 48 точек) |
| `roadNodes` | RoadNode | id, position, level |
| `roads` | Road | граф: fromNodeId/toNodeId, класс, **кривая Безье** центральной линии (a,b,c,d), ширина, правила движения, уровень/структура (None, waterBridge, roadOverpass, tunnel), corridorId, districtId, roundaboutId, isRingRoad, elevationProfile |
| `districts` | District | layout, центр, радиусы, поворот, boundary (48 точек), плотность, roadSpacing |
| `cityBlocks` | CityBlock | boundary (фейс центральных линий), buildableBoundary (за проезжей частью, тротуарами и бордюрами), districtId, layout, courtyard? |
| `squares` / `roundabouts` | CitySquare / Roundabout | центральная площадь + одностороннее кольцо, связаны взаимными id |
| `waterfronts` | Waterfront | promenade, footprint, accesses (лестницы/пандусы/пирсы с элевациями) |
| `intersections` | Intersection | nodeId, тип (priority, roundabout, signalized, gradeSeparated), roadIds |
| `interchanges` | Interchange | kind (overpass, diamond, trumpet, directionalT), upper/lower road, ramps, clearance, угол |
| `sidewalks` | Sidewalk | roadId, side (±1), width, footprint |
| `trafficLights` / `pedestrianCrossings` | | светофоры на перекрёстках; переходы (ground/overpass/underpass) |
| `parcels` | Parcel | boundary, blockId, frontageRoadId, buildingId — 1:1 к зданиям |
| `buildings` | Building | footprint, floors, heightMeters, groundElevationMeters, usage (residential/mixedUse/commercial/civic/industrial), roof (flat/pitched/hiped), parcelId, frontageStart/End, setback |
| `landUseAreas` | LandUseArea | park, forest, meadow, agriculture, sports, courtyard, plaza + treeDensityPerHectare |
| `urbanObjects` | UrbanObject | tree, streetLight, bench, flowerBed, monument, fountain, busStop, playground, parkingLot, sportsGround, wasteBin (position, rotation, footprint) |
| `statistics` | GenerationStats | generationTime, urbanRadiusMeters, estimatedResidents, totalRoadLengthMeters |

## Соглашения о ссылках

- ID элементов = индексы в соответствующих списках (`map.Roads[id]` валидно) —
  тесты опираются на это.
- Двусторонние ссылки: `Parcel.BuildingId` ↔ `Building.ParcelId`,
  `CitySquare.RoundaboutId` ↔ `Roundabout.SquareId`.
- `Road.DistrictId = -1`, `RoundaboutId = -1` — «вне района/не в кольце».
- Площади в `landUseAreas` с kind=plaza ссылаются на `Boundary` площади.

## Статистика

- `EstimatedResidents = Σ footprint.area · floors · usageFactor / 72`,
  usageFactor: residential 1.0, mixedUse 0.55, civic 0.05, остальные 0.
  Тест требует попадания в `Population ±10%` для малых и больших городов.
- `TotalRoadLengthMeters` — сумма длин центральных линий (4 сэмпла на Безье).
