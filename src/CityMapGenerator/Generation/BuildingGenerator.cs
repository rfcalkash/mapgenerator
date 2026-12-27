using CityMapGenerator.Core;
using CityMapGenerator.Geometry;
using CityMapGenerator.Models;

namespace CityMapGenerator.Generation;

internal static class BuildingGenerator
{
    public static void Generate(CityMap map, DeterministicRandom random)
    {
        var settings = map.Settings;
        var hydrology = new HydrologyQuery(map.WaterBodies);
        var roadIndex = new RoadSpatialIndex(map.Roads);
        var footprints = new List<Polygon2>();
        var reservedAreas = map.LandUseAreas.Where(a => a.Kind is LandUseKind.Park or LandUseKind.Sports or LandUseKind.Plaza).ToArray();

        foreach (var block in map.CityBlocks)
        {
            var district = map.Districts[block.DistrictId];
            var blockCenter = block.BuildableBoundary.Centroid();
            var context = DevelopmentContext.For(settings, district, blockCenter);
            if (reservedAreas.Any(park => Geometry2D.Contains(park.Boundary, blockCenter))) continue;
            var initialBuildingCount = map.Buildings.Count;
            var points = block.BuildableBoundary.SignedArea() >= 0 ? block.BuildableBoundary.Points.ToArray() : block.BuildableBoundary.Points.Reverse().ToArray();
            for (var edgeIndex = 0; edgeIndex < points.Length; edgeIndex++)
            {
                var edgeStart = points[edgeIndex];
                var edgeEnd = points[(edgeIndex + 1) % points.Length];
                var edge = edgeEnd - edgeStart;
                var length = edge.Length;
                if (length < 11) continue;
                var direction = edge / length;
                var inward = direction.Perpendicular();
                var profile = DevelopmentProfile.For(block.Layout, settings, context);
                var count = Math.Max(1, (int)Math.Round(length / profile.TargetFrontage));
                var frontage = length / count;
                for (var lot = 0; lot < count; lot++)
                {
                    if (!random.Chance(settings.City.BuildingDensity * district.DevelopmentDensity * profile.Occupancy)) continue;
                    var sideGap = profile.SideGap;
                    var a = edgeStart + direction * (lot * frontage + sideGap * 0.5);
                    var b = edgeStart + direction * ((lot + 1) * frontage - sideGap * 0.5);
                    if (a.DistanceTo(b) < 7) continue;
                    var depth = random.Range(profile.MinParcelDepth, profile.MaxParcelDepth);
                    var parcelPolygon = new Polygon2(new[] { a, b, b + inward * depth, a + inward * depth });
                    if (parcelPolygon.Points.Any(p => !Geometry2D.Contains(block.BuildableBoundary, p) || hydrology.IsWater(p, 2))) continue;
                    if (map.Waterfronts.Any(front => Geometry2D.PolygonsOverlap(front.Footprint, parcelPolygon))) continue;
                    if (OverlapsRoadCorridor(parcelPolygon, roadIndex, settings)) continue;
                    var setback = random.Range(profile.MinSetback, profile.MaxSetback);
                    var buildingDepth = depth - setback - profile.RearYard;
                    var buildingFrontage = a.DistanceTo(b) - profile.BuildingSideInset * 2;
                    if (buildingDepth < 7 || buildingFrontage < 7) continue;
                    var frontA = a + inward * setback + direction * profile.BuildingSideInset;
                    var frontB = b + inward * setback - direction * profile.BuildingSideInset;
                    var footprint = new Polygon2(new[]
                    {
                        frontA, frontB, frontB + inward * buildingDepth, frontA + inward * buildingDepth
                    });
                    var center = footprint.Centroid();
                    if (footprint.Points.Any(p => !Geometry2D.Contains(block.BuildableBoundary, p) || !InsideMap(p, settings, 3) || hydrology.IsWater(p, 2))) continue;
                    if (map.Terrain.SlopeAt(center) > settings.City.MaxBuildingSlope) continue;
                    if (OverlapsRoadCorridor(footprint, roadIndex, settings)) continue;
                    if (reservedAreas.Any(area => Geometry2D.PolygonsOverlap(area.Boundary, footprint))) continue;
                    if (map.Waterfronts.Any(front => Geometry2D.PolygonsOverlap(front.Footprint, footprint))) continue;
                    if (footprints.Any(existing => existing.Bounds().Intersects(footprint.Bounds(), 0.5) && Geometry2D.PolygonsOverlap(existing, footprint))) continue;

                    var parcelId = map.Parcels.Count;
                    var roadId = roadIndex.Nearest((a + b) * 0.5, 80).Road?.Id ?? -1;
                    map.Parcels.Add(new Parcel { Id = parcelId, Boundary = parcelPolygon, BlockId = block.Id, FrontageRoadId = roadId });
                    var buildingId = map.Buildings.Count;
                    var floors = GenerateFloors(settings, block.Layout, context, center, random);
                    map.Buildings.Add(new Building
                    {
                        Id = buildingId, ParcelId = parcelId, Footprint = footprint, Floors = floors,
                        HeightMeters = floors * settings.Buildings.FloorHeightMeters,
                        GroundElevationMeters = footprint.Points.Min(p => map.Terrain.HeightAt(p)),
                        Usage = GenerateUsage(settings, center, context, random),
                        Roof = floors <= 3 && random.Chance(0.82) ? RoofKind.Pitched : random.Chance(0.15) ? RoofKind.Hipped : RoofKind.Flat,
                        FrontageStart = frontA, FrontageEnd = frontB, SetbackMeters = setback
                    });
                    map.Parcels[parcelId].BuildingId = buildingId;
                    footprints.Add(footprint);
                }
            }

            if (block.Courtyard is not null && map.Buildings.Count > initialBuildingCount)
                map.LandUseAreas.Add(new LandUseArea
                {
                    Id = map.LandUseAreas.Count, Kind = LandUseKind.Courtyard, Boundary = block.Courtyard,
                    TreeDensityPerHectare = block.Layout == UrbanLayoutKind.CurvilinearSuburb ? 80 : 35
                });
        }
        CalibratePopulation(map);
    }

