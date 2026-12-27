using CityMapGenerator.Core;
using CityMapGenerator.Geometry;
using CityMapGenerator.Models;

namespace CityMapGenerator.Generation;

internal sealed class HydrologyResult
{
    public required TerrainMesh Terrain { get; init; }
    public required List<WaterBody> WaterBodies { get; init; }
    public required Dictionary<int, double[]> RiverProfiles { get; init; }
}

internal static class HydrologyGenerator
{
    public static HydrologyResult Generate(TerrainMesh source, MapGenerationSettings settings, DeterministicRandom random, PerlinNoise noise)
    {
        var heights = source.Vertices.Select(v => v.Z).ToArray();
        var bodies = new List<WaterBody>();
        var profiles = new Dictionary<int, double[]>();
        var id = 0;

        for (var i = 0; i < settings.Hydrology.LakeCount; i++)
        {
            var center = FindLakeCenter(source, settings, random, bodies);
            var radius = random.Range(settings.Hydrology.LakeMinRadiusMeters, settings.Hydrology.LakeMaxRadiusMeters);
            var aspect = random.Range(0.65, 1.45);
            var rotation = random.Range(0, Math.PI * 2);
            var phase = random.Range(0, 100);
            var outline = new List<Point2>();
            const int outlinePoints = 48;
            for (var j = 0; j < outlinePoints; j++)
            {
                var angle = Math.PI * 2 * j / outlinePoints;
                var irregularity = 1 + 0.16 * noise.Noise(Math.Cos(angle) * 1.8 + phase, Math.Sin(angle) * 1.8 - phase)
                    + 0.05 * Math.Sin(angle * 5 + phase);
                var local = new Point2(Math.Cos(angle) * radius * aspect, Math.Sin(angle) * radius / aspect) * irregularity;
                outline.Add(center + local.Rotate(rotation));
            }

            var polygon = new Polygon2(outline);
            var level = source.HeightAt(center) - settings.Terrain.HeightAmplitudeMeters * 0.025;
            CarveLake(source, heights, polygon, center, radius * Math.Max(aspect, 1 / aspect), level, settings.Hydrology.LakeDepthMeters);
            bodies.Add(new WaterBody
            {
                Id = id++, Kind = WaterKind.Lake, WaterLevelMeters = level,
                AverageWidthMeters = radius * 2, Outline = polygon
            });
        }

        for (var i = 0; i < settings.Hydrology.RiverCount; i++)
        {
            var path = CreateRiverPath(source, settings, random, i);
            var width = settings.Hydrology.RiverWidthMeters * random.Range(0.8, 1.25);
            var profile = CreateRiverProfile(source, path, settings, random);
            CarveRiver(source, heights, path, profile, width, settings.Hydrology.RiverDepthMeters);
            var riverId = id++;
            profiles[riverId] = profile;
            bodies.Add(new WaterBody
            {
                Id = riverId, Kind = WaterKind.River, WaterLevelMeters = profile.Average(),
                AverageWidthMeters = width, Centerline = path, LevelProfile = profile
            });
        }

        var vertices = new Point3[source.Vertices.Length];
        for (var row = 0; row < source.Rows; row++)
        for (var column = 0; column < source.Columns; column++)
        {
            var index = row * source.Columns + column;
            vertices[index] = new Point3(column * source.SpacingX, row * source.SpacingY, heights[index]);
        }

        return new HydrologyResult
        {
            Terrain = TerrainGenerator.WithVertices(source, vertices), WaterBodies = bodies, RiverProfiles = profiles
        };
    }

    private static Point2 FindLakeCenter(TerrainMesh terrain, MapGenerationSettings settings, DeterministicRandom random, List<WaterBody> existing)
    {
        for (var attempt = 0; attempt < 100; attempt++)
        {
            var p = new Point2(random.Range(terrain.Width * 0.12, terrain.Width * 0.88), random.Range(terrain.Height * 0.12, terrain.Height * 0.88));
            if (existing.All(lake => lake.Outline!.Centroid().DistanceTo(p) > lake.AverageWidthMeters * 1.5))
                return p;
        }
        return new Point2(terrain.Width * random.Range(0.2, 0.8), terrain.Height * random.Range(0.2, 0.8));
    }

