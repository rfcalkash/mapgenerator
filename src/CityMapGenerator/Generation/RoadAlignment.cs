using CityMapGenerator.Geometry;
using CityMapGenerator.Models;

namespace CityMapGenerator.Generation;

/// <summary>Major corridors are routed around lakes and cross rivers on short, normal alignments.</summary>
internal static class RoadAlignment
{
    public static List<Point2> AlignMajorRoad(IReadOnlyList<Point2> source, MapGenerationSettings settings, IReadOnlyList<WaterBody> water, double roadWidth)
    {
        var points = Resample(source, 16);
        foreach (var lake in water.Where(w => w.Kind == WaterKind.Lake))
            points = RouteAroundLake(points, lake, roadWidth * 0.5 + settings.City.ShorelineSetbackMeters, settings);
        foreach (var river in water.Where(w => w.Kind == WaterKind.River))
        for (var pass = 0; pass < 5; pass++)
            points = AlignRiverCrossing(points, river, water);
        // River realignment near a confluence must not push the corridor back into a lake.
        foreach (var lake in water.Where(w => w.Kind == WaterKind.Lake))
            points = RouteAroundLake(points, lake, roadWidth * 0.5 + settings.City.ShorelineSetbackMeters, settings);
        return Resample(points, 20);
    }

    private static List<Point2> RouteAroundLake(List<Point2> points, WaterBody lake, double buffer, MapGenerationSettings settings)
    {
        var original = lake.Outline!;
        var center = original.Centroid();
        var meanRadius = original.Points.Average(p => p.DistanceTo(center));
        var expanded = new Polygon2(original.Points.Select(p => center + (p - center) * ((meanRadius + buffer) / meanRadius)).ToArray());

        for (var pass = 0; pass < 8; pass++)
        {
            var first = -1;
            var last = -1;
            for (var i = 0; i < points.Count; i++)
            {
                if (!Geometry2D.Contains(expanded, points[i])) continue;
                first = i;
                break;
            }
            if (first < 0) break;
            for (var i = first; i < points.Count; i++)
            {
                if (Geometry2D.Contains(expanded, points[i])) last = i;
                else if (last >= 0) break;
            }

            var entryIndex = Math.Max(0, first - 1);
            var exitIndex = Math.Min(points.Count - 1, last + 1);
            if (entryIndex == exitIndex) break;
            var entry = points[entryIndex];
            var exit = points[exitIndex];
            var entryVertex = NearestVertex(expanded.Points, entry);
            var exitVertex = NearestVertex(expanded.Points, exit);
            var clockwise = Arc(expanded.Points, entryVertex, exitVertex, 1);
            var counterclockwise = Arc(expanded.Points, entryVertex, exitVertex, -1);
            var clockwiseCost = RouteCost(entry, exit, clockwise, settings);
            var counterclockwiseCost = RouteCost(entry, exit, counterclockwise, settings);
            var arc = clockwiseCost <= counterclockwiseCost ? clockwise : counterclockwise;
            var detour = new List<Point2> { entry };
            detour.AddRange(arc);
            detour.Add(exit);
            detour = Chaikin(detour, 2);

            var replaced = new List<Point2>();
            for (var i = 0; i < entryIndex; i++) replaced.Add(points[i]);
            replaced.AddRange(detour);
            for (var i = exitIndex + 1; i < points.Count; i++) replaced.Add(points[i]);
            points = Resample(replaced, 14);
        }
        return points;
    }

    private static List<Point2> AlignRiverCrossing(List<Point2> points, WaterBody river, IReadOnlyList<WaterBody> allWater)
    {
        var hydrology = new HydrologyQuery(allWater);
        for (var i = 0; i < points.Count - 1; i++)
        for (var j = 0; j < river.Centerline.Count - 1; j++)
        {
            if (!Geometry2D.SegmentIntersection(points[i], points[i + 1], river.Centerline[j], river.Centerline[j + 1], out var t, out _)) continue;
            var crossing = Point2.Lerp(points[i], points[i + 1], t);
            var roadDirection = (points[i + 1] - points[i]).Normalized();
            var riverDirection = (river.Centerline[j + 1] - river.Centerline[j]).Normalized();
            var alignment = Math.Acos(Math.Clamp(Math.Abs(Point2.Dot(roadDirection, riverDirection)), 0, 1)) * 180 / Math.PI;
            if (alignment >= 72) continue;
            var normal = riverDirection.Perpendicular();
            if (Point2.Dot(normal, roadDirection) < 0) normal = -normal;
            var span = river.AverageWidthMeters * 0.5 + 35;
            var before = crossing - normal * span;
            var after = crossing + normal * span;
            if (hydrology.IsLake(crossing)) continue;
            return ReplaceCrossing(points, i, t, crossing, before, after, normal, span);
        }
        return points;
    }

