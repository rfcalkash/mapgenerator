using CityMapGenerator.Geometry;
using CityMapGenerator.Models;

namespace CityMapGenerator.Generation;

internal static class BlockGenerator
{
    private sealed class HalfEdge
    {
        public required int RoadId { get; init; }
        public required int From { get; init; }
        public required int To { get; init; }
        public int Next { get; set; }
    }

    public static List<CityBlock> Generate(IReadOnlyList<RoadNode> nodes, IReadOnlyList<Road> roads,
        IReadOnlyList<District> districts, IReadOnlyList<WaterBody> water, MapGenerationSettings settings)
    {
        var nodeLookup = nodes.ToDictionary(n => n.Id);
        var edges = new List<HalfEdge>();
        foreach (var road in roads.Where(r => r.Level == 0 && !r.IsBridge && r.Class != RoadClass.Ramp))
        {
            edges.Add(new HalfEdge { RoadId = road.Id, From = road.FromNodeId, To = road.ToNodeId });
            edges.Add(new HalfEdge { RoadId = road.Id, From = road.ToNodeId, To = road.FromNodeId });
        }
        var outgoing = edges.Select((edge, index) => (edge, index)).GroupBy(x => x.edge.From)
            .ToDictionary(g => g.Key, g => g.OrderBy(x => Angle(nodeLookup[g.Key].Position, nodeLookup[x.edge.To].Position)).Select(x => x.index).ToArray());
        foreach (var (edge, index) in edges.Select((e, i) => (e, i)))
        {
            var list = outgoing[edge.To];
            var reverse = Array.FindIndex(list, id => edges[id].From == edge.To && edges[id].To == edge.From);
            edge.Next = list[(reverse - 1 + list.Length) % list.Length];
        }

        var visited = new bool[edges.Count];
        var blocks = new List<CityBlock>();
        var hydrology = new HydrologyQuery(water);
        var roadIndex = new RoadSpatialIndex(roads.Where(r => r.Level == 0 && !r.IsBridge && r.Class != RoadClass.Ramp));
        var fallbackClearance = roads.Where(r => r.Level == 0 && !r.IsBridge && r.Class != RoadClass.Ramp)
            .Max(r => RoadClearance(r, settings));
        for (var start = 0; start < edges.Count; start++)
        {
            if (visited[start]) continue;
            var current = start;
            var face = new List<int>();
            var roadIds = new List<int>();
            for (var guard = 0; guard < 2000; guard++)
            {
                if (visited[current]) break;
                visited[current] = true;
                face.Add(edges[current].From);
                roadIds.Add(edges[current].RoadId);
                current = edges[current].Next;
                if (current == start) break;
            }
            if (current != start || face.Count < 3) continue;
            var points = Simplify(face.Select(id => nodeLookup[id].Position).ToList());
            if (points.Count < 3) continue;
            var polygon = new Polygon2(points);
            var area = polygon.SignedArea();
            if (area < 2800 || area > 180000 || points.Count > 48) continue;
            var centroid = polygon.Centroid();
            if (!CityGeometry.IsUrban(settings, centroid, 1.12) || hydrology.IsWater(centroid, 5)) continue;
            var district = DistrictPlanner.Nearest(districts, centroid);
            if (district.Layout == UrbanLayoutKind.DiagonalGrid) polygon = Chamfer(polygon, 11.5);
            var buildable = OffsetPolygon(polygon, edge => EdgeClearance(polygon, edge, roadIndex, settings, fallbackClearance));
            buildable ??= OffsetPolygon(polygon, _ => fallbackClearance);
            if (buildable is null || buildable.Area() < 1200) continue;
            var courtyardDepth = district.Layout switch
            {
                UrbanLayoutKind.CurvilinearSuburb => 17,
                UrbanLayoutKind.Organic => 19,
                UrbanLayoutKind.DiagonalGrid => 25,
                _ => 22
            };
            var courtyard = OffsetPolygon(buildable, _ => courtyardDepth);
            if (courtyard is not null && courtyard.Area() < 500) courtyard = null;
            blocks.Add(new CityBlock
            {
                Id = blocks.Count, Boundary = polygon, BuildableBoundary = buildable,
                DistrictId = district.Id, Layout = district.Layout, Courtyard = courtyard
            });
        }
        return blocks;
    }

