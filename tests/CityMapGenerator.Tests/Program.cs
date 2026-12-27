using CityMapGenerator;
using CityMapGenerator.Export;
using CityMapGenerator.Geometry;
using CityMapGenerator.Models;

var tests = new (string Name, Action Body)[]
{
    ("Complete city and requested hydrology", CompleteCity),
    ("Deterministic for the same seed", Deterministic),
    ("Different seeds produce different terrain", DifferentSeeds),
    ("Road graph references are valid", RoadReferences),
    ("Buildings avoid water", BuildingsAvoidWater),
    ("JSON round trip", JsonRoundTrip),
    ("Settings validation", Validation),
    ("Major roads avoid lakes", MajorRoadsAvoidLakes),
    ("Ring corridors stay connected", RingCorridorsStayConnected),
    ("Interchanges separate traffic levels", InterchangesSeparateLevels),
    ("Water bridges cross rivers normally", WaterBridgesCrossRiversNormally),
    ("No acute at-grade major crossings", NoAcuteAtGradeMajorCrossings),
    ("Mixed districts use all automatic morphologies", MixedDistrictMorphologies),
    ("Every standalone layout generates a coherent district", StandaloneLayouts),
    ("Blocks, parcels and frontages are consistent", BlockParcelConsistency),
    ("Buildings respect road and sidewalk clearances", BuildingsRespectRoadCorridors),
    ("Diagonal blocks have chamfered corners", DiagonalBlockChamfers),
    ("Courtyards and service drives are generated", CourtyardsAndServiceDrives),
    ("Central square has a connected one-way roundabout", CentralSquareAndRoundabout),
    ("Waterfronts and water accesses are valid", WaterfrontsAndAccesses),
    ("Population calibration and skyline gradient", PopulationCalibrationAndSkyline),
    ("Bezier and polygon geometry", Geometry)
};

var failed = 0;
foreach (var test in tests)
{
    try
    {
        test.Body();
        Console.WriteLine($"PASS {test.Name}");
    }
    catch (Exception ex)
    {
        failed++;
        Console.WriteLine($"FAIL {test.Name}: {ex.Message}");
    }
}
Console.WriteLine($"{tests.Length - failed}/{tests.Length} tests passed");
return failed == 0 ? 0 : 1;

static MapGenerationSettings SmallSettings(int seed = 12345) => new()
{
    Seed = seed, WidthMeters = 4200, HeightMeters = 3200, Population = 12_000,
    Terrain = new TerrainSettings { GridSpacingMeters = 50, HeightAmplitudeMeters = 80 },
    Hydrology = new HydrologySettings { RiverCount = 1, LakeCount = 2 },
    City = new CitySettings { ArterialRoadCount = 4, RingRoadCount = 1 },
    Landscape = new LandscapeSettings { ParkCount = 4 }
};

static CityMap Generate(int seed = 12345) => new CityMapGenerator.CityMapGenerator().Generate(SmallSettings(seed));

static void CompleteCity()
{
    var map = Generate();
    Check(map.Terrain.Vertices.Length == map.Terrain.Columns * map.Terrain.Rows, "Terrain size");
    Check(map.Terrain.Vertices.All(v => double.IsFinite(v.Z)), "Finite terrain heights");
    Check(map.WaterBodies.Count(w => w.Kind == WaterKind.River) == 1, "One river");
    Check(map.WaterBodies.Count(w => w.Kind == WaterKind.Lake) == 2, "Two lakes");
    Check(map.Roads.Count > 50, "Roads generated");
    Check(map.Buildings.Count > 40, "Buildings generated");
    Check(map.Sidewalks.Count > 0, "Sidewalks generated");
    Check(map.PedestrianCrossings.Count > 0, "Crossings generated");
    Check(map.UrbanObjects.Count > 0, "Urban objects generated");
}

