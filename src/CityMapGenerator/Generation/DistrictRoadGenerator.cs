using CityMapGenerator.Core;
using CityMapGenerator.Geometry;
using CityMapGenerator.Models;

namespace CityMapGenerator.Generation;

internal static class DistrictRoadGenerator
{
    public static void Generate(List<RoadDraft> drafts, IReadOnlyList<District> districts, MapGenerationSettings settings,
        DeterministicRandom random, PerlinNoise noise, HydrologyQuery hydrology, double baseRotation)
    {
        foreach (var district in districts)
        {
            if (district.Layout == UrbanLayoutKind.RadialRing) AddRadial(drafts, districts, district, settings, random, hydrology, baseRotation);
            else
            {
                AddCurvedGrid(drafts, districts, district, settings, random, noise, hydrology, baseRotation);
                if (district.Layout == UrbanLayoutKind.DiagonalGrid) AddDiagonalAvenues(drafts, districts, district, settings, hydrology, baseRotation);
                if (district.Layout == UrbanLayoutKind.CurvilinearSuburb) AddCulDeSacs(drafts, districts, district, settings, random, hydrology);
            }
        }
    }

    private static void AddCurvedGrid(List<RoadDraft> drafts, IReadOnlyList<District> districts, District district, MapGenerationSettings settings,
        DeterministicRandom random, PerlinNoise noise, HydrologyQuery hydrology, double baseRotation)
    {
        var spacing = district.RoadSpacingMeters > 0 ? district.RoadSpacingMeters : (195 - settings.City.RoadDensity * 105) * district.Layout switch
        {
            UrbanLayoutKind.DiagonalGrid => 0.93,
            UrbanLayoutKind.Organic => 0.82,
            UrbanLayoutKind.CurvilinearSuburb => 1.22,
            UrbanLayoutKind.Linear => 1.12,
            _ => 1
        };
        var rotation = baseRotation + district.RotationRadians + (district.Layout == UrbanLayoutKind.DiagonalGrid ? Math.PI / 4 : 0);
        var extent = Math.Max(district.RadiusX, district.RadiusY) * 1.25;
        var line = 0;
        for (var axis = 0; axis < 2; axis++)
        for (var offset = -extent; offset <= extent; offset += spacing)
        {
            line++;
            var keep = district.Layout == UrbanLayoutKind.Organic ? 0.72 : district.Layout == UrbanLayoutKind.CurvilinearSuburb && axis == 1 ? 0.64 : 0.94;
            if (!random.Chance(keep * district.DevelopmentDensity)) continue;
            var collector = line % 4 == 0 || district.Layout == UrbanLayoutKind.Linear && axis == 0 && line % 2 == 0;
            var points = new List<Point2>();
            var phase = random.Range(0, Math.PI * 2);
            var samples = (int)Math.Ceiling(extent * 2.8 / 24);
            for (var j = 0; j <= samples; j++)
            {
                var along = -extent * 1.4 + extent * 2.8 * j / samples;
                var sideways = offset;
                if (district.Layout == UrbanLayoutKind.CurvilinearSuburb)
                    sideways += Math.Sin(along / extent * Math.PI * 1.4 + phase) * spacing * 0.48;
                var local = axis == 0 ? new Point2(along, sideways) : new Point2(sideways, along);
                var p = district.Center + local.Rotate(rotation);
                if (district.Layout == UrbanLayoutKind.Organic) p += noise.Warp(p, 420, 68) - p;
                else if (district.Layout != UrbanLayoutKind.CurvilinearSuburb) p += noise.Warp(p, 750, 9) - p;
                if (!DistrictPlanner.Contains(district, p, 1.04) || !CityGeometry.IsUrban(settings, p, 1.12) || OutsideMap(p, settings))
                {
                    Add(drafts, districts, points, collector, district, settings, hydrology);
                    points = new List<Point2>();
                }
                else points.Add(p);
            }
            Add(drafts, districts, points, collector, district, settings, hydrology);
        }
    }

