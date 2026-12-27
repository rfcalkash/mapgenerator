using CityMapGenerator.Core;
using CityMapGenerator.Geometry;
using CityMapGenerator.Models;

namespace CityMapGenerator.Generation;

internal static class LandscapeGenerator
{
    public static void GenerateParks(CityMap map, DeterministicRandom random, PerlinNoise noise)
    {
        var settings = map.Settings;
        var roads = new RoadSpatialIndex(map.Roads);
        var water = new HydrologyQuery(map.WaterBodies);
        var center = CityGeometry.Center(settings);
        var radius = CityGeometry.UrbanRadius(settings);
        var attempts = settings.Landscape.ParkCount * 80;
        for (var attempt = 0; attempt < attempts && map.LandUseAreas.Count(a => a.Kind == LandUseKind.Park) < settings.Landscape.ParkCount; attempt++)
        {
            var angle = random.Range(0, Math.PI * 2);
            var distance = Math.Sqrt(random.NextDouble()) * radius * 0.92;
            var parkCenter = center + new Point2(Math.Cos(angle), Math.Sin(angle)) * distance;
            var parkRadius = random.Range(45, 115) * (0.75 + settings.Population / 100000.0);
            parkRadius = Math.Clamp(parkRadius, 40, 145);
            if (water.IsWater(parkCenter, parkRadius * 0.4)) continue;
            if (map.Squares.Any(square => square.Center.DistanceTo(parkCenter) < parkRadius + 70)) continue;
            if (map.Waterfronts.Any(front => Geometry2D.Contains(front.Footprint, parkCenter))) continue;
            if (roads.Nearest(parkCenter, 180).Distance < parkRadius * 0.85) continue;
            if (map.LandUseAreas.Any(p => p.Boundary.Centroid().DistanceTo(parkCenter) < (Math.Sqrt(p.Boundary.Area() / Math.PI) + parkRadius) * 1.1)) continue;
            var polygon = IrregularBlob(parkCenter, parkRadius, random.Range(0.75, 1.25), 24, noise, random.Range(0, 100));
            if (polygon.Points.Any(p => water.IsWater(p, 4) || roads.Nearest(p, 30).Distance < 5)) continue;
            if (map.Waterfronts.Any(front => Geometry2D.PolygonsOverlap(front.Footprint, polygon))) continue;
            map.LandUseAreas.Add(new LandUseArea
            {
                Id = map.LandUseAreas.Count, Kind = LandUseKind.Park, Boundary = polygon, TreeDensityPerHectare = random.Range(45, 100)
            });
        }
    }

    public static void GenerateNaturalAreasAndFurniture(CityMap map, DeterministicRandom random, PerlinNoise noise)
    {
        GenerateNaturalAreas(map, random, noise);
        if (map.Settings.Landscape.GenerateStreetFurniture)
            GenerateFurniture(map, random, noise);
    }

    private static void GenerateNaturalAreas(CityMap map, DeterministicRandom random, PerlinNoise noise)
    {
        var settings = map.Settings;
        var water = new HydrologyQuery(map.WaterBodies);
        var targetCount = (int)(settings.WidthMeters * settings.HeightMeters * settings.Landscape.ForestCoverage / 230000.0);
        for (var i = 0; i < targetCount * 4 && map.LandUseAreas.Count(a => a.Kind == LandUseKind.Forest) < targetCount; i++)
        {
            var center = new Point2(random.Range(0, settings.WidthMeters), random.Range(0, settings.HeightMeters));
            if (CityGeometry.NormalizedDistance(settings, center) < random.Range(0.82, 1.12) || water.IsWater(center, 120)) continue;
            var radius = random.Range(150, 360);
            if (center.X < radius * 0.3 || center.Y < radius * 0.3 || center.X > settings.WidthMeters - radius * 0.3 || center.Y > settings.HeightMeters - radius * 0.3) continue;
            var polygon = IrregularBlob(center, radius, random.Range(0.7, 1.5), 20, noise, random.Range(0, 100));
            map.LandUseAreas.Add(new LandUseArea
            {
                Id = map.LandUseAreas.Count, Kind = LandUseKind.Forest, Boundary = polygon, TreeDensityPerHectare = random.Range(350, 850)
            });
        }

        var fieldCount = Math.Max(4, targetCount / 5);
        for (var i = 0; i < fieldCount; i++)
        {
            var center = new Point2(random.Range(100, settings.WidthMeters - 100), random.Range(100, settings.HeightMeters - 100));
            if (CityGeometry.NormalizedDistance(settings, center) < 1.05 || water.IsWater(center, 80)) continue;
            var size = new Point2(random.Range(180, 420), random.Range(150, 350));
            var polygon = Geometry2D.Rectangle(center, new Point2(1, random.Range(-0.3, 0.3)), size.X, size.Y);
            map.LandUseAreas.Add(new LandUseArea
            {
                Id = map.LandUseAreas.Count, Kind = random.Chance(0.65) ? LandUseKind.Agriculture : LandUseKind.Meadow,
                Boundary = polygon, TreeDensityPerHectare = 0
            });
        }
    }