static void Deterministic()
{
    var a = Generate(777);
    var b = Generate(777);
    Check(a.Terrain.Vertices.Select(v => v.Z).SequenceEqual(b.Terrain.Vertices.Select(v => v.Z)), "Terrain sequence");
    Check(a.Roads.Count == b.Roads.Count && a.Buildings.Count == b.Buildings.Count, "Object counts");
    Check(a.Roads.Zip(b.Roads).All(pair => pair.First.Centerline.A == pair.Second.Centerline.A && pair.First.Centerline.D == pair.Second.Centerline.D), "Road sequence");
}

static void DifferentSeeds()
{
    var a = Generate(10);
    var b = Generate(11);
    Check(a.Terrain.Vertices.Select(v => v.Z).SequenceEqual(b.Terrain.Vertices.Select(v => v.Z)) == false, "Terrain must differ");
}

static void RoadReferences()
{
    var map = Generate();
    var nodes = map.RoadNodes.Select(n => n.Id).ToHashSet();
    var roads = map.Roads.Select(r => r.Id).ToHashSet();
    Check(map.Roads.All(r => nodes.Contains(r.FromNodeId) && nodes.Contains(r.ToNodeId)), "Road nodes");
    Check(map.Intersections.All(i => nodes.Contains(i.NodeId) && i.RoadIds.All(roads.Contains)), "Intersections");
    Check(map.Sidewalks.All(s => roads.Contains(s.RoadId)), "Sidewalks");
}

static void BuildingsAvoidWater()
{
    var map = Generate();
    foreach (var building in map.Buildings)
    foreach (var point in building.Footprint.Points)
    foreach (var water in map.WaterBodies)
    {
        if (water.Kind == WaterKind.Lake)
            Check(!Geometry2D.Contains(water.Outline!, point), $"Building {building.Id} in lake");
        else
            Check(Geometry2D.DistanceToPolyline(point, water.Centerline) > water.AverageWidthMeters * 0.5, $"Building {building.Id} in river");
    }
}

static void JsonRoundTrip()
{
    var map = Generate(999);
    var json = MapJsonExporter.ToJson(map, false);
    var restored = MapJsonExporter.LoadFromJson(json);
    Check(restored.Roads.Count == map.Roads.Count, "Road count after JSON");
    Check(restored.Buildings.Count == map.Buildings.Count, "Building count after JSON");
    Check(restored.Terrain.Vertices.Length == map.Terrain.Vertices.Length, "Terrain after JSON");
    Check(restored.Squares.Count == map.Squares.Count && restored.Roundabouts.Count == map.Roundabouts.Count, "Squares after JSON");
    Check(restored.Waterfronts.Count == map.Waterfronts.Count && restored.Waterfronts.Sum(w => w.Accesses.Count) == map.Waterfronts.Sum(w => w.Accesses.Count), "Waterfronts after JSON");
}

static void Validation()
{
    var settings = SmallSettings();
    settings.WidthMeters = 100;
    var threw = false;
    try { new CityMapGenerator.CityMapGenerator().Generate(settings); }
    catch (ArgumentOutOfRangeException) { threw = true; }
    Check(threw, "Invalid map size must throw");
}

static void MajorRoadsAvoidLakes()
{
    foreach (var seed in new[] { 12345, 777, 20261221 })
    {
        var map = Generate(seed);
        var lakes = map.WaterBodies.Where(w => w.Kind == WaterKind.Lake).ToArray();
        foreach (var road in map.Roads.Where(r => r.Class == RoadClass.Arterial || r.IsRingRoad))
        foreach (var point in road.Centerline.Sample(8))
        foreach (var lake in lakes)
            Check(!Geometry2D.Contains(lake.Outline!, point), $"Major road {road.Id} enters lake on seed {seed}");
    }
}