    private static List<Point2> CreateRiverPath(TerrainMesh terrain, MapGenerationSettings settings, DeterministicRandom random, int riverIndex)
    {
        var horizontal = riverIndex % 2 == 0;
        var controls = new List<Point2>();
        const int controlCount = 8;
        var phase = random.Range(0, Math.PI * 2);
        var lateralBase = random.Range(-0.18, 0.18);
        for (var i = 0; i < controlCount; i++)
        {
            var t = (double)i / (controlCount - 1);
            var meander = Math.Sin(t * Math.PI * random.Range(2.2, 3.4) + phase) * 0.10 + lateralBase;
            meander += random.Range(-0.035, 0.035);
            var x = horizontal ? t * terrain.Width : terrain.Width * Math.Clamp(0.5 + meander, 0.08, 0.92);
            var y = horizontal ? terrain.Height * Math.Clamp(0.5 + meander, 0.08, 0.92) : t * terrain.Height;
            controls.Add(new Point2(x, y));
        }
        return SampleCatmullRom(controls, 16);
    }

    private static double[] CreateRiverProfile(TerrainMesh terrain, IReadOnlyList<Point2> path, MapGenerationSettings settings, DeterministicRandom random)
    {
        var result = new double[path.Count];
        var start = terrain.HeightAt(path[0]) + settings.Terrain.HeightAmplitudeMeters * 0.08;
        var end = Math.Min(terrain.HeightAt(path[^1]), start - settings.Terrain.HeightAmplitudeMeters * 0.18);
        var previous = start;
        for (var i = 0; i < path.Count; i++)
        {
            var t = (double)i / (path.Count - 1);
            var target = start + (end - start) * t + random.Range(-0.025, 0.025);
            previous = Math.Min(previous, target);
            result[i] = previous;
        }
        return result;
    }

    private static void CarveLake(TerrainMesh terrain, double[] heights, Polygon2 polygon, Point2 center, double radius, double level, double depth)
    {
        var bounds = polygon.Bounds();
        var margin = Math.Max(terrain.SpacingX, terrain.SpacingY) * 2 + 25;
        var minColumn = Math.Max(0, (int)((bounds.MinX - margin) / terrain.SpacingX));
        var maxColumn = Math.Min(terrain.Columns - 1, (int)Math.Ceiling((bounds.MaxX + margin) / terrain.SpacingX));
        var minRow = Math.Max(0, (int)((bounds.MinY - margin) / terrain.SpacingY));
        var maxRow = Math.Min(terrain.Rows - 1, (int)Math.Ceiling((bounds.MaxY + margin) / terrain.SpacingY));
        for (var row = minRow; row <= maxRow; row++)
        for (var column = minColumn; column <= maxColumn; column++)
        {
            var p = new Point2(column * terrain.SpacingX, row * terrain.SpacingY);
            var distance = DistanceToPolygon(p, polygon);
            var inside = Geometry2D.Contains(polygon, p);
            var index = row * terrain.Columns + column;
            if (inside)
            {
                var depthFactor = Math.Clamp(1 - p.DistanceTo(center) / radius, 0, 1);
                heights[index] = level - depth * (0.35 + 0.65 * depthFactor);
            }
            else if (distance < margin)
            {
                var blend = 1 - SmoothStep(distance / margin);
                var bank = level + 1.2 + distance * 0.05;
                heights[index] = heights[index] * (1 - blend) + Math.Max(bank, Math.Min(heights[index], bank + 5)) * blend;
            }
        }
    }

