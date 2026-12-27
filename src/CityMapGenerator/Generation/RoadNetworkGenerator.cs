using CityMapGenerator.Core;
using CityMapGenerator.Geometry;
using CityMapGenerator.Models;

namespace CityMapGenerator.Generation;

internal sealed class RoadNetworkResult
{
    public List<RoadNode> Nodes { get; init; } = new();
    public List<Road> Roads { get; init; } = new();
    public List<District> Districts { get; init; } = new();
    public List<CityBlock> Blocks { get; init; } = new();
    public List<CitySquare> Squares { get; init; } = new();
    public List<Roundabout> Roundabouts { get; init; } = new();
    public List<Intersection> Intersections { get; init; } = new();
    public List<Interchange> Interchanges { get; init; } = new();
    public List<Sidewalk> Sidewalks { get; init; } = new();
    public List<TrafficLight> TrafficLights { get; init; } = new();
    public List<PedestrianCrossing> PedestrianCrossings { get; init; } = new();
}

internal static class RoadNetworkGenerator
{
    private sealed record DraftPlan(List<RoadDraft> Drafts, List<GradeCrossing> Crossings, List<District> Districts, CentralSquarePlan? Central);

    public static RoadNetworkResult Generate(MapGenerationSettings settings, TerrainMesh terrain, IReadOnlyList<WaterBody> water, DeterministicRandom random, PerlinNoise noise)
    {
        var hydrology = new HydrologyQuery(water);
        var plan = CreateDrafts(settings, random, noise, water);
        var result = new RoadNetworkResult();
        result.Districts.AddRange(plan.Districts);
        var roadDrafts = BuildGraph(plan.Drafts, plan.Crossings, settings, terrain, hydrology, random, result);
        if (plan.Central is not null)
        {
            plan.Central.Roundabout.RoadIds = result.Roads.Where(r => r.RoundaboutId == plan.Central.Roundabout.Id).Select(r => r.Id).ToArray();
            result.Squares.Add(plan.Central.Square);
            result.Roundabouts.Add(plan.Central.Roundabout);
        }
        var blocks = BlockGenerator.Generate(result.Nodes, result.Roads, result.Districts, water, settings)
            .Where(block => result.Squares.All(square => !Geometry2D.Contains(block.Boundary, square.Center)))
            .Select((block, index) => new CityBlock
            {
                Id = index, Boundary = block.Boundary, BuildableBoundary = block.BuildableBoundary,
                DistrictId = block.DistrictId, Layout = block.Layout, Courtyard = block.Courtyard
            });
        result.Blocks.AddRange(blocks);
        InternalRoadGenerator.Generate(result, roadDrafts, terrain, settings);
        CreateInterchanges(plan.Crossings, plan.Drafts, roadDrafts, settings, result);
        AddIntersectionsAndPedestrianInfrastructure(settings, hydrology, random, result);
        return result;
    }

