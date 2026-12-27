using CityMapGenerator.Geometry;

namespace CityMapGenerator.Models;

public enum RoadClass { Arterial, Collector, Local, Service, Ramp }
public enum RoadStructure { None, WaterBridge, RoadOverpass, Tunnel }
public enum InterchangeKind { Overpass, Diamond, Trumpet, DirectionalT }
public enum IntersectionType { None, Priority, Roundabout, Signalized, GradeSeparated }
public enum WaterKind { River, Lake }
public enum CrossingKind { Ground, Overpass, Underpass }
public enum BuildingUsage { Residential, MixedUse, Commercial, Civic, Industrial }
public enum RoofKind { Flat, Pitched, Hipped }
public enum LandUseKind { Park, Forest, Meadow, Agriculture, Sports, Courtyard, Plaza }
public enum CitySquareKind { Central, Market, Memorial, Waterfront }
public enum WaterAccessKind { Stairs, AccessibleRamp, Pier }
public enum UrbanObjectKind { Tree, StreetLight, Bench, FlowerBed, Monument, Fountain, BusStop, Playground, ParkingLot, SportsGround, WasteBin }

public sealed class CityMap
{
    public required MapGenerationSettings Settings { get; init; }
    public required TerrainMesh Terrain { get; init; }
    public List<WaterBody> WaterBodies { get; init; } = new();
    public List<RoadNode> RoadNodes { get; init; } = new();
    public List<Road> Roads { get; init; } = new();
    public List<District> Districts { get; init; } = new();
    public List<CityBlock> CityBlocks { get; init; } = new();
    public List<CitySquare> Squares { get; init; } = new();
    public List<Roundabout> Roundabouts { get; init; } = new();
    public List<Waterfront> Waterfronts { get; init; } = new();
    public List<Intersection> Intersections { get; init; } = new();
    public List<Interchange> Interchanges { get; init; } = new();
    public List<Sidewalk> Sidewalks { get; init; } = new();
    public List<TrafficLight> TrafficLights { get; init; } = new();
    public List<PedestrianCrossing> PedestrianCrossings { get; init; } = new();
    public List<Parcel> Parcels { get; init; } = new();
    public List<Building> Buildings { get; init; } = new();
    public List<LandUseArea> LandUseAreas { get; init; } = new();
    public List<UrbanObject> UrbanObjects { get; init; } = new();
    public GenerationStats Statistics { get; set; } = new();
}

public sealed class TerrainMesh
{
    public required int Columns { get; init; }
    public required int Rows { get; init; }
    public required double Width { get; init; }
    public required double Height { get; init; }
    public required double SpacingX { get; init; }
    public required double SpacingY { get; init; }
    /// <summary>Row-major XYZ vertices, from the south-west corner.</summary>
    public required Point3[] Vertices { get; init; }

    public Point3 Vertex(int column, int row) => Vertices[row * Columns + column];

    public double HeightAt(Point2 point)
    {
        var x = Math.Clamp(point.X / SpacingX, 0, Columns - 1.0000001);
        var y = Math.Clamp(point.Y / SpacingY, 0, Rows - 1.0000001);
        var ix = (int)x;
        var iy = (int)y;
        var tx = x - ix;
        var ty = y - iy;
        var h00 = Vertex(ix, iy).Z;
        var h10 = Vertex(ix + 1, iy).Z;
        var h01 = Vertex(ix, iy + 1).Z;
        var h11 = Vertex(ix + 1, iy + 1).Z;
        return (h00 * (1 - tx) + h10 * tx) * (1 - ty) + (h01 * (1 - tx) + h11 * tx) * ty;
    }

    public double SlopeAt(Point2 point)
    {
        var d = Math.Max(SpacingX, SpacingY);
        var dx = (HeightAt(point + new Point2(d, 0)) - HeightAt(point - new Point2(d, 0))) / (2 * d);
        var dy = (HeightAt(point + new Point2(0, d)) - HeightAt(point - new Point2(0, d))) / (2 * d);
        return Math.Sqrt(dx * dx + dy * dy);
    }
}