    private static void AddRadial(List<RoadDraft> drafts, IReadOnlyList<District> districts, District district, MapGenerationSettings settings,
        DeterministicRandom random, HydrologyQuery hydrology, double baseRotation)
    {
        var spacing = district.RoadSpacingMeters > 0 ? district.RoadSpacingMeters : 115;
        var radius = Math.Min(district.RadiusX, district.RadiusY) * 1.1;
        var ringIndex = 0;
        for (var r = spacing; r < radius; r += spacing)
        {
            ringIndex++;
            var points = new List<Point2>();
            for (var i = 0; i <= 80; i++)
            {
                var angle = Math.PI * 2 * i / 80;
                var variation = 1 + Math.Sin(angle * 3 + r) * 0.025;
                points.Add(district.Center + new Point2(Math.Cos(angle) * r, Math.Sin(angle) * r * 0.92).Rotate(baseRotation) * variation);
            }
            Add(drafts, districts, points, ringIndex % 3 == 0, district, settings, hydrology);
        }
        var spokes = Math.Max(8, (int)(Math.PI * 2 * radius / (spacing * 3)));
        for (var i = 0; i < spokes; i++)
        {
            var angle = baseRotation + Math.PI * 2 * i / spokes + random.Range(-0.035, 0.035);
            var direction = new Point2(Math.Cos(angle), Math.Sin(angle));
            var points = new List<Point2>();
            for (var j = 0; j <= 40; j++) points.Add(district.Center + direction * (radius * j / 40));
            Add(drafts, districts, points, i % 4 == 0, district, settings, hydrology);
        }
    }

    private static void AddDiagonalAvenues(List<RoadDraft> drafts, IReadOnlyList<District> districts, District district, MapGenerationSettings settings,
        HydrologyQuery hydrology, double baseRotation)
    {
        var extent = Math.Max(district.RadiusX, district.RadiusY) * 1.25;
        for (var side = -1; side <= 1; side += 2)
        {
            var direction = new Point2(1, side).Normalized().Rotate(baseRotation + district.RotationRadians + Math.PI / 4);
            var points = new List<Point2>();
            for (var i = 0; i <= 90; i++) points.Add(district.Center + direction * (-extent + 2 * extent * i / 90));
            Add(drafts, districts, points, true, district, settings, hydrology);
        }
    }

    private static void AddCulDeSacs(List<RoadDraft> drafts, IReadOnlyList<District> districts, District district, MapGenerationSettings settings,
        DeterministicRandom random, HydrologyQuery hydrology)
    {
        var parents = drafts.Where(d => d.DistrictId == district.Id && d.Class == RoadClass.Local).ToArray();
        var count = Math.Min(10, parents.Length / 5);
        for (var i = 0; i < count; i++)
        {
            var parent = parents[random.Next(0, parents.Length)];
            var index = random.Next(1, parent.Points.Count - 1);
            var start = parent.Points[index];
            var tangent = (parent.Points[index + 1] - parent.Points[index - 1]).Normalized();
            var normal = tangent.Perpendicular() * (random.Chance(0.5) ? -1 : 1);
            var length = random.Range(65, 130);
            var end = start + normal * length + tangent * random.Range(-20, 20);
            var control = start + normal * length * 0.55 + tangent * random.Range(-12, 12);
            var points = new List<Point2>();
            for (var j = 0; j <= 10; j++)
            {
                var t = j / 10.0;
                points.Add(start * ((1 - t) * (1 - t)) + control * (2 * (1 - t) * t) + end * (t * t));
            }
            Add(drafts, districts, points, false, district, settings, hydrology);
        }
    }

    private static void Add(List<RoadDraft> drafts, IReadOnlyList<District> districts, List<Point2> points, bool collector, District district,
        MapGenerationSettings settings, HydrologyQuery hydrology)
    {
        var current = new List<Point2>();
        foreach (var point in points)
        {
            var belongsToDistrict = DistrictPlanner.Contains(district, point, 1.04) &&
                DistrictPlanner.Nearest(districts, point).Id == district.Id &&
                CityGeometry.IsUrban(settings, point, 1.12) && !OutsideMap(point, settings);
            if (belongsToDistrict) current.Add(point);
            else
            {
                Flush(current);
                current = new List<Point2>();
            }
        }
        Flush(current);

        void Flush(List<Point2> segment) => RoadNetworkGenerator.AddClippedDraft(drafts, segment,
            collector ? RoadClass.Collector : RoadClass.Local,
            collector ? settings.City.CollectorWidthMeters : settings.City.LocalRoadWidthMeters,
            false, hydrology, districtId: district.Id);
    }

    private static bool OutsideMap(Point2 p, MapGenerationSettings settings) => p.X < 8 || p.Y < 8 || p.X > settings.WidthMeters - 8 || p.Y > settings.HeightMeters - 8;
}