    private static int GenerateFloors(MapGenerationSettings settings, UrbanLayoutKind layout, DevelopmentContext context,
        Point2 center, DeterministicRandom random)
    {
        var baseline = layout switch
        {
            UrbanLayoutKind.DiagonalGrid => Math.Max(4.5, settings.Buildings.AverageFloors * 1.1),
            UrbanLayoutKind.CurvilinearSuburb => 2.2,
            UrbanLayoutKind.Organic => 2.8,
            _ => 2.4 + settings.Buildings.AverageFloors * 0.18
        };
        var mean = baseline + context.LargeLot * (layout == UrbanLayoutKind.CurvilinearSuburb ? 7.5 : 8.5)
            + CityGeometry.Urbanity(settings, center) * 1.1;
        var floors = (int)Math.Round(Math.Max(1, mean + random.NextGaussian() * mean * 0.18));
        if (context.Skyline > 0.82 && random.Chance(0.42))
            floors = (int)(settings.Buildings.MaxFloors * random.Range(0.72, 1));
        var layoutMaximum = layout == UrbanLayoutKind.CurvilinearSuburb && context.Skyline < 0.55
            ? 3
            : settings.Buildings.MaxFloors;
        return Math.Clamp(floors, 1, layoutMaximum);
    }

    private static BuildingUsage GenerateUsage(MapGenerationSettings settings, Point2 center, DevelopmentContext context, DeterministicRandom random)
    {
        var urbanity = CityGeometry.Urbanity(settings, center);
        var edge = CityGeometry.NormalizedDistance(settings, center);
        var roll = random.NextDouble();
        if (edge > 0.78 && roll < 0.08) return BuildingUsage.Industrial;
        if (context.Skyline > 0.72)
        {
            if (roll < 0.07) return BuildingUsage.Civic;
            if (roll < 0.30) return BuildingUsage.Commercial;
            if (roll < 0.54) return BuildingUsage.MixedUse;
            return BuildingUsage.Residential;
        }
        if (roll < 0.025) return BuildingUsage.Civic;
        if (roll < 0.04 + urbanity * 0.13) return BuildingUsage.Commercial;
        if (roll < 0.15 + urbanity * 0.35) return BuildingUsage.MixedUse;
        return BuildingUsage.Residential;
    }

