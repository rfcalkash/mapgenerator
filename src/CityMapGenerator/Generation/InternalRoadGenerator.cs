using CityMapGenerator.Geometry;
using CityMapGenerator.Models;

namespace CityMapGenerator.Generation;

internal static class InternalRoadGenerator
{
    public static void Generate(RoadNetworkResult result, List<int> roadDrafts, TerrainMesh terrain, MapGenerationSettings settings)
    {
        var roadIndex = new RoadSpatialIndex(result.Roads);
        foreach (var block in result.Blocks)
        {
            if (block.Courtyard is null || block.Courtyard.Area() < 1100 || block.AreaSquareMeters < 6500) continue;
            var edges = Enumerable.Range(0, block.Boundary.Points.Count)
                .Select(i => (A: block.Boundary.Points[i], B: block.Boundary.Points[(i + 1) % block.Boundary.Points.Count]))
                .OrderByDescending(e => e.A.DistanceTo(e.B)).ToArray();
            var edge = edges[0];
            var boundaryPoint = (edge.A + edge.B) * 0.5;
            var nearest = roadIndex.Nearest(boundaryPoint, 60);
            if (nearest.Road is null || nearest.Road.Level != 0 || nearest.Road.RoundaboutId >= 0 || nearest.Road.Class is not RoadClass.Local and not RoadClass.Collector) continue;
            var road = nearest.Road;
            if (road.Centerline.ApproximateLength() < 24 || !TryNearestParameter(road.Centerline, boundaryPoint, out var t) || t is < 0.08 or > 0.92) continue;
            var splitPoint = road.Centerline.Evaluate(t);
            var oldTo = road.ToNodeId;
            var oldProfile = road.ElevationProfile;
            var (left, right) = road.Centerline.Split(t);
            var junction = new RoadNode { Id = result.Nodes.Count, Position = splitPoint, Level = road.Level };
            result.Nodes.Add(junction);
            road.ToNodeId = junction.Id;
            road.Centerline = left;
            road.ElevationProfile = SliceProfile(oldProfile, 0, t);
            var secondId = result.Roads.Count;
            result.Roads.Add(new Road
            {
                Id = secondId, FromNodeId = junction.Id, ToNodeId = oldTo, Class = road.Class, WidthMeters = road.WidthMeters,
                Centerline = right, TrafficRules = road.TrafficRules, Level = road.Level, Structure = road.Structure,
                CorridorId = road.CorridorId, DistrictId = road.DistrictId, RoundaboutId = road.RoundaboutId, IsRingRoad = road.IsRingRoad,
                ElevationProfile = SliceProfile(oldProfile, t, 1)
            });
            roadDrafts.Add(-1);

            var courtyardPoint = block.Courtyard.Centroid();
            var delta = courtyardPoint - splitPoint;
            if (delta.Length < 12) continue;
            var endNode = new RoadNode { Id = result.Nodes.Count, Position = courtyardPoint, Level = 0 };
            result.Nodes.Add(endNode);
            var driveway = new CubicBezier(splitPoint, splitPoint + delta * 0.32 + edge.A.Perpendicular().Normalized() * 3,
                courtyardPoint - delta * 0.28, courtyardPoint);
            var serviceId = result.Roads.Count;
            result.Roads.Add(new Road
            {
                Id = serviceId, FromNodeId = junction.Id, ToNodeId = endNode.Id, Class = RoadClass.Service,
                WidthMeters = 5.2, Centerline = driveway, DistrictId = block.DistrictId,
                TrafficRules = new TrafficRules { SpeedLimitKph = 20, ParkingAllowed = false },
                ElevationProfile = driveway.Sample(4).Select(p => new Point3(p.X, p.Y, terrain.HeightAt(p))).ToArray()
            });
            roadDrafts.Add(-1);
        }
    }

    private static bool TryNearestParameter(CubicBezier curve, Point2 point, out double bestT)
    {
        var best = double.PositiveInfinity;
        bestT = 0;
        for (var i = 0; i <= 24; i++)
        {
            var t = i / 24.0;
            var distance = curve.Evaluate(t).DistanceTo(point);
            if (distance >= best) continue;
            best = distance;
            bestT = t;
        }
        return best < 12;
    }

    private static IReadOnlyList<Point3> SliceProfile(IReadOnlyList<Point3> profile, double from, double to)
    {
        if (profile.Count == 0) return Array.Empty<Point3>();
        var result = new List<Point3>();
        for (var i = 0; i <= 4; i++)
        {
            var t = from + (to - from) * i / 4.0;
            var position = t * (profile.Count - 1);
            var index = Math.Min(profile.Count - 2, (int)position);
            var fraction = position - index;
            var a = profile[index];
            var b = profile[index + 1];
            result.Add(new Point3(a.X + (b.X - a.X) * fraction, a.Y + (b.Y - a.Y) * fraction, a.Z + (b.Z - a.Z) * fraction));
        }
        return result;
    }
}