static void RingCorridorsStayConnected()
{
    var map = Generate();
    foreach (var group in map.Roads.Where(r => r.IsRingRoad && r.CorridorId.HasValue).GroupBy(r => r.CorridorId!.Value))
    {
        var roads = group.ToArray();
        Check(roads.Length > 20, "Ring geometry");
        var adjacency = roads.SelectMany(r => new[] { (From: r.FromNodeId, To: r.ToNodeId), (From: r.ToNodeId, To: r.FromNodeId) })
            .GroupBy(x => x.From).ToDictionary(g => g.Key, g => g.Select(x => x.To).ToArray());
        var visited = new HashSet<int>();
        var queue = new Queue<int>();
        queue.Enqueue(roads[0].FromNodeId);
        while (queue.Count > 0)
        {
            var node = queue.Dequeue();
            if (!visited.Add(node)) continue;
            if (!adjacency.TryGetValue(node, out var next)) continue;
            foreach (var other in next) queue.Enqueue(other);
        }
        var allNodes = roads.SelectMany(r => new[] { r.FromNodeId, r.ToNodeId }).ToHashSet();
        Check(allNodes.SetEquals(visited), $"Ring corridor {group.Key} is fragmented: {visited.Count}/{allNodes.Count} nodes reachable");
    }
}

static void InterchangesSeparateLevels()
{
    var map = Generate(20261221);
    Check(map.Interchanges.Count > 0, "Interchanges generated");
    foreach (var interchange in map.Interchanges)
    {
        var upper = map.Roads[interchange.UpperRoadId];
        var lower = map.Roads[interchange.LowerRoadId];
        Check(upper.Level > lower.Level, $"No level separation at interchange {interchange.Id}");
        Check(upper.ElevationProfile.Max(p => p.Z) - lower.ElevationProfile.Min(p => p.Z) >= 4, "Insufficient vertical clearance");
        Check(interchange.Kind != InterchangeKind.Diamond || interchange.RampRoadIds.Count >= 2, "Diamond ramps");
        foreach (var rampId in interchange.RampRoadIds)
            Check(map.Roads[rampId].Class == RoadClass.Ramp && map.Roads[rampId].TrafficRules.OneWay, "Ramp rules");
    }
}

static void WaterBridgesCrossRiversNormally()
{
    var map = Generate(20261221);
    var rivers = map.WaterBodies.Where(w => w.Kind == WaterKind.River).ToArray();
    var bridges = map.Roads.Where(r => r.Structure == RoadStructure.WaterBridge).ToArray();
    Check(bridges.Length > 0, "Water bridges generated");
    // Check central spans at every channel crossing; curved approach spans may legitimately differ.
    var centralSpans = bridges.Where(bridge => rivers.Any(river =>
        Geometry2D.DistanceToPolyline(bridge.Centerline.Evaluate(0.5), river.Centerline) < Math.Max(3, river.AverageWidthMeters * 0.2))).ToArray();
    Check(centralSpans.Length > 0, "Central bridge spans found");
    foreach (var bridge in centralSpans)
    {
        var point = bridge.Centerline.Evaluate(0.5);
        var river = rivers.OrderBy(r => Geometry2D.DistanceToPolyline(point, r.Centerline)).First();
        var best = double.PositiveInfinity;
        var riverTangent = new Point2(1, 0);
        for (var i = 1; i < river.Centerline.Count; i++)
        {
            var distance = Geometry2D.DistanceToSegment(point, river.Centerline[i - 1], river.Centerline[i], out _);
            if (distance >= best) continue;
            best = distance;
            riverTangent = (river.Centerline[i] - river.Centerline[i - 1]).Normalized();
        }
        var alignment = Math.Acos(Math.Clamp(Math.Abs(Point2.Dot(bridge.Centerline.Tangent(0.5), riverTangent)), 0, 1)) * 180 / Math.PI;
        Check(alignment >= 55, $"Skewed water bridge {bridge.Id}: {alignment:0.0} degrees to flow");
    }
}