    private static bool OverlapsRoadCorridor(Polygon2 polygon, RoadSpatialIndex roadIndex, MapGenerationSettings settings)
    {
        var centroid = polygon.Centroid();
        foreach (var road in roadIndex.RoadsWithin(centroid, 60))
        {
            if (road.Level != 0 || road.IsBridge) continue;
            var sidewalk = settings.City.GenerateSidewalks && road.Class is not RoadClass.Arterial and not RoadClass.Ramp
                ? 0.2 + settings.City.SidewalkWidthMeters
                : 0;
            var required = road.WidthMeters * 0.5 + sidewalk;
            if (DistanceToPolygon(road.Centerline.Sample(8), polygon) + 0.02 < required) return true;
        }
        return false;
    }

    private static double DistanceToPolygon(IReadOnlyList<Point2> line, Polygon2 polygon)
    {
        if (line.Any(point => Geometry2D.Contains(polygon, point))) return 0;
        var best = double.PositiveInfinity;
        for (var i = 1; i < line.Count; i++)
        for (var j = 0; j < polygon.Points.Count; j++)
            best = Math.Min(best, SegmentDistance(line[i - 1], line[i], polygon.Points[j], polygon.Points[(j + 1) % polygon.Points.Count]));
        return best;
    }

    private static double SegmentDistance(Point2 a, Point2 b, Point2 c, Point2 d)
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

    private static double PointSegmentDistance(Point2 point, Point2 a, Point2 b)
    {
        var direction = b - a;
        var lengthSquared = direction.LengthSquared;
        var t = lengthSquared < 1e-12 ? 0 : Math.Clamp(Point2.Dot(point - a, direction) / lengthSquared, 0, 1);
        return point.DistanceTo(a + direction * t);
    }

    private static bool InsideMap(Point2 p, MapGenerationSettings settings, double margin) =>
        p.X >= margin && p.Y >= margin && p.X <= settings.WidthMeters - margin && p.Y <= settings.HeightMeters - margin;

    private static void CalibratePopulation(CityMap map)
    {
        var settings = map.Settings;
        var current = EstimateResidents(map);
        if (current < settings.Population * 0.985)
        {
            var candidates = map.Buildings.Select(building => (Building: building, Gain: FloorGain(building)))
                .Where(candidate => candidate.Gain > 0 && candidate.Building.Floors < settings.Buildings.MaxFloors)
                .OrderByDescending(candidate => SkylineScore(map, candidate.Building) * 2 + UsageFactor(candidate.Building.Usage))
                .ToArray();
            foreach (var candidate in candidates)
            {
                while (candidate.Building.Floors < settings.Buildings.MaxFloors && current + candidate.Gain * 0.5 < settings.Population)
                {
                    candidate.Building.Floors++;
                    candidate.Building.HeightMeters = candidate.Building.Floors * settings.Buildings.FloorHeightMeters;
                    current += candidate.Gain;
                }
            }
        }
        else if (current > settings.Population * 1.015)
        {
            var candidates = map.Buildings.Select(building => (Building: building, Gain: FloorGain(building)))
                .Where(candidate => candidate.Gain > 0 && candidate.Building.Floors > 1)
                .OrderBy(candidate => SkylineScore(map, candidate.Building) * 2 + UsageFactor(candidate.Building.Usage))
                .ToArray();
            foreach (var candidate in candidates)
            {
                while (candidate.Building.Floors > 1 && current - candidate.Gain * 0.5 > settings.Population)
                {
                    candidate.Building.Floors--;
                    candidate.Building.HeightMeters = candidate.Building.Floors * settings.Buildings.FloorHeightMeters;
                    current -= candidate.Gain;
                }
            }
        }
    }