    private static DraftPlan CreateDrafts(MapGenerationSettings settings, DeterministicRandom random, PerlinNoise noise, IReadOnlyList<WaterBody> water)
    {
        var hydrology = new HydrologyQuery(water);
        var drafts = new List<RoadDraft>();
        var center = CityGeometry.Center(settings);
        var radius = CityGeometry.UrbanRadius(settings);
        var rotation = random.Range(-0.35, 0.35);

        for (var i = 0; i < settings.City.ArterialRoadCount; i++)
        {
            var gridLayout = settings.City.Layout is UrbanLayoutKind.OrthogonalGrid or UrbanLayoutKind.DiagonalGrid or UrbanLayoutKind.Linear;
            var angle = gridLayout
                ? rotation + (settings.City.Layout == UrbanLayoutKind.Linear ? (i % 3 == 0 ? Math.PI / 2 : 0) : i % 2 * Math.PI / 2)
                    + (settings.City.Layout == UrbanLayoutKind.DiagonalGrid ? Math.PI / 4 : 0) + random.Range(-0.035, 0.035)
                : rotation + Math.PI * i / settings.City.ArterialRoadCount + random.Range(-0.09, 0.09);
            var direction = new Point2(Math.Cos(angle), Math.Sin(angle));
            var normal = direction.Perpendicular();
            var routeCenter = gridLayout ? center + normal * ((i / 2 - settings.City.ArterialRoadCount / 4.0) * radius * 0.36) : center;
            var extent = DistanceToMapEdge(routeCenter, direction, settings) * 0.98;
            var phase = random.Range(0, Math.PI * 2);
            var bend = random.Range(-0.13, 0.13) * radius;
            var points = new List<Point2>();
            for (var j = 0; j <= 100; j++)
            {
                var t = (double)j / 100;
                var along = (t * 2 - 1) * extent;
                var sideways = Math.Sin(t * Math.PI * 2 + phase) * bend + Math.Sin(t * Math.PI) * bend * 0.35;
                points.Add(ClampToMap(routeCenter + direction * along + normal * sideways, settings, 2));
            }
            points = RoadAlignment.AlignMajorRoad(points, settings, water, settings.City.ArterialWidthMeters);
            AddClippedDraft(drafts, points, RoadClass.Arterial, settings.City.ArterialWidthMeters, true, hydrology, i);
        }

        for (var ring = 0; ring < settings.City.RingRoadCount; ring++)
        {
            var ringRadius = radius * (0.62 + ring * 0.29);
            var points = new List<Point2>();
            var phase = random.Range(0, 10);
            for (var j = 0; j <= 160; j++)
            {
                var angle = Math.PI * 2 * j / 160;
                var variation = 1 + 0.055 * noise.Noise(Math.Cos(angle) * 2 + phase, Math.Sin(angle) * 2 - phase);
                var p = center + new Point2(Math.Cos(angle) * ringRadius, Math.Sin(angle) * ringRadius * settings.City.CenterEllipticity) * variation;
                points.Add(ClampToMap(p, settings, 10));
            }
            var roadClass = ring == settings.City.RingRoadCount - 1 && settings.City.RingRoadCount > 1 ? RoadClass.Arterial : RoadClass.Collector;
            var width = roadClass == RoadClass.Arterial ? settings.City.ArterialWidthMeters : settings.City.CollectorWidthMeters;
            points = RoadAlignment.AlignMajorRoad(points, settings, water, width);
            AddClippedDraft(drafts, points, roadClass, width, true, hydrology, 1000 + ring, true);
        }

        var central = CentralSquareGenerator.Create(settings, hydrology);
        if (central is not null)
        {
            var clipped = CentralSquareGenerator.ClipDrafts(drafts, central);
            drafts.Clear();
            drafts.AddRange(clipped);
            drafts.Add(central.Ring);
        }

        var crossings = InterchangePlanner.Plan(drafts, settings, hydrology, random);
        var districts = DistrictPlanner.Create(settings, random);
        var districtDrafts = new List<RoadDraft>();
        DistrictRoadGenerator.Generate(districtDrafts, districts, settings, random, noise, hydrology, rotation);
        if (central is not null) districtDrafts = CentralSquareGenerator.ClipDrafts(districtDrafts, central);
        drafts.AddRange(districtDrafts);
        return new DraftPlan(drafts, crossings, districts, central);
    }