static void NoAcuteAtGradeMajorCrossings()
{
    var map = Generate(20261221);
    var nodes = map.RoadNodes.ToDictionary(n => n.Id);
    foreach (var intersection in map.Intersections)
    {
        if (intersection.RoadIds.Any(id => map.Roads[id].Class == RoadClass.Ramp)) continue;
        var majors = intersection.RoadIds.Select(id => map.Roads[id]).Where(r => r.Class == RoadClass.Arterial || r.IsRingRoad).ToArray();
        for (var i = 0; i < majors.Length; i++)
        for (var j = i + 1; j < majors.Length; j++)
        {
            if (majors[i].CorridorId == majors[j].CorridorId) continue;
            var a = DirectionFromNode(majors[i], intersection.NodeId, nodes);
            var b = DirectionFromNode(majors[j], intersection.NodeId, nodes);
            var angle = Math.Acos(Math.Clamp(Math.Abs(Point2.Dot(a, b)), 0, 1)) * 180 / Math.PI;
            Check(angle >= 50, $"Acute at-grade major crossing {intersection.Id}: {angle:0.0} degrees");
        }
    }
}

static Point2 DirectionFromNode(Road road, int nodeId, IReadOnlyDictionary<int, RoadNode> nodes)
{
    var other = road.FromNodeId == nodeId ? road.ToNodeId : road.FromNodeId;
    return (nodes[other].Position - nodes[nodeId].Position).Normalized();
}

static void MixedDistrictMorphologies()
{
    var map = Generate(20261221);
    var expected = new[]
    {
        UrbanLayoutKind.RadialRing, UrbanLayoutKind.DiagonalGrid, UrbanLayoutKind.OrthogonalGrid,
        UrbanLayoutKind.Organic, UrbanLayoutKind.CurvilinearSuburb
    };
    Check(expected.All(kind => map.Districts.Any(d => d.Layout == kind)), "All five automatic district layouts");
    Check(map.CityBlocks.Count > 20, "Closed city blocks generated");
    Check(map.CityBlocks.Select(b => b.DistrictId).Distinct().Count() >= 4, "Blocks distributed across districts");
    Check(map.Roads.Where(r => r.DistrictId >= 0).Select(r => r.DistrictId).Distinct().Count() == 5, "Roads assigned to every district");
}

static void StandaloneLayouts()
{
    foreach (var layout in Enum.GetValues<UrbanLayoutKind>().Where(kind => kind != UrbanLayoutKind.Mixed))
    {
        var settings = SmallSettings(4200 + (int)layout);
        settings.WidthMeters = 2800;
        settings.HeightMeters = 2200;
        settings.Population = 4000;
        settings.Terrain.GridSpacingMeters = 70;
        settings.Hydrology.RiverCount = 0;
        settings.Hydrology.LakeCount = 0;
        settings.Landscape.ParkCount = 0;
        settings.Landscape.ForestCoverage = 0;
        settings.Landscape.GenerateStreetFurniture = false;
        settings.City.Layout = layout;
        settings.City.RingRoadCount = 0;
        var map = new CityMapGenerator.CityMapGenerator().Generate(settings);
        Check(map.Districts.Count == 1 && map.Districts[0].Layout == layout, $"District layout {layout}");
        Check(map.Roads.Any(r => r.DistrictId == 0), $"District roads {layout}");
        Check(map.CityBlocks.Count > 0 && map.Buildings.Count > 0, $"Blocks and buildings {layout}");
        Check(map.CityBlocks.All(b => b.Layout == layout), $"Block layout {layout}");
    }
}

static void BlockParcelConsistency()
{
    var map = Generate(20261221);
    var roadIds = map.Roads.Select(r => r.Id).ToHashSet();
    Check(map.Parcels.Count == map.Buildings.Count, "One parcel per generated building");
    foreach (var parcel in map.Parcels)
    {
        Check(parcel.BlockId >= 0 && parcel.BlockId < map.CityBlocks.Count, $"Parcel {parcel.Id} block reference");
        Check(parcel.BuildingId.HasValue && parcel.BuildingId.Value >= 0 && parcel.BuildingId.Value < map.Buildings.Count, $"Parcel {parcel.Id} building reference");
        Check(roadIds.Contains(parcel.FrontageRoadId), $"Parcel {parcel.Id} frontage road reference");
        var building = map.Buildings[parcel.BuildingId!.Value];
        Check(building.ParcelId == parcel.Id, $"Building {building.Id} reciprocal parcel reference");
        Check(building.FrontageStart.DistanceTo(building.FrontageEnd) >= 6, $"Building {building.Id} frontage length");
        Check(building.SetbackMeters > 0, $"Building {building.Id} setback");
        var buildable = map.CityBlocks[parcel.BlockId].BuildableBoundary;
        foreach (var point in parcel.Boundary.Points)
            Check(OnOrInside(buildable, point), $"Parcel {parcel.Id} outside buildable block");
        foreach (var point in building.Footprint.Points)
            Check(OnOrInside(parcel.Boundary, point), $"Building {building.Id} outside parcel");
    }
}