    private static List<Point2> Simplify(IReadOnlyList<Point2> source)
    {
        var result = new List<Point2>();
        foreach (var p in source)
            if (result.Count == 0 || result[^1].DistanceTo(p) > 0.5) result.Add(p);
        for (var i = result.Count - 1; i >= 0 && result.Count > 3; i--)
        {
            var previous = result[(i - 1 + result.Count) % result.Count];
            var current = result[i];
            var next = result[(i + 1) % result.Count];
            if (Geometry2D.DistanceToSegment(current, previous, next, out _) < 0.65) result.RemoveAt(i);
        }
        return result;
    }

    private static Polygon2 Chamfer(Polygon2 polygon, double distance)
    {
        var result = new List<Point2>();
        for (var i = 0; i < polygon.Points.Count; i++)
        {
            var previous = polygon.Points[(i - 1 + polygon.Points.Count) % polygon.Points.Count];
            var current = polygon.Points[i];
            var next = polygon.Points[(i + 1) % polygon.Points.Count];
            var firstLength = Math.Min(distance, current.DistanceTo(previous) * 0.22);
            var secondLength = Math.Min(distance, current.DistanceTo(next) * 0.22);
            result.Add(current + (previous - current).Normalized() * firstLength);
            result.Add(current + (next - current).Normalized() * secondLength);
        }
        return new Polygon2(result);
    }

    private static Polygon2? OffsetPolygon(Polygon2 polygon, Func<int, double> clearances)
    {
        var points = polygon.Points;
        if (points.Count < 3) return null;
        if (polygon.SignedArea() < 0) points = points.Reverse().ToArray();
        var offsetLines = new List<(Point2 A, Point2 B)>();
        for (var i = 0; i < points.Count; i++)
        {
            var a = points[i];
            var b = points[(i + 1) % points.Count];
            var normal = (b - a).Normalized().Perpendicular();
            var distance = clearances(i);
            offsetLines.Add((a + normal * distance, b + normal * distance));
        }
        var result = new List<Point2>();
        for (var i = 0; i < points.Count; i++)
        {
            var previous = offsetLines[(i - 1 + points.Count) % points.Count];
            var current = offsetLines[i];
            var r = previous.B - previous.A;
            var s = current.B - current.A;
            var denominator = Point2.Cross(r, s);
            if (Math.Abs(denominator) > 1e-8)
            {
                var t = Point2.Cross(current.A - previous.A, s) / denominator;
                result.Add(previous.A + r * t);
            }
            else result.Add(current.A);
        }
        var candidate = new Polygon2(result);
        if (candidate.SignedArea() <= 0 || result.Any(p => !Geometry2D.Contains(polygon, p))) return null;
        return candidate;
    }

    private static double EdgeClearance(Polygon2 polygon, int edge, RoadSpatialIndex roadIndex,
        MapGenerationSettings settings, double fallback)
    {
        var a = polygon.Points[edge];
        var b = polygon.Points[(edge + 1) % polygon.Points.Count];
        var road = roadIndex.Nearest((a + b) * 0.5, 30).Road;
        return road is null ? fallback : RoadClearance(road, settings);
    }

    private static double RoadClearance(Road road, MapGenerationSettings settings)
    {
        var sidewalk = settings.City.GenerateSidewalks && !road.IsBridge && road.Class is not RoadClass.Arterial and not RoadClass.Ramp
            ? 0.2 + settings.City.SidewalkWidthMeters
            : 0;
        return road.WidthMeters * 0.5 + sidewalk + 0.7;
    }

    private static double Angle(Point2 from, Point2 to) => Math.Atan2(to.Y - from.Y, to.X - from.X);
}