    private static void AddLocalStreetGrid(List<RoadDraft> drafts, MapGenerationSettings settings, DeterministicRandom random, PerlinNoise noise,
        HydrologyQuery hydrology, double rotation, Point2 center, double radius)
    {
        var localSpacing = 195 - settings.City.RoadDensity * 105;
        var gridRotation = rotation + random.Range(-0.22, 0.22);
        var gridRadius = radius * 1.18;
        var lineIndex = 0;
        for (var axis = 0; axis < 2; axis++)
        for (var offset = -gridRadius; offset <= gridRadius; offset += localSpacing)
        {
            lineIndex++;
            if (!random.Chance(0.58 + settings.City.RoadDensity * 0.40)) continue;
            var isCollector = lineIndex % 4 == 0;
            var roadClass = isCollector ? RoadClass.Collector : RoadClass.Local;
            var width = isCollector ? settings.City.CollectorWidthMeters : settings.City.LocalRoadWidthMeters;
            var points = new List<Point2>();
            var start = -gridRadius / settings.City.CenterEllipticity;
            var end = gridRadius / settings.City.CenterEllipticity;
            var samples = (int)Math.Ceiling((end - start) / 30);
            for (var j = 0; j <= samples; j++)
            {
                var along = start + (end - start) * j / samples;
                var local = axis == 0 ? new Point2(along, offset) : new Point2(offset, along);
                var p = center + local.Rotate(gridRotation);
                p += noise.Warp(p, 520, 24) - p;
                if (!CityGeometry.IsUrban(settings, p, 1.08) || p.X < 8 || p.Y < 8 || p.X > settings.WidthMeters - 8 || p.Y > settings.HeightMeters - 8)
                {
                    AddClippedDraft(drafts, points, roadClass, width, false, hydrology);
                    points = new List<Point2>();
                }
                else points.Add(p);
            }
            AddClippedDraft(drafts, points, roadClass, width, false, hydrology);
        }
    }

    internal static void AddClippedDraft(List<RoadDraft> drafts, List<Point2> points, RoadClass roadClass, double width, bool bridgeRivers,
        HydrologyQuery hydrology, int? corridorId = null, bool isRing = false, int districtId = -1)
    {
        if (points.Count < 2) return;
        var current = new List<Point2>();
        foreach (var p in points)
        {
            var blocked = bridgeRivers ? hydrology.IsLake(p, width * 0.5 + 3) : hydrology.IsWater(p, width * 0.5 + 3);
            if (blocked)
            {
                AddIfLongEnough(drafts, current, roadClass, width, corridorId, isRing, districtId);
                current = new List<Point2>();
            }
            else current.Add(p);
        }
        AddIfLongEnough(drafts, current, roadClass, width, corridorId, isRing, districtId);
    }

    private static void AddIfLongEnough(List<RoadDraft> drafts, List<Point2> points, RoadClass roadClass, double width, int? corridorId, bool isRing, int districtId)
    {
        if (points.Count >= 2 && Geometry2D.PolylineLength(points) >= 45)
            drafts.Add(new RoadDraft(new List<Point2>(points), roadClass, width, corridorId, isRing, DistrictId: districtId));
    }