static void BuildingsRespectRoadCorridors()
{
    var map = Generate(20261221);
    foreach (var building in map.Buildings)
    {
        var bounds = building.Footprint.Bounds();
        foreach (var road in map.Roads.Where(r => r.Level == 0 && !r.IsBridge))
        {
            var sidewalk = map.Settings.City.GenerateSidewalks && road.Class is not RoadClass.Arterial and not RoadClass.Ramp
                ? 0.2 + map.Settings.City.SidewalkWidthMeters
                : 0;
            var required = road.WidthMeters * 0.5 + sidewalk;
            var line = road.Centerline.Sample(16);
            var lineBounds = new Polygon2(line).Bounds();
            if (!lineBounds.Intersects(bounds, required + 1)) continue;
            var distance = SegmentPolygonDistance(line, building.Footprint);
            Check(distance + 0.05 >= required,
                $"Building {building.Id} is only {distance:0.00} m from road {road.Id}; required {required:0.00} m");
        }
    }
}

static double SegmentPolygonDistance(IReadOnlyList<Point2> line, Polygon2 polygon)
{
    if (line.Any(point => Geometry2D.Contains(polygon, point))) return 0;
    var best = double.PositiveInfinity;
    for (var i = 1; i < line.Count; i++)
    for (var j = 0; j < polygon.Points.Count; j++)
        best = Math.Min(best, SegmentDistance(line[i - 1], line[i], polygon.Points[j], polygon.Points[(j + 1) % polygon.Points.Count]));
    return best;
}

static double SegmentDistance(Point2 a, Point2 b, Point2 c, Point2 d)
{
    var directionA = b - a;
    var directionB = d - c;
    var denominator = Point2.Cross(directionA, directionB);
    var delta = c - a;
    if (Math.Abs(denominator) > 1e-10)
    {
        var t = Point2.Cross(delta, directionB) / denominator;
        var u = Point2.Cross(delta, directionA) / denominator;
        if (t is >= 0 and <= 1 && u is >= 0 and <= 1) return 0;
    }
    return Math.Min(Math.Min(PointSegmentDistance(a, c, d), PointSegmentDistance(b, c, d)),
        Math.Min(PointSegmentDistance(c, a, b), PointSegmentDistance(d, a, b)));
}

static double PointSegmentDistance(Point2 point, Point2 a, Point2 b)
{
    var direction = b - a;
    var lengthSquared = direction.LengthSquared;
    var t = lengthSquared < 1e-12 ? 0 : Math.Clamp(Point2.Dot(point - a, direction) / lengthSquared, 0, 1);
    return point.DistanceTo(a + direction * t);
}

static bool OnOrInside(Polygon2 polygon, Point2 point)
{
    if (Geometry2D.Contains(polygon, point)) return true;
    for (var i = 0; i < polygon.Points.Count; i++)
        if (PointSegmentDistance(point, polygon.Points[i], polygon.Points[(i + 1) % polygon.Points.Count]) <= 0.01) return true;
    return false;
}

static void DiagonalBlockChamfers()
{
    var map = Generate(20261221);
    var blocks = map.CityBlocks.Where(b => b.Layout == UrbanLayoutKind.DiagonalGrid).ToArray();
    Check(blocks.Length > 0, "Diagonal blocks generated");
    Check(blocks.Any(b => b.Boundary.Points.Count >= 6), "Chamfered diagonal block corners");
    Check(blocks.Any(b => b.Courtyard is not null), "Diagonal block inner courtyards");
}

