using CityMapGenerator.Geometry;
using CityMapGenerator.Models;

namespace CityMapGenerator.Generation;

internal static class WaterfrontGenerator
{
    private sealed record BankPoint(Point2 Shore, Point2 Promenade, Point2 Inland);

    public static void Generate(CityMap map)
    {
        if (!map.Settings.City.GenerateWaterfronts) return;
        var accessId = 0;
        foreach (var body in map.WaterBodies)
        {
            if (body.Kind == WaterKind.River)
            {
                foreach (var side in new[] { -1, 1 })
                    GenerateRiverBank(map, body, side, ref accessId);
            }
            else if (body.Outline is not null) GenerateLakefront(map, body, ref accessId);
        }
    }

    private static void GenerateRiverBank(CityMap map, WaterBody river, int side, ref int accessId)
    {
        var points = new List<BankPoint>();
        for (var i = 0; i < river.Centerline.Count; i++)
        {
            var previous = river.Centerline[Math.Max(0, i - 1)];
            var next = river.Centerline[Math.Min(river.Centerline.Count - 1, i + 1)];
            var tangent = (next - previous).Normalized();
            var inland = tangent.Perpendicular() * side;
            var shore = river.Centerline[i] + inland * (river.AverageWidthMeters * 0.5);
            points.Add(new BankPoint(shore, PromenadePoint(shore, inland, map.Settings), inland));
        }
        AddValidSegments(map, river, side, points, ref accessId);
    }

    private static void GenerateLakefront(CityMap map, WaterBody lake, ref int accessId)
    {
        var outline = lake.Outline!;
        var orientation = outline.SignedArea() >= 0 ? -1 : 1;
        var points = new List<BankPoint>();
        for (var i = 0; i <= outline.Points.Count; i++)
        {
            var index = i % outline.Points.Count;
            var previous = outline.Points[(index - 1 + outline.Points.Count) % outline.Points.Count];
            var next = outline.Points[(index + 1) % outline.Points.Count];
            var inland = (next - previous).Normalized().Perpendicular() * orientation;
            var shore = outline.Points[index];
            points.Add(new BankPoint(shore, PromenadePoint(shore, inland, map.Settings), inland));
        }
        AddValidSegments(map, lake, 0, points, ref accessId);
    }

    private static Point2 PromenadePoint(Point2 shore, Point2 inland, MapGenerationSettings settings) =>
        shore + inland * (settings.City.WaterfrontSetbackMeters + settings.City.WaterfrontWidthMeters * 0.5);

    private static void AddValidSegments(CityMap map, WaterBody body, int side, IReadOnlyList<BankPoint> source, ref int accessId)
    {
        var hydrology = new HydrologyQuery(map.WaterBodies);
        var current = new List<BankPoint>();
        foreach (var point in source)
        {
            var p = point.Promenade;
            var valid = p.X >= 5 && p.Y >= 5 && p.X <= map.Settings.WidthMeters - 5 && p.Y <= map.Settings.HeightMeters - 5 &&
                CityGeometry.IsUrban(map.Settings, p, 1.14) && !hydrology.IsWater(p, map.Settings.City.WaterfrontWidthMeters * 0.35) &&
                map.Terrain.SlopeAt(p) < 0.30;
            if (valid) current.Add(point);
            else
            {
                AddSegment(map, body, side, current, ref accessId);
                current = new List<BankPoint>();
            }
        }
        AddSegment(map, body, side, current, ref accessId);
    }

    private static void AddSegment(CityMap map, WaterBody body, int side, List<BankPoint> points, ref int accessId)
    {
        if (points.Count < 3) return;
        var line = points.Select(p => p.Promenade).ToArray();
        var length = Geometry2D.PolylineLength(line);
        if (length < 90) return;
        var width = map.Settings.City.WaterfrontWidthMeters;
        var footprint = Geometry2D.OffsetPolyline(line, -width * 0.5, width * 0.5);
        if (footprint.Points.Any(p => new HydrologyQuery(map.WaterBodies).IsWater(p, 0.2))) return;
        var accesses = new List<WaterfrontAccess>();
        var spacing = map.Settings.City.WaterAccessSpacingMeters;
        for (var distance = spacing * 0.45; distance < length - 20; distance += spacing)
        {
            var bank = Interpolate(points, distance);
            var isPier = accesses.Count % 3 == 2;
            var end = isPier ? bank.Shore - bank.Inland * Math.Min(9, body.AverageWidthMeters * 0.12) : bank.Shore;
            var startElevation = map.Terrain.HeightAt(bank.Promenade);
            var endElevation = WaterLevelAt(body, bank.Shore) + (isPier ? 0.45 : 0.7);
            if (startElevation <= endElevation + 0.15) continue;
            accesses.Add(new WaterfrontAccess
            {
                Id = accessId++, Kind = isPier ? WaterAccessKind.Pier : accesses.Count % 2 == 0 ? WaterAccessKind.Stairs : WaterAccessKind.AccessibleRamp,
                Start = bank.Promenade, End = end, WidthMeters = isPier ? 3.2 : 4,
                StartElevationMeters = startElevation, EndElevationMeters = endElevation
            });
        }
        map.Waterfronts.Add(new Waterfront
        {
            Id = map.Waterfronts.Count, WaterBodyId = body.Id, Side = side,
            Promenade = line, Footprint = footprint, Accesses = accesses
        });
    }

    private static double WaterLevelAt(WaterBody body, Point2 point)
    {
        if (body.Kind != WaterKind.River || body.LevelProfile.Count != body.Centerline.Count) return body.WaterLevelMeters;
        var best = double.PositiveInfinity;
        var level = body.WaterLevelMeters;
        for (var i = 1; i < body.Centerline.Count; i++)
        {
            var distance = Geometry2D.DistanceToSegment(point, body.Centerline[i - 1], body.Centerline[i], out var t);
            if (distance >= best) continue;
            best = distance;
            level = body.LevelProfile[i - 1] + (body.LevelProfile[i] - body.LevelProfile[i - 1]) * t;
        }
        return level;
    }

    private static BankPoint Interpolate(IReadOnlyList<BankPoint> points, double target)
    {
        var traversed = 0.0;
        for (var i = 1; i < points.Count; i++)
        {
            var length = points[i - 1].Promenade.DistanceTo(points[i].Promenade);
            if (traversed + length >= target && length > 1e-8)
            {
                var t = (target - traversed) / length;
                return new BankPoint(Point2.Lerp(points[i - 1].Shore, points[i].Shore, t),
                    Point2.Lerp(points[i - 1].Promenade, points[i].Promenade, t),
                    Point2.Lerp(points[i - 1].Inland, points[i].Inland, t).Normalized());
            }
            traversed += length;
        }
        return points[^1];
    }
}