    private static List<int> BuildGraph(List<RoadDraft> drafts, List<GradeCrossing> crossings, MapGenerationSettings settings,
        TerrainMesh terrain, HydrologyQuery hydrology, DeterministicRandom random, RoadNetworkResult result)
    {
        var cuts = drafts.Select(d => Enumerable.Range(0, d.Points.Count - 1).Select(_ => new SortedSet<double> { 0, 1 }).ToArray()).ToArray();
        var bounds = drafts.Select(d => new Polygon2(d.Points).Bounds()).ToArray();
        for (var i = 0; i < drafts.Count; i++)
        for (var j = i + 1; j < drafts.Count; j++)
        {
            if (!bounds[i].Intersects(bounds[j], 2)) continue;
            for (var a = 0; a < drafts[i].Points.Count - 1; a++)
            for (var b = 0; b < drafts[j].Points.Count - 1; b++)
            {
                var p0 = drafts[i].Points[a];
                var p1 = drafts[i].Points[a + 1];
                var q0 = drafts[j].Points[b];
                var q1 = drafts[j].Points[b + 1];
                if (!SegmentBounds(p0, p1).Intersects(SegmentBounds(q0, q1))) continue;
                if (!Geometry2D.SegmentIntersection(p0, p1, q0, q1, out var t, out var u)) continue;
                var intersection = Point2.Lerp(p0, p1, t);
                if (!hydrology.IsWater(intersection) && IsMajor(drafts[i]) && IsMajor(drafts[j]) && !IsGradeSeparated(crossings, i, j, intersection))
                {
                    var firstDirection = (p1 - p0).Normalized();
                    var secondDirection = (q1 - q0).Normalized();
                    var angle = Math.Acos(Math.Clamp(Math.Abs(Point2.Dot(firstDirection, secondDirection)), 0, 1)) * 180 / Math.PI;
                    if (angle < settings.City.MinimumMajorIntersectionAngleDegrees)
                    {
                        var upper = (drafts[i].CorridorId ?? i) > (drafts[j].CorridorId ?? j) ? i : j;
                        var lower = upper == i ? j : i;
                        crossings.Add(new GradeCrossing(crossings.Count, intersection, lower, upper, angle, false,
                            ClearanceMeters: settings.City.InterchangeClearanceMeters));
                    }
                }
                if (hydrology.IsWater(intersection) || IsGradeSeparated(crossings, i, j, intersection)) continue;
                cuts[i][a].Add(t);
                cuts[j][b].Add(u);
            }
        }

        DetectNearMajorCrossings(drafts, crossings, settings, hydrology);
        var registry = new NodeRegistry(5.0);
        var edgeKeys = new HashSet<(int, int)>();
        var roadDrafts = new List<int>();
        foreach (var (draft, draftIndex) in drafts.Select((d, i) => (d, i)))
        for (var segmentIndex = 0; segmentIndex < draft.Points.Count - 1; segmentIndex++)
        {
            var p0 = draft.Points[segmentIndex];
            var p1 = draft.Points[segmentIndex + 1];
            var previous = draft.Points[Math.Max(0, segmentIndex - 1)];
            var next = draft.Points[Math.Min(draft.Points.Count - 1, segmentIndex + 2)];
            var values = cuts[draftIndex][segmentIndex].ToArray();
            for (var k = 0; k < values.Length - 1; k++)
            {
                var t0 = values[k];
                var t1 = values[k + 1];
                if (t1 - t0 < 1e-6) continue;
                var start = Point2.Lerp(p0, p1, t0);
                var end = Point2.Lerp(p0, p1, t1);
                if (start.DistanceTo(end) < 1.5) continue;
                var fromLevel = NodeLevelAt(start, draft, draftIndex, crossings, settings);
                var toLevel = NodeLevelAt(end, draft, draftIndex, crossings, settings);
                var from = registry.GetOrAdd(start, fromLevel, result.Nodes);
                var to = registry.GetOrAdd(end, toLevel, result.Nodes);
                if (from == to) continue;
                var key = (Math.Min(from, to), Math.Max(from, to));
                if (!edgeKeys.Add(key)) continue;

                var subLength = start.DistanceTo(end);
                var startTangent = (p1 - previous).Normalized();
                var endTangent = (next - p0).Normalized();
                var curve = new CubicBezier(start, start + startTangent * subLength / 3, end - endTangent * subLength / 3, end);
                var midpoint = curve.Evaluate(0.5);
                var waterBridge = hydrology.IsRiver(midpoint) && !hydrology.IsLake(midpoint);
                var overpass = crossings.Any(c => c.UpperDraftIndex == draftIndex && c.Position.DistanceTo(midpoint) < 90);
                var structure = waterBridge ? RoadStructure.WaterBridge : overpass ? RoadStructure.RoadOverpass : RoadStructure.None;
                var lift = LiftAt(midpoint, draft, draftIndex, crossings);
                var roadId = result.Roads.Count;
                result.Roads.Add(new Road
                {
                    Id = roadId, FromNodeId = from, ToNodeId = to, Class = draft.Class, WidthMeters = draft.Width,
                    Centerline = curve, IsBridge = structure is RoadStructure.WaterBridge or RoadStructure.RoadOverpass,
                    Structure = structure, Level = Math.Max(waterBridge ? 1 : 0, (int)Math.Round(lift / settings.City.InterchangeClearanceMeters)),
                    CorridorId = draft.CorridorId, DistrictId = draft.DistrictId, RoundaboutId = draft.RoundaboutId, IsRingRoad = draft.IsRingRoad,
                    TrafficRules = draft.RoundaboutId >= 0
                        ? new TrafficRules { LanesForward = 1, LanesBackward = 0, SpeedLimitKph = 30, OneWay = true, ParkingAllowed = false }
                        : CreateTrafficRules(draft.Class, random),
                    ElevationProfile = CreateElevationProfile(curve, terrain, hydrology, draft, draftIndex, crossings, waterBridge)
                });
                roadDrafts.Add(draftIndex);
            }
        }
        return roadDrafts;
    }

