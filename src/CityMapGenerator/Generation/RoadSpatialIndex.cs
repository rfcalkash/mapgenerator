using CityMapGenerator.Geometry;
using CityMapGenerator.Models;

namespace CityMapGenerator.Generation;

internal sealed class RoadSpatialIndex
{
    private const double CellSize = 90;
    private readonly Dictionary<(long, long), List<Entry>> _cells = new();

    public RoadSpatialIndex(IEnumerable<Road> roads)
    {
        foreach (var road in roads)
        {
            var points = road.Centerline.Sample(4);
            for (var i = 1; i < points.Count; i++) Add(new Entry(points[i - 1], points[i], road));
        }
    }

    public RoadDistance Nearest(Point2 point, double maxDistance = 100)
    {
        var center = Cell(point);
        var range = Math.Max(1, (int)Math.Ceiling(maxDistance / CellSize));
        var best = double.PositiveInfinity;
        Road? nearest = null;
        for (var x = center.Item1 - range; x <= center.Item1 + range; x++)
        for (var y = center.Item2 - range; y <= center.Item2 + range; y++)
        {
            if (!_cells.TryGetValue((x, y), out var entries)) continue;
            foreach (var entry in entries)
            {
                var distance = Geometry2D.DistanceToSegment(point, entry.A, entry.B, out _);
                if (distance < best)
                {
                    best = distance;
                    nearest = entry.Road;
                }
            }
        }
        return new RoadDistance(best, nearest);
    }

    public IReadOnlyList<Road> RoadsWithin(Point2 point, double maxDistance)
    {
        var center = Cell(point);
        var range = Math.Max(1, (int)Math.Ceiling(maxDistance / CellSize));
        var seen = new HashSet<int>();
        var result = new List<Road>();
        for (var x = center.Item1 - range; x <= center.Item1 + range; x++)
        for (var y = center.Item2 - range; y <= center.Item2 + range; y++)
        {
            if (!_cells.TryGetValue((x, y), out var entries)) continue;
            foreach (var entry in entries)
            {
                if (seen.Add(entry.Road.Id) && Geometry2D.DistanceToSegment(point, entry.A, entry.B, out _) <= maxDistance)
                    result.Add(entry.Road);
            }
        }
        return result;
    }

    private void Add(Entry entry)
    {
        var minX = (long)Math.Floor(Math.Min(entry.A.X, entry.B.X) / CellSize);
        var maxX = (long)Math.Floor(Math.Max(entry.A.X, entry.B.X) / CellSize);
        var minY = (long)Math.Floor(Math.Min(entry.A.Y, entry.B.Y) / CellSize);
        var maxY = (long)Math.Floor(Math.Max(entry.A.Y, entry.B.Y) / CellSize);
        for (var x = minX; x <= maxX; x++)
        for (var y = minY; y <= maxY; y++)
        {
            if (!_cells.TryGetValue((x, y), out var list)) _cells[(x, y)] = list = new List<Entry>();
            list.Add(entry);
        }
    }

    private static (long, long) Cell(Point2 p) => ((long)Math.Floor(p.X / CellSize), (long)Math.Floor(p.Y / CellSize));
    private sealed record Entry(Point2 A, Point2 B, Road Road);
}

internal readonly record struct RoadDistance(double Distance, Road? Road);