static void CourtyardsAndServiceDrives()
{
    var map = Generate(20261221);
    Check(map.LandUseAreas.Any(a => a.Kind == LandUseKind.Courtyard), "Courtyard land use generated");
    Check(map.Roads.Any(r => r.Class == RoadClass.Service), "Internal service drives generated");
    foreach (var road in map.Roads.Where(r => r.Class == RoadClass.Service))
        Check(road.DistrictId >= 0 && road.DistrictId < map.Districts.Count, $"Service drive {road.Id} district reference");
}

static void CentralSquareAndRoundabout()
{
    var map = Generate(20261221);
    Check(map.Squares.Count == 1 && map.Roundabouts.Count == 1, "Central square and roundabout generated");
    var square = map.Squares[0];
    var roundabout = map.Roundabouts[0];
    Check(square.RoundaboutId == roundabout.Id && roundabout.SquareId == square.Id, "Reciprocal square reference");
    Check(map.LandUseAreas.Any(a => a.Kind == LandUseKind.Plaza && ReferenceEquals(a.Boundary, square.Boundary)), "Square land use");
    Check(map.UrbanObjects.Any(o => o.Kind == UrbanObjectKind.Monument && o.Position.DistanceTo(square.Center) < 0.1), "Square monument");
    var roads = roundabout.RoadIds.Select(id => map.Roads[id]).ToArray();
    Check(roads.Length >= 16, "Roundabout geometry");
    Check(roads.All(r => r.RoundaboutId == roundabout.Id && r.TrafficRules.OneWay && r.TrafficRules.LanesBackward == 0), "One-way roundabout rules");
    var outgoing = roads.GroupBy(r => r.FromNodeId).ToDictionary(g => g.Key, g => g.ToArray());
    var incoming = roads.GroupBy(r => r.ToNodeId).ToDictionary(g => g.Key, g => g.ToArray());
    Check(outgoing.All(pair => pair.Value.Length == 1) && incoming.All(pair => pair.Value.Length == 1), "Single directed cycle");
    var visited = new HashSet<int>();
    var road = roads[0];
    while (visited.Add(road.Id)) road = outgoing[road.ToNodeId].Single();
    Check(visited.Count == roads.Length, "Entire roundabout is reachable in travel direction");
    foreach (var approach in map.Roads.Where(r => r.RoundaboutId < 0 && r.Level == 0))
    foreach (var point in approach.Centerline.Sample(4))
        Check(point.DistanceTo(roundabout.Center) >= roundabout.RadiusMeters - 1, $"Road {approach.Id} enters central island");
    Check(map.Buildings.All(b => !Geometry2D.Contains(square.Boundary, b.Footprint.Centroid())), "No buildings on square");
}

static void WaterfrontsAndAccesses()
{
    var map = Generate(20261221);
    Check(map.Waterfronts.Count >= 3, "River banks and lakefront generated");
    Check(map.Waterfronts.Select(w => w.WaterBodyId).Distinct().Count() == map.WaterBodies.Count, "Every water body has a promenade");
    foreach (var front in map.Waterfronts)
    {
        Check(map.WaterBodies.Any(w => w.Id == front.WaterBodyId), $"Waterfront {front.Id} water reference");
        Check(front.Promenade.Count >= 3 && Geometry2D.PolylineLength(front.Promenade) >= 90, $"Waterfront {front.Id} length");
        Check(front.Promenade.All(p => !IsWater(map, p)), $"Waterfront {front.Id} stays on land");
        Check(front.Accesses.Count > 0, $"Waterfront {front.Id} accesses");
        foreach (var access in front.Accesses)
        {
            Check(!IsWater(map, access.Start), $"Access {access.Id} starts on promenade");
            Check(double.IsFinite(access.StartElevationMeters) && double.IsFinite(access.EndElevationMeters), $"Access {access.Id} elevations");
            Check(access.StartElevationMeters > access.EndElevationMeters, $"Access {access.Id} descends to water");
            Check(access.WidthMeters >= 3, $"Access {access.Id} width");
        }
    }
    var kinds = map.Waterfronts.SelectMany(w => w.Accesses).Select(a => a.Kind).ToHashSet();
    Check(kinds.SetEquals(Enum.GetValues<WaterAccessKind>()), "Stairs, accessible ramps and piers");
    foreach (var building in map.Buildings)
        Check(map.Waterfronts.All(front => !Geometry2D.PolygonsOverlap(front.Footprint, building.Footprint)), $"Building {building.Id} avoids promenade");
}