    private static int NodeLevelAt(Point2 point, RoadDraft draft, int draftIndex, IReadOnlyList<GradeCrossing> crossings, MapGenerationSettings settings)
    {
        if (draft.Class == RoadClass.Ramp)
        {
            if (point.DistanceTo(draft.Points[0]) < 6) return (int)Math.Round(draft.StartLiftMeters / settings.City.InterchangeClearanceMeters);
            if (point.DistanceTo(draft.Points[^1]) < 6) return (int)Math.Round(draft.EndLiftMeters / settings.City.InterchangeClearanceMeters);
        }
        return (int)Math.Round(LiftAt(point, draft, draftIndex, crossings) / settings.City.InterchangeClearanceMeters);
    }

    private static void DetectNearMajorCrossings(List<RoadDraft> drafts, List<GradeCrossing> crossings, MapGenerationSettings settings, HydrologyQuery hydrology)
    {
        for (var i = 0; i < drafts.Count; i++)
        for (var j = i + 1; j < drafts.Count; j++)
        {
            if (!IsMajor(drafts[i]) || !IsMajor(drafts[j]) || drafts[i].CorridorId == drafts[j].CorridorId) continue;
            var found = false;
            for (var a = 0; a < drafts[i].Points.Count && !found; a++)
            for (var b = 0; b < drafts[j].Points.Count && !found; b++)
            {
                var p = drafts[i].Points[a];
                var q = drafts[j].Points[b];
                var distance = p.DistanceTo(q);
                if (distance is < 0.05 or > 6) continue;
                var firstDirection = TangentAt(drafts[i].Points, a);
                var secondDirection = TangentAt(drafts[j].Points, b);
                var angle = Math.Acos(Math.Clamp(Math.Abs(Point2.Dot(firstDirection, secondDirection)), 0, 1)) * 180 / Math.PI;
                var position = (p + q) * 0.5;
                if (angle >= settings.City.MinimumMajorIntersectionAngleDegrees || hydrology.IsWater(position) || IsGradeSeparated(crossings, i, j, position)) continue;
                var upper = (drafts[i].CorridorId ?? i) > (drafts[j].CorridorId ?? j) ? i : j;
                var lower = upper == i ? j : i;
                crossings.Add(new GradeCrossing(crossings.Count, position, lower, upper, angle, false,
                    ClearanceMeters: settings.City.InterchangeClearanceMeters));
                found = true;
            }
        }
    }

    private static Point2 TangentAt(IReadOnlyList<Point2> points, int index)
    {
        if (index == 0) return (points[1] - points[0]).Normalized();
        if (index == points.Count - 1) return (points[^1] - points[^2]).Normalized();
        return (points[index + 1] - points[index - 1]).Normalized();
    }

    private static bool IsMajor(RoadDraft draft) => draft.Class == RoadClass.Arterial || draft.IsRingRoad;

    private static bool IsGradeSeparated(IEnumerable<GradeCrossing> crossings, int first, int second, Point2 position) => crossings.Any(c =>
        (c.LowerDraftIndex == first && c.UpperDraftIndex == second || c.LowerDraftIndex == second && c.UpperDraftIndex == first)
        && c.Position.DistanceTo(position) < 100);

    private static double LiftAt(Point2 point, RoadDraft draft, int draftIndex, IReadOnlyList<GradeCrossing> crossings)
    {
        if (draft.Class == RoadClass.Ramp) return draft.StartLiftMeters + (draft.EndLiftMeters - draft.StartLiftMeters) * 0.5;
        return DraftLiftAt(point, draftIndex, crossings, 0);
    }