    private static List<Point2> ReplaceCrossing(List<Point2> points, int segment, double segmentT, Point2 crossing, Point2 before, Point2 after, Point2 normal, double span)
    {
        var cumulative = Cumulative(points);
        var crossingDistance = cumulative[segment] + points[segment].DistanceTo(points[segment + 1]) * segmentT;
        var startDistance = Math.Max(0, crossingDistance - span * 2.8);
        var endDistance = Math.Min(cumulative[^1], crossingDistance + span * 2.8);
        var start = Locate(points, cumulative, startDistance);
        var end = Locate(points, cumulative, endDistance);
        var approach = new CubicBezier(start.Point, start.Point + start.Tangent * span * 0.75, before - normal * span * 0.55, before).Sample(7);
        var departure = new CubicBezier(after, after + normal * span * 0.55, end.Point - end.Tangent * span * 0.75, end.Point).Sample(7);
        var result = new List<Point2>();
        for (var i = 0; i <= start.Index; i++) result.Add(points[i]);
        result.AddRange(approach);
        result.Add(after);
        result.AddRange(departure.Skip(1));
        for (var i = end.Index + 1; i < points.Count; i++) result.Add(points[i]);
        return result;
    }

    private static (int Index, Point2 Point, Point2 Tangent) Locate(IReadOnlyList<Point2> points, IReadOnlyList<double> cumulative, double distance)
    {
        for (var i = 0; i < cumulative.Count - 1; i++)
        {
            if (distance > cumulative[i + 1]) continue;
            var length = cumulative[i + 1] - cumulative[i];
            var t = length < 1e-8 ? 0 : (distance - cumulative[i]) / length;
            return (i, Point2.Lerp(points[i], points[i + 1], t), (points[i + 1] - points[i]).Normalized());
        }
        return (points.Count - 2, points[^1], (points[^1] - points[^2]).Normalized());
    }

    private static double[] Cumulative(IReadOnlyList<Point2> points)
    {
        var result = new double[points.Count];
        for (var i = 1; i < points.Count; i++) result[i] = result[i - 1] + points[i - 1].DistanceTo(points[i]);
        return result;
    }

    private static int NearestVertex(IReadOnlyList<Point2> polygon, Point2 point)
    {
        var best = 0;
        var distance = double.PositiveInfinity;
        for (var i = 0; i < polygon.Count; i++)
        {
            var candidate = polygon[i].DistanceTo(point);
            if (candidate >= distance) continue;
            best = i;
            distance = candidate;
        }
        return best;
    }

    private static List<Point2> Arc(IReadOnlyList<Point2> polygon, int from, int to, int direction)
    {
        var result = new List<Point2>();
        var index = from;
        for (var count = 0; count <= polygon.Count; count++)
        {
            result.Add(polygon[index]);
            if (index == to) break;
            index = (index + direction + polygon.Count) % polygon.Count;
        }
        return result;
    }

    private static double RouteCost(Point2 entry, Point2 exit, IReadOnlyList<Point2> arc, MapGenerationSettings settings)
    {
        var cost = Geometry2D.PolylineLength(arc) + entry.DistanceTo(arc[0]) + exit.DistanceTo(arc[^1]);
        foreach (var p in arc)
            if (p.X < 20 || p.Y < 20 || p.X > settings.WidthMeters - 20 || p.Y > settings.HeightMeters - 20) cost += 100000;
        return cost;
    }

    private static List<Point2> Chaikin(IReadOnlyList<Point2> points, int iterations)
    {
        var current = points.ToList();
        for (var iteration = 0; iteration < iterations; iteration++)
        {
            var next = new List<Point2> { current[0] };
            for (var i = 0; i < current.Count - 1; i++)
            {
                next.Add(Point2.Lerp(current[i], current[i + 1], 0.25));
                next.Add(Point2.Lerp(current[i], current[i + 1], 0.75));
            }
            next.Add(current[^1]);
            current = next;
        }
        return current;
    }

    private static List<Point2> Resample(IReadOnlyList<Point2> points, double spacing)
    {
        if (points.Count < 2) return points.ToList();
        var cumulative = Cumulative(points);
        var total = cumulative[^1];
        var count = Math.Max(1, (int)Math.Ceiling(total / spacing));
        var result = new List<Point2>(count + 1);
        for (var i = 0; i <= count; i++) result.Add(Locate(points, cumulative, total * i / count).Point);
        return result;
    }
}