public sealed class WaterBody
{
    public required int Id { get; init; }
    public required WaterKind Kind { get; init; }
    public double WaterLevelMeters { get; init; }
    public double AverageWidthMeters { get; init; }
    public Polygon2? Outline { get; init; }
    public IReadOnlyList<Point2> Centerline { get; init; } = Array.Empty<Point2>();
    /// <summary>River water levels aligned with Centerline; empty for lakes.</summary>
    public IReadOnlyList<double> LevelProfile { get; init; } = Array.Empty<double>();
}

public sealed class CitySquare
{
    public required int Id { get; init; }
    public required CitySquareKind Kind { get; init; }
    public required Point2 Center { get; init; }
    public required Polygon2 Boundary { get; init; }
    public int? RoundaboutId { get; init; }
}

public sealed class Roundabout
{
    public required int Id { get; init; }
    public required Point2 Center { get; init; }
    public required double RadiusMeters { get; init; }
    public int? SquareId { get; init; }
    public IReadOnlyList<int> RoadIds { get; set; } = Array.Empty<int>();
}

public sealed class Waterfront
{
    public required int Id { get; init; }
    public required int WaterBodyId { get; init; }
    /// <summary>River bank: -1 or +1. A lake promenade uses zero.</summary>
    public required int Side { get; init; }
    public required IReadOnlyList<Point2> Promenade { get; init; }
    public required Polygon2 Footprint { get; init; }
    public IReadOnlyList<WaterfrontAccess> Accesses { get; init; } = Array.Empty<WaterfrontAccess>();
}

public sealed class WaterfrontAccess
{
    public required int Id { get; init; }
    public required WaterAccessKind Kind { get; init; }
    public required Point2 Start { get; init; }
    public required Point2 End { get; init; }
    public required double WidthMeters { get; init; }
    public required double StartElevationMeters { get; init; }
    public required double EndElevationMeters { get; init; }
}

public sealed class District
{
    public required int Id { get; init; }
    public required UrbanLayoutKind Layout { get; init; }
    public required Point2 Center { get; init; }
    public required double RadiusX { get; init; }
    public required double RadiusY { get; init; }
    public required double RotationRadians { get; init; }
    public required Polygon2 Boundary { get; init; }
    public double DevelopmentDensity { get; init; } = 1;
    public double RoadSpacingMeters { get; init; }
}

public sealed class CityBlock
{
    public required int Id { get; init; }
    /// <summary>Centreline face from the road graph.</summary>
    public required Polygon2 Boundary { get; init; }
    /// <summary>Development line offset beyond road carriageways, sidewalks and curb margins.</summary>
    public required Polygon2 BuildableBoundary { get; init; }
    public required int DistrictId { get; init; }
    public required UrbanLayoutKind Layout { get; init; }
    public Polygon2? Courtyard { get; init; }
    public double AreaSquareMeters => Boundary.Area();
    public double PerimeterMeters
    {
        get
        {
            var length = 0.0;
            for (var i = 0; i < Boundary.Points.Count; i++) length += Boundary.Points[i].DistanceTo(Boundary.Points[(i + 1) % Boundary.Points.Count]);
            return length;
        }
    }
}

public sealed class RoadNode
{
    public required int Id { get; init; }
    public required Point2 Position { get; init; }
    public int Level { get; init; }
}

public sealed class Road
{
    public required int Id { get; init; }
    public required int FromNodeId { get; init; }
    public required int ToNodeId { get; set; }
    public required RoadClass Class { get; init; }
    public required CubicBezier Centerline { get; set; }
    public required double WidthMeters { get; init; }
    public required TrafficRules TrafficRules { get; init; }
    public bool IsBridge { get; init; }
    public bool IsTunnel { get; init; }
    /// <summary>Zero is the ground transportation level; positive levels pass above it.</summary>
    public int Level { get; init; }
    public RoadStructure Structure { get; init; }
    public int? CorridorId { get; init; }
    public int DistrictId { get; init; } = -1;
    public int RoundaboutId { get; init; } = -1;
    public bool IsRingRoad { get; init; }
    public IReadOnlyList<Point3> ElevationProfile { get; set; } = Array.Empty<Point3>();
}