    private static double DraftLiftAt(Point2 point, int draftIndex, IReadOnlyList<GradeCrossing> crossings, int depth)
    {
        if (depth > 8) return 0;
        var lift = 0.0;
        foreach (var crossing in crossings.Where(c => c.UpperDraftIndex == draftIndex))
        {
            var distance = crossing.Position.DistanceTo(point);
            if (distance >= crossing.ApproachRadiusMeters) continue;
            var weight = 1.0;
            if (distance > crossing.RadiusMeters)
            {
                var t = 1 - (distance - crossing.RadiusMeters) / (crossing.ApproachRadiusMeters - crossing.RadiusMeters);
                weight = t * t * (3 - 2 * t);
            }
            var lowerDeckLift = DraftLiftAt(crossing.Position, crossing.LowerDraftIndex, crossings, depth + 1);
            lift = Math.Max(lift, (lowerDeckLift + crossing.ClearanceMeters) * weight);
        }
        return lift;
    }

    private static TrafficRules CreateTrafficRules(RoadClass roadClass, DeterministicRandom random)
    {
        var oneWay = roadClass == RoadClass.Local && random.Chance(0.055);
        return roadClass switch
        {
            RoadClass.Arterial => new TrafficRules { LanesForward = 2, LanesBackward = 2, SpeedLimitKph = 60, ParkingAllowed = false },
            RoadClass.Collector => new TrafficRules { LanesForward = 1, LanesBackward = 1, SpeedLimitKph = 50, ParkingAllowed = false },
            RoadClass.Ramp => new TrafficRules { LanesForward = 1, LanesBackward = 0, SpeedLimitKph = 40, OneWay = true, PedestriansAllowed = false, ParkingAllowed = false },
            RoadClass.Service => new TrafficRules { SpeedLimitKph = 20, OneWay = oneWay },
            _ => new TrafficRules { SpeedLimitKph = 40, OneWay = oneWay, LanesBackward = oneWay ? 0 : 1 }
        };
    }

    private static IReadOnlyList<Point3> CreateElevationProfile(CubicBezier curve, TerrainMesh terrain, HydrologyQuery hydrology,
        RoadDraft draft, int draftIndex, IReadOnlyList<GradeCrossing> crossings, bool waterBridge)
    {
        var result = new List<Point3>();
        for (var i = 0; i <= 6; i++)
        {
            var t = i / 6.0;
            var p = curve.Evaluate(t);
            var height = terrain.HeightAt(p);
            var lift = draft.Class == RoadClass.Ramp
                ? draft.StartLiftMeters + (draft.EndLiftMeters - draft.StartLiftMeters) * t
                : LiftAt(p, draft, draftIndex, crossings);
            height += lift;
            if (waterBridge)
            {
                var water = hydrology.WaterAt(p);
                var deck = Math.Max(height, (water?.WaterLevelMeters ?? height) + 3.2);
                height = deck + Math.Sin(t * Math.PI) * 0.35;
            }
            result.Add(new Point3(p.X, p.Y, height));
        }
        return result;
    }

    private static void CreateInterchanges(IReadOnlyList<GradeCrossing> crossings, IReadOnlyList<RoadDraft> drafts,
        IReadOnlyList<int> roadDrafts, MapGenerationSettings settings, RoadNetworkResult result)
    {
        foreach (var crossing in crossings)
        {
            var upper = NearestRoad(result.Roads, roadDrafts, crossing.UpperDraftIndex, crossing.Position);
            var lower = NearestRoad(result.Roads, roadDrafts, crossing.LowerDraftIndex, crossing.Position);
            if (upper < 0 || lower < 0) continue;
            var ramps = result.Roads.Where(r => roadDrafts[r.Id] >= 0 && roadDrafts[r.Id] < drafts.Count && drafts[roadDrafts[r.Id]].InterchangeId == crossing.Id).Select(r => r.Id).ToArray();
            result.Interchanges.Add(new Interchange
            {
                Id = result.Interchanges.Count, Kind = crossing.HasRamps && ramps.Length >= 2 ? InterchangeKind.Diamond : InterchangeKind.Overpass,
                Center = crossing.Position, UpperRoadId = upper, LowerRoadId = lower, RampRoadIds = ramps,
                ClearanceMeters = settings.City.InterchangeClearanceMeters, CrossingAngleDegrees = crossing.AngleDegrees
            });
        }
    }