    private static void GenerateFurniture(CityMap map, DeterministicRandom random, PerlinNoise noise)
    {
        var settings = map.Settings;
        foreach (var road in map.Roads)
        {
            if (road.IsBridge || road.Class == RoadClass.Ramp || !CityGeometry.IsUrban(settings, road.Centerline.Evaluate(0.5), 1.05)) continue;
            var length = road.Centerline.ApproximateLength(4);
            var tangent = road.Centerline.Tangent(0.5);
            var normal = tangent.Perpendicular();
            var p = road.Centerline.Evaluate(random.Range(0.2, 0.8));
            var side = random.Chance(0.5) ? -1 : 1;
            if (random.Chance(length / settings.Landscape.StreetLightSpacingMeters))
                AddObject(map, UrbanObjectKind.StreetLight, p + normal * side * (road.WidthMeters * 0.5 + 0.7), Math.Atan2(tangent.Y, tangent.X), 0.25);
            if (road.Class != RoadClass.Arterial && random.Chance(length / settings.Landscape.StreetTreeSpacingMeters))
                AddObject(map, UrbanObjectKind.Tree, p + normal * side * (road.WidthMeters * 0.5 + settings.City.SidewalkWidthMeters + 1.2), random.Range(0, Math.PI * 2), random.Range(2.2, 4.2));
            if (road.Class == RoadClass.Collector && random.Chance(length / 520))
                AddObject(map, UrbanObjectKind.BusStop, p + normal * side * (road.WidthMeters * 0.5 + 2.2), Math.Atan2(tangent.Y, tangent.X), 2.0);
        }

        foreach (var park in map.LandUseAreas.Where(a => a.Kind == LandUseKind.Park))
        {
            var center = park.Boundary.Centroid();
            var area = park.Boundary.Area();
            var trees = Math.Clamp((int)(area / 550), 4, 45);
            for (var i = 0; i < trees; i++)
            {
                var angle = random.Range(0, Math.PI * 2);
                var distance = Math.Sqrt(random.NextDouble()) * Math.Sqrt(area / Math.PI) * 0.85;
                var p = center + new Point2(Math.Cos(angle), Math.Sin(angle)) * distance;
                if (Geometry2D.Contains(park.Boundary, p)) AddObject(map, UrbanObjectKind.Tree, p, random.Range(0, Math.PI * 2), random.Range(2.5, 5), park.Id);
            }
            for (var i = 0; i < Math.Clamp(area / 1800, 2, 10); i++)
            {
                var p = center + new Point2(random.Range(-25, 25), random.Range(-25, 25));
                if (Geometry2D.Contains(park.Boundary, p)) AddObject(map, UrbanObjectKind.Bench, p, random.Range(0, Math.PI * 2), 0.8, park.Id);
            }
            AddObject(map, UrbanObjectKind.FlowerBed, center, 0, 3.5, park.Id);
            if (area > 6000) AddObject(map, UrbanObjectKind.Playground, center + new Point2(18, 8), 0, 7, park.Id);
            if (area > 9000 && random.Chance(0.5)) AddObject(map, UrbanObjectKind.Fountain, center + new Point2(-14, 12), 0, 4.5, park.Id);
        }

        foreach (var courtyard in map.LandUseAreas.Where(a => a.Kind == LandUseKind.Courtyard))
        {
            var center = courtyard.Boundary.Centroid();
            var area = courtyard.Boundary.Area();
            if (random.Chance(Math.Clamp(area / 3000, 0.25, 1))) AddObject(map, UrbanObjectKind.Tree, center, random.Range(0, Math.PI * 2), 2.8, courtyard.Id);
            if (area > 900) AddObject(map, UrbanObjectKind.Bench, center + new Point2(5, 2), random.Range(0, Math.PI * 2), 0.8, courtyard.Id);
            if (area > 1800 && random.Chance(0.22)) AddObject(map, UrbanObjectKind.Playground, center + new Point2(-6, 4), 0, 5, courtyard.Id);
            if (area > 1200 && random.Chance(0.28))
            {
                var parking = Geometry2D.Rectangle(center + new Point2(7, -5), new Point2(1, 0), 12, 6);
                AddObject(map, UrbanObjectKind.ParkingLot, parking.Centroid(), 0, 7, courtyard.Id, parking);
            }
        }

        foreach (var square in map.Squares)
        {
            var plaza = map.LandUseAreas.FirstOrDefault(area => area.Kind == LandUseKind.Plaza && ReferenceEquals(area.Boundary, square.Boundary));
            var radius = square.Boundary.Points.Max(p => p.DistanceTo(square.Center));
            AddObject(map, UrbanObjectKind.Monument, square.Center, random.Range(0, Math.PI * 2), 3.5, plaza?.Id);
            for (var i = 0; i < 12; i++)
            {
                var angle = Math.PI * 2 * i / 12;
                var direction = new Point2(Math.Cos(angle), Math.Sin(angle));
                AddObject(map, UrbanObjectKind.Tree, square.Center + direction * radius * 0.78, angle, 3.0, plaza?.Id);
                if (i % 2 == 0)
                    AddObject(map, UrbanObjectKind.Bench, square.Center + direction * radius * 0.56, angle, 0.8, plaza?.Id);
            }
            AddObject(map, UrbanObjectKind.FlowerBed, square.Center + new Point2(radius * 0.32, 0), 0, 3, plaza?.Id);
        }

        foreach (var front in map.Waterfronts)
        {
            var body = map.WaterBodies.First(water => water.Id == front.WaterBodyId);
            var length = Geometry2D.PolylineLength(front.Promenade);
            var index = 0;
            for (var distance = 24.0; distance < length; distance += 48, index++)
            {
                var p = PointAlong(front.Promenade, distance);
                var tangent = (PointAlong(front.Promenade, Math.Min(length, distance + 1)) - PointAlong(front.Promenade, Math.Max(0, distance - 1))).Normalized();
                var inland = body.Kind == WaterKind.Lake ? (p - body.Outline!.Centroid()).Normalized() : tangent.Perpendicular() * front.Side;
                var position = p + inland * settings.City.WaterfrontWidthMeters * 0.28;
                AddObject(map, index % 2 == 0 ? UrbanObjectKind.Bench : UrbanObjectKind.StreetLight,
                    position, Math.Atan2(tangent.Y, tangent.X), index % 2 == 0 ? 0.8 : 0.25);
                if (index % 2 == 0) AddObject(map, UrbanObjectKind.Tree, position + inland * 1.5, random.Range(0, Math.PI * 2), 2.8);
            }
        }

        foreach (var building in map.Buildings.Where(b => b.Usage is BuildingUsage.Commercial or BuildingUsage.Industrial).Take(18))
        {
            var center = building.Footprint.Centroid();
            var offset = building.Footprint.Points[0].DistanceTo(center) + 8;
            var parkingCenter = center + new Point2(offset, 0);
            var parking = Geometry2D.Rectangle(parkingCenter, new Point2(1, 0), 18, 10);
            AddObject(map, UrbanObjectKind.ParkingLot, parkingCenter, 0, 10, footprint: parking);
        }
    }