public sealed class Interchange
{
    public required int Id { get; init; }
    public required InterchangeKind Kind { get; init; }
    public required Point2 Center { get; init; }
    public required int UpperRoadId { get; init; }
    public required int LowerRoadId { get; init; }
    public IReadOnlyList<int> RampRoadIds { get; init; } = Array.Empty<int>();
    public double ClearanceMeters { get; init; }
    public double CrossingAngleDegrees { get; init; }
}

public sealed class TrafficRules
{
    public int LanesForward { get; init; } = 1;
    public int LanesBackward { get; init; } = 1;
    public double SpeedLimitKph { get; init; } = 40;
    public bool OneWay { get; init; }
    public bool PedestriansAllowed { get; init; } = true;
    public bool ParkingAllowed { get; init; } = true;
}

public sealed class Intersection
{
    public required int Id { get; init; }
    public required int NodeId { get; init; }
    public required IntersectionType Type { get; init; }
    public IReadOnlyList<int> RoadIds { get; init; } = Array.Empty<int>();
    public int MainRoadId { get; init; }
    public double RadiusMeters { get; init; }
}

public sealed class Sidewalk
{
    public required int Id { get; init; }
    public required int RoadId { get; init; }
    public required int Side { get; init; }
    public required double WidthMeters { get; init; }
    public required Polygon2 Footprint { get; init; }
}

public sealed class TrafficLight
{
    public required int Id { get; init; }
    public required int IntersectionId { get; init; }
    public required int RoadId { get; init; }
    public required Point2 Position { get; init; }
    public int ApproachGroup { get; init; }
}

public sealed class PedestrianCrossing
{
    public required int Id { get; init; }
    public required int RoadId { get; init; }
    public int? IntersectionId { get; init; }
    public required CrossingKind Kind { get; init; }
    public required Point2 Start { get; init; }
    public required Point2 End { get; init; }
    public required double WidthMeters { get; init; }
}

public sealed class Parcel
{
    public required int Id { get; init; }
    public required Polygon2 Boundary { get; init; }
    public int BlockId { get; init; } = -1;
    public int FrontageRoadId { get; init; } = -1;
    public int? BuildingId { get; set; }
}

public sealed class Building
{
    public required int Id { get; init; }
    public required Polygon2 Footprint { get; init; }
    public int Floors { get; set; }
    public double HeightMeters { get; set; }
    public required double GroundElevationMeters { get; init; }
    public required BuildingUsage Usage { get; init; }
    public required RoofKind Roof { get; init; }
    public int ParcelId { get; init; }
    public Point2 FrontageStart { get; init; }
    public Point2 FrontageEnd { get; init; }
    public double SetbackMeters { get; init; }
}

public sealed class LandUseArea
{
    public required int Id { get; init; }
    public required LandUseKind Kind { get; init; }
    public required Polygon2 Boundary { get; init; }
    public double TreeDensityPerHectare { get; init; }
}

public sealed class UrbanObject
{
    public required int Id { get; init; }
    public required UrbanObjectKind Kind { get; init; }
    public required Point2 Position { get; init; }
    public double RotationRadians { get; init; }
    public double FootprintRadiusMeters { get; init; }
    public int? ParentAreaId { get; init; }
    public Polygon2? Footprint { get; init; }
}

public sealed class GenerationStats
{
    public TimeSpan GenerationTime { get; set; }
    public double UrbanRadiusMeters { get; set; }
    public int EstimatedResidents { get; set; }
    public double TotalRoadLengthMeters { get; set; }
}