    private static int NearestRoad(IReadOnlyList<Road> roads, IReadOnlyList<int> roadDrafts, int draftIndex, Point2 position)
    {
        var best = -1;
        var distance = double.PositiveInfinity;
        for (var i = 0; i < roads.Count; i++)
        {
            if (roadDrafts[i] != draftIndex) continue;
            var candidate = roads[i].Centerline.Evaluate(0.5).DistanceTo(position);
            if (candidate >= distance) continue;
            best = roads[i].Id;
            distance = candidate;
        }
        return best;
    }

    private static void AddIntersectionsAndPedestrianInfrastructure(MapGenerationSettings settings, HydrologyQuery hydrology,
        DeterministicRandom random, RoadNetworkResult result)
    {
        var nodeLookup = result.Nodes.ToDictionary(n => n.Id);
        var incident = result.Roads.SelectMany(r => new[] { (Node: r.FromNodeId, Road: r), (Node: r.ToNodeId, Road: r) })
            .GroupBy(x => x.Node).ToDictionary(g => g.Key, g => g.Select(x => x.Road).ToList());
        foreach (var pair in incident.Where(p => p.Value.Count >= 3))
        {
            var nodeId = pair.Key;
            var roads = pair.Value;
            var position = nodeLookup[nodeId].Position;
            if (hydrology.IsWater(position)) continue;
            var hasArterial = roads.Any(r => r.Class == RoadClass.Arterial);
            var isRoundabout = roads.Any(r => r.RoundaboutId >= 0);
            var type = isRoundabout ? IntersectionType.Roundabout
                : hasArterial && roads.Count >= 4 && random.Chance(0.72) ? IntersectionType.Signalized
                : !hasArterial && roads.Count is 4 or 5 && random.Chance(0.18) ? IntersectionType.Roundabout : IntersectionType.Priority;
            if (!settings.City.GenerateTrafficLights && type == IntersectionType.Signalized) type = IntersectionType.Priority;
            var main = roads.OrderBy(r => r.Class).ThenByDescending(r => r.WidthMeters).First();
            var intersection = new Intersection
            {
                Id = result.Intersections.Count, NodeId = nodeId, Type = type, RoadIds = roads.Select(r => r.Id).ToArray(),
                MainRoadId = main.Id, RadiusMeters = type == IntersectionType.Roundabout ? Math.Max(10, main.WidthMeters * 0.8) : Math.Max(4, main.WidthMeters * 0.5)
            };
            result.Intersections.Add(intersection);
            foreach (var road in roads)
            {
                var other = nodeLookup[road.FromNodeId == nodeId ? road.ToNodeId : road.FromNodeId].Position;
                var direction = (other - position).Normalized();
                var normal = direction.Perpendicular();
                var crossingCenter = position + direction * (intersection.RadiusMeters + 3);
                if (type == IntersectionType.Signalized && road.Class != RoadClass.Ramp)
                    result.TrafficLights.Add(new TrafficLight
                    {
                        Id = result.TrafficLights.Count, IntersectionId = intersection.Id, RoadId = road.Id,
                        Position = crossingCenter + normal * (road.WidthMeters * 0.5 + 1), ApproachGroup = road.Class == main.Class ? 0 : 1
                    });
                if (!road.IsBridge && road.Class != RoadClass.Ramp)
                    result.PedestrianCrossings.Add(new PedestrianCrossing
                    {
                        Id = result.PedestrianCrossings.Count, RoadId = road.Id, IntersectionId = intersection.Id, Kind = CrossingKind.Ground,
                        Start = crossingCenter - normal * (road.WidthMeters * 0.5 + 1), End = crossingCenter + normal * (road.WidthMeters * 0.5 + 1), WidthMeters = 3.2
                    });
            }
        }

        if (settings.City.GenerateSidewalks)
            foreach (var road in result.Roads.Where(r => !r.IsBridge && r.Class is not RoadClass.Arterial and not RoadClass.Ramp))
            {
                var samples = road.Centerline.Sample(3);
                for (var side = -1; side <= 1; side += 2)
                {
                    var inner = road.WidthMeters * 0.5 + 0.2;
                    result.Sidewalks.Add(new Sidewalk
                    {
                        Id = result.Sidewalks.Count, RoadId = road.Id, Side = side, WidthMeters = settings.City.SidewalkWidthMeters,
                        Footprint = Geometry2D.OffsetPolyline(samples, side * inner, side * (inner + settings.City.SidewalkWidthMeters))
                    });
                }
            }

        if (!settings.City.GenerateGradeSeparatedCrossings) return;
        var candidates = result.Roads.Where(r => r.Class == RoadClass.Arterial && !r.IsBridge && r.Centerline.ApproximateLength() > 20).ToList();
        var count = Math.Min(8, candidates.Count / 70);
        for (var i = 0; i < count; i++)
        {
            var road = candidates[random.Next(0, candidates.Count)];
            var p = road.Centerline.Evaluate(0.5);
            if (result.PedestrianCrossings.Any(c => c.Start.DistanceTo(p) < 100)) continue;
            var normal = road.Centerline.Tangent(0.5).Perpendicular();
            result.PedestrianCrossings.Add(new PedestrianCrossing
            {
                Id = result.PedestrianCrossings.Count, RoadId = road.Id, Kind = i % 2 == 0 ? CrossingKind.Overpass : CrossingKind.Underpass,
                Start = p - normal * (road.WidthMeters * 0.5 + 5), End = p + normal * (road.WidthMeters * 0.5 + 5), WidthMeters = 3.5
            });
        }
    }