static void PopulationCalibrationAndSkyline()
{
    var map = Generate(20261221);
    var settings = map.Settings;
    var center = new Point2(settings.WidthMeters * Math.Clamp(settings.City.CenterX, 0.05, 0.95),
        settings.HeightMeters * Math.Clamp(settings.City.CenterY, 0.05, 0.95));
    var radius = settings.City.UrbanRadiusMeters > 0
        ? settings.City.UrbanRadiusMeters
        : Math.Clamp(550 + Math.Sqrt(settings.Population) * 6.5, 650,
            Math.Min(settings.WidthMeters, settings.HeightMeters) * 0.44);
    double NormalizedDistance(Point2 point)
    {
        var dx = point.X - center.X;
        var dy = point.Y - center.Y;
        return Math.Sqrt(dx * dx + dy * dy / (settings.City.CenterEllipticity * settings.City.CenterEllipticity)) / radius;
    }

    var estimated = map.Statistics.EstimatedResidents;
    Check(estimated > settings.Population * 0.9 && estimated < settings.Population * 1.1,
        $"Estimated residents {estimated} within 10% of {settings.Population}");

    var centerZone = map.Buildings.Where(b => NormalizedDistance(b.Footprint.Centroid()) < 0.25).ToArray();
    var edgeZone = map.Buildings.Where(b => NormalizedDistance(b.Footprint.Centroid()) > 0.65).ToArray();
    Check(centerZone.Length >= 5 && edgeZone.Length >= 5, "Enough buildings in both zones");
    var centerFloors = centerZone.Average(b => b.Floors);
    var edgeFloors = edgeZone.Average(b => b.Floors);
    Check(centerFloors > edgeFloors + 2, $"Center {centerFloors:F1} floors vs edge {edgeFloors:F1}");

    Check(map.Buildings.Any(b => NormalizedDistance(b.Footprint.Centroid()) < 0.3 && b.Footprint.Area() > 1800),
        "Large central building footprint");
    Check(map.Buildings.Any(b => NormalizedDistance(b.Footprint.Centroid()) > 0.45 && b.Floors >= 10),
        "Tall building in sleeping district");

    var small = Generate();
    Check(small.Statistics.EstimatedResidents > small.Settings.Population * 0.9
        && small.Statistics.EstimatedResidents < small.Settings.Population * 1.1,
        $"Small city estimate {small.Statistics.EstimatedResidents} within 10% of {small.Settings.Population}");
}

static void Geometry()
{
    var curve = new CubicBezier(new Point2(0, 0), new Point2(10, 20), new Point2(30, 20), new Point2(40, 0));
    Check(curve.Evaluate(0) == new Point2(0, 0) && curve.Evaluate(1) == new Point2(40, 0), "Bezier endpoints");
    var rectangle = Geometry2D.Rectangle(new Point2(10, 10), new Point2(1, 0), 10, 8);
    Check(Geometry2D.Contains(rectangle, new Point2(10, 10)), "Point inside polygon");
    Check(!Geometry2D.Contains(rectangle, new Point2(30, 10)), "Point outside polygon");
    Check(Math.Abs(rectangle.Area() - 80) < 1e-6, "Polygon area");
}

static bool IsWater(CityMap map, Point2 point) => map.WaterBodies.Any(body => body.Kind == WaterKind.Lake
    ? Geometry2D.Contains(body.Outline!, point)
    : Geometry2D.DistanceToPolyline(point, body.Centerline) <= body.AverageWidthMeters * 0.5);

static void Check(bool condition, string message)
{
    if (!condition) throw new InvalidOperationException(message);
}