    private static Point2 PointAlong(IReadOnlyList<Point2> line, double target)
    {
        var traversed = 0.0;
        for (var i = 1; i < line.Count; i++)
        {
            var length = line[i - 1].DistanceTo(line[i]);
            if (traversed + length >= target && length > 1e-8)
                return Point2.Lerp(line[i - 1], line[i], (target - traversed) / length);
            traversed += length;
        }
        return line[^1];
    }

    private static void AddObject(CityMap map, UrbanObjectKind kind, Point2 position, double rotation, double radius, int? parentAreaId = null, Polygon2? footprint = null)
    {
        map.UrbanObjects.Add(new UrbanObject
        {
            Id = map.UrbanObjects.Count, Kind = kind, Position = position, RotationRadians = rotation,
            FootprintRadiusMeters = radius, ParentAreaId = parentAreaId, Footprint = footprint
        });
    }

    private static Polygon2 IrregularBlob(Point2 center, double radius, double aspect, int count, PerlinNoise noise, double phase)
    {
        var points = new List<Point2>();
        for (var i = 0; i < count; i++)
        {
            var angle = Math.PI * 2 * i / count;
            var variation = 1 + noise.Noise(Math.Cos(angle) * 2 + phase, Math.Sin(angle) * 2 - phase) * 0.20;
            points.Add(center + new Point2(Math.Cos(angle) * radius * aspect, Math.Sin(angle) * radius / aspect) * variation);
        }
        return new Polygon2(points);
    }
}