    private static Bounds2 SegmentBounds(Point2 a, Point2 b) => new(Math.Min(a.X, b.X), Math.Min(a.Y, b.Y), Math.Max(a.X, b.X), Math.Max(a.Y, b.Y));
    private static Point2 ClampToMap(Point2 p, MapGenerationSettings settings, double margin) => new(Math.Clamp(p.X, margin, settings.WidthMeters - margin), Math.Clamp(p.Y, margin, settings.HeightMeters - margin));

    private static double DistanceToMapEdge(Point2 center, Point2 direction, MapGenerationSettings settings)
    {
        var tx = direction.X > 0 ? (settings.WidthMeters - center.X) / direction.X : direction.X < 0 ? -center.X / direction.X : double.PositiveInfinity;
        var ty = direction.Y > 0 ? (settings.HeightMeters - center.Y) / direction.Y : direction.Y < 0 ? -center.Y / direction.Y : double.PositiveInfinity;
        return Math.Min(tx, ty);
    }

    private sealed class NodeRegistry
    {
        private readonly double _tolerance;
        private readonly double _cellSize;
        private readonly Dictionary<(long, long), List<int>> _cells = new();
        public NodeRegistry(double tolerance) { _tolerance = tolerance; _cellSize = tolerance * 2; }

        public int GetOrAdd(Point2 point, int level, List<RoadNode> nodes)
        {
            var cell = Cell(point);
            for (var x = cell.Item1 - 1; x <= cell.Item1 + 1; x++)
            for (var y = cell.Item2 - 1; y <= cell.Item2 + 1; y++)
            {
                if (!_cells.TryGetValue((x, y), out var ids)) continue;
                foreach (var id in ids) if (nodes[id].Level == level && nodes[id].Position.DistanceTo(point) <= _tolerance) return id;
            }
            var newId = nodes.Count;
            nodes.Add(new RoadNode { Id = newId, Position = point, Level = level });
            if (!_cells.TryGetValue(cell, out var list)) _cells[cell] = list = new List<int>();
            list.Add(newId);
            return newId;
        }
        private (long, long) Cell(Point2 p) => ((long)Math.Floor(p.X / _cellSize), (long)Math.Floor(p.Y / _cellSize));
    }
}
