using CityMapGenerator.Geometry;
using CityMapGenerator.Models;

namespace CityMapGenerator.Generation;

internal sealed record CentralSquarePlan(CitySquare Square, Roundabout Roundabout, RoadDraft Ring);

internal static class CentralSquareGenerator
{
    public static CentralSquarePlan? Create(MapGenerationSettings settings, HydrologyQuery hydrology)
    {
        if (!settings.City.GenerateCentralSquare) return null;
        var origin = CityGeometry.Center(settings);
        var radius = settings.City.CentralRoundaboutRadiusMeters;
        foreach (var center in Candidates(origin, radius))
        {
            if (center.X < radius + 20 || center.Y < radius + 20 ||
                center.X > settings.WidthMeters - radius - 20 || center.Y > settings.HeightMeters - radius - 20) continue;
            var ring = Circle(center, radius, 72);
            if (ring.Any(p => hydrology.IsWater(p, settings.City.CollectorWidthMeters * 0.5 + 8))) continue;
            var square = new CitySquare
            {
                Id = 0, Kind = CitySquareKind.Central, Center = center,
                Boundary = new Polygon2(Circle(center, settings.City.CentralSquareRadiusMeters, 64)), RoundaboutId = 0
            };
            var roundabout = new Roundabout { Id = 0, Center = center, RadiusMeters = radius, SquareId = 0 };
            ring.Add(ring[0]);
            var draft = new RoadDraft(ring, RoadClass.Collector, settings.City.CollectorWidthMeters,
                CorridorId: 2000, DistrictId: -1, RoundaboutId: 0);
            return new CentralSquarePlan(square, roundabout, draft);
        }
        return null;
    }

    public static List<RoadDraft> ClipDrafts(IEnumerable<RoadDraft> source, CentralSquarePlan central) =>
        source.SelectMany(draft => ClipDraft(draft, central.Roundabout.Center, central.Roundabout.RadiusMeters)).ToList();

    private static IEnumerable<RoadDraft> ClipDraft(RoadDraft draft, Point2 center, double radius)
    {
        var result = new List<RoadDraft>();
        var current = new List<Point2>();
        for (var i = 0; i < draft.Points.Count - 1; i++)
        {
            var a = draft.Points[i];
            var b = draft.Points[i + 1];
            var cuts = new List<double> { 0, 1 };
            var direction = b - a;
            var offset = a - center;
            var qa = direction.LengthSquared;
            if (qa > 1e-10)
            {
                var qb = 2 * Point2.Dot(offset, direction);
                var qc = offset.LengthSquared - radius * radius;
                var discriminant = qb * qb - 4 * qa * qc;
                if (discriminant > 1e-8)
                {
                    var root = Math.Sqrt(discriminant);
                    var t0 = (-qb - root) / (2 * qa);
                    var t1 = (-qb + root) / (2 * qa);
                    if (t0 > 1e-7 && t0 < 1 - 1e-7) cuts.Add(t0);
                    if (t1 > 1e-7 && t1 < 1 - 1e-7) cuts.Add(t1);
                }
            }
            cuts.Sort();
            for (var j = 0; j < cuts.Count - 1; j++)
            {
                var t0 = cuts[j];
                var t1 = cuts[j + 1];
                if (t1 - t0 < 1e-7) continue;
                var start = Point2.Lerp(a, b, t0);
                var end = Point2.Lerp(a, b, t1);
                if (Point2.Lerp(a, b, (t0 + t1) * 0.5).DistanceTo(center) < radius + 0.25)
                {
                    Flush();
                    continue;
                }
                if (current.Count == 0 || current[^1].DistanceTo(start) > 0.01) current.Add(start);
                current.Add(end);
            }
        }
        Flush();
        return result;

        void Flush()
        {
            if (current.Count >= 2 && Geometry2D.PolylineLength(current) >= 24)
                result.Add(draft with { Points = new List<Point2>(current) });
            current = new List<Point2>();
        }
    }

    private static IEnumerable<Point2> Candidates(Point2 origin, double radius)
    {
        yield return origin;
        foreach (var distance in new[] { radius * 1.8, radius * 3.4 })
        for (var i = 0; i < 12; i++)
        {
            var angle = Math.PI * 2 * i / 12;
            yield return origin + new Point2(Math.Cos(angle), Math.Sin(angle)) * distance;
        }
    }

    private static List<Point2> Circle(Point2 center, double radius, int count)
    {
        var points = new List<Point2>(count);
        for (var i = 0; i < count; i++)
        {
            var angle = Math.PI * 2 * i / count;
            points.Add(center + new Point2(Math.Cos(angle), Math.Sin(angle)) * radius);
        }
        return points;
    }
}