    private static double EstimateResidents(CityMap map) => map.Buildings.Sum(building =>
        building.Footprint.Area() * building.Floors * UsageFactor(building.Usage) / 72.0);

    private static double FloorGain(Building building) =>
        building.Footprint.Area() * UsageFactor(building.Usage) / 72.0;

    private static double UsageFactor(BuildingUsage usage) => usage switch
    {
        BuildingUsage.Residential => 1.0,
        BuildingUsage.MixedUse => 0.55,
        BuildingUsage.Civic => 0.05,
        _ => 0
    };

    private static double SkylineScore(CityMap map, Building building)
    {
        var block = map.CityBlocks[building.ParcelId < map.Parcels.Count ? map.Parcels[building.ParcelId].BlockId : 0];
        var district = map.Districts[block.DistrictId];
        return DevelopmentContext.For(map.Settings, district, building.Footprint.Centroid()).Skyline;
    }

    private sealed record DevelopmentContext(double Skyline, double LargeLot)
    {
        public static DevelopmentContext For(MapGenerationSettings settings, District district, Point2 point)
        {
            var global = Math.Exp(-CityGeometry.NormalizedDistance(settings, point) * 3.4);
            var hubRadius = Math.Max(180, Math.Min(district.RadiusX, district.RadiusY) * 0.38);
            var hub = Math.Exp(-point.DistanceTo(district.Center) / hubRadius);
            var skyline = Math.Clamp(global * 0.95 + hub * 0.78, 0, 1);
            return new DevelopmentContext(skyline, SmoothStep((skyline - 0.38) / 0.42));
        }

        private static double SmoothStep(double t)
        {
            t = Math.Clamp(t, 0, 1);
            return t * t * (3 - 2 * t);
        }
    }

    private sealed record DevelopmentProfile(double TargetFrontage, double MinParcelDepth, double MaxParcelDepth,
        double MinSetback, double MaxSetback, double RearYard, double SideGap, double BuildingSideInset, double Occupancy)
    {
        public static DevelopmentProfile For(UrbanLayoutKind layout, MapGenerationSettings settings, DevelopmentContext context)
        {
            var profile = layout switch
            {
                UrbanLayoutKind.DiagonalGrid => new DevelopmentProfile(20, 22, 29, 1.2, 2.8, 2.0, 0.25, 0.35, 0.98),
                UrbanLayoutKind.CurvilinearSuburb => new DevelopmentProfile(21, 24, 34, 4.5, 7.5, 8.0, 3.0, 0.8, 0.72),
                UrbanLayoutKind.Organic => new DevelopmentProfile(15, 17, 24, 1.5, 4.0, 3.0, 1.0, 0.5, 0.87),
                UrbanLayoutKind.RadialRing => new DevelopmentProfile(18, 21, 29, 2.0, 4.0, 3.0, 0.6, 0.4, 0.95),
                _ => new DevelopmentProfile(22, 22, 31, settings.Buildings.SetbackMeters * 0.6, settings.Buildings.SetbackMeters,
                    3.0, 1.1, 0.5, 0.91)
            };
            var large = context.LargeLot;
            return profile with
            {
                TargetFrontage = profile.TargetFrontage + large * (layout == UrbanLayoutKind.CurvilinearSuburb ? 28 : 46),
                MinParcelDepth = profile.MinParcelDepth + large * (layout == UrbanLayoutKind.CurvilinearSuburb ? 8 : 13),
                MaxParcelDepth = profile.MaxParcelDepth + large * (layout == UrbanLayoutKind.CurvilinearSuburb ? 12 : 20),
                MinSetback = Math.Max(0.8, profile.MinSetback * (1 - large * 0.45)),
                MaxSetback = Math.Max(2.0, profile.MaxSetback * (1 - large * 0.45)),
                RearYard = profile.RearYard + large * (layout == UrbanLayoutKind.CurvilinearSuburb ? 5 : 4),
                SideGap = profile.SideGap + large * 1.5,
                BuildingSideInset = profile.BuildingSideInset + large * 0.5,
                Occupancy = Math.Min(1, profile.Occupancy * (0.94 + large * 0.16))
            };
        }
    }
}