    private static void CarveRiver(TerrainMesh terrain, double[] heights, IReadOnlyList<Point2> path, double[] profile, double width, double depth)
    {
        var halfWidth = width * 0.5;
        var influenceRadius = halfWidth * 3.5;
        for (var row = 0; row < terrain.Rows; row++)
        for (var column = 0; column < terrain.Columns; column++)
        {
            var p = new Point2(column * terrain.SpacingX, row * terrain.SpacingY);
            var best = double.PositiveInfinity;
            var level = profile[0];
            for (var i = 1; i < path.Count; i++)
            {
                var distance = Geometry2D.DistanceToSegment(p, path[i - 1], path[i], out var t);
                if (distance < best)
                {
                    best = distance;
                    level = profile[i - 1] + (profile[i] - profile[i - 1]) * t;
                }
            }
            if (best >= influenceRadius) continue;
            var index = row * terrain.Columns + column;
            if (best <= halfWidth)
            {
                heights[index] = level - depth + Math.Pow(best / halfWidth, 2) * depth * 0.7;
            }
            else
            {
                var blend = 1 - SmoothStep((best - halfWidth) / (influenceRadius - halfWidth));
                var bankTarget = level + 0.8 + (best - halfWidth) * 0.12;
                var carved = Math.Min(heights[index], bankTarget);
                heights[index] = heights[index] * (1 - blend) + carved * blend;
            }
        }
    }

    public static double DistanceToPolygon(Point2 p, Polygon2 polygon)
    {
        var distance = double.PositiveInfinity;
        for (var i = 0; i < polygon.Points.Count; i++)
            distance = Math.Min(distance, Geometry2D.DistanceToSegment(p, polygon.Points[i], polygon.Points[(i + 1) % polygon.Points.Count], out _));
        return distance;
    }

    private static List<Point2> SampleCatmullRom(IReadOnlyList<Point2> control, int subdivisions)
    {
        var result = new List<Point2>();
        for (var i = 0; i < control.Count - 1; i++)
        {
            var p0 = control[Math.Max(0, i - 1)];
            var p1 = control[i];
            var p2 = control[i + 1];
            var p3 = control[Math.Min(control.Count - 1, i + 2)];
            for (var j = 0; j < subdivisions; j++)
            {
                var t = (double)j / subdivisions;
                var t2 = t * t;
                var t3 = t2 * t;
                result.Add((p1 * 2 + (p2 - p0) * t + (p0 * 2 - p1 * 5 + p2 * 4 - p3) * t2 + (-p0 + p1 * 3 - p2 * 3 + p3) * t3) * 0.5);
            }
        }
        result.Add(control[^1]);
        return result;
    }

    private static double SmoothStep(double t)
    {
        t = Math.Clamp(t, 0, 1);
        return t * t * (3 - 2 * t);
    }
}

internal sealed class HydrologyQuery
{
    private readonly IReadOnlyList<WaterBody> _bodies;
    public HydrologyQuery(IReadOnlyList<WaterBody> bodies) => _bodies = bodies;

    public bool IsWater(Point2 point, double margin = 0)
    {
        foreach (var body in _bodies)
        {
            if (body.Kind == WaterKind.Lake)
            {
                if (Geometry2D.Contains(body.Outline!, point)) return true;
                if (margin > 0 && HydrologyGenerator.DistanceToPolygon(point, body.Outline!) <= margin) return true;
            }
            else if (Geometry2D.DistanceToPolyline(point, body.Centerline) <= body.AverageWidthMeters * 0.5 + margin)
                return true;
        }
        return false;
    }

    public bool IsLake(Point2 point, double margin = 0) => _bodies.Where(b => b.Kind == WaterKind.Lake).Any(body =>
        Geometry2D.Contains(body.Outline!, point) || margin > 0 && HydrologyGenerator.DistanceToPolygon(point, body.Outline!) <= margin);

    public bool IsRiver(Point2 point, double margin = 0) => _bodies.Where(b => b.Kind == WaterKind.River).Any(body =>
        Geometry2D.DistanceToPolyline(point, body.Centerline) <= body.AverageWidthMeters * 0.5 + margin);

    public WaterBody? WaterAt(Point2 point) => _bodies.FirstOrDefault(body => body.Kind == WaterKind.Lake
        ? Geometry2D.Contains(body.Outline!, point)
        : Geometry2D.DistanceToPolyline(point, body.Centerline) <= body.AverageWidthMeters * 0.5);
}
