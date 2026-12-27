namespace CityMapGenerator;

public enum UrbanLayoutKind { RadialRing, OrthogonalGrid, DiagonalGrid, Organic, CurvilinearSuburb, Linear, Mixed }

public sealed class DistrictSettings
{
    public UrbanLayoutKind Layout { get; set; } = UrbanLayoutKind.OrthogonalGrid;
    public double CenterX { get; set; } = 0.5;
    public double CenterY { get; set; } = 0.5;
    /// <summary>Horizontal and vertical radii relative to the city's urban radius.</summary>
    public double RadiusX { get; set; } = 0.65;
    public double RadiusY { get; set; } = 0.65;
    public double RotationDegrees { get; set; }
    public double RoadSpacingMeters { get; set; }
    public double DevelopmentDensity { get; set; } = 1;
}

public sealed class MapGenerationSettings
{
    public int Seed { get; set; } = 20261221;
    public double WidthMeters { get; set; } = 6000;
    public double HeightMeters { get; set; } = 4200;
    public int Population { get; set; } = 25_000;
    public TerrainSettings Terrain { get; set; } = new();
    public HydrologySettings Hydrology { get; set; } = new();
    public CitySettings City { get; set; } = new();
    public BuildingSettings Buildings { get; set; } = new();
    public LandscapeSettings Landscape { get; set; } = new();

    public void Validate()
    {
        if (WidthMeters < 1000 || HeightMeters < 1000)
            throw new ArgumentOutOfRangeException(nameof(WidthMeters), "Map dimensions must be at least 1000 metres.");
        if (WidthMeters > 100_000 || HeightMeters > 100_000)
            throw new ArgumentOutOfRangeException(nameof(WidthMeters), "Map dimensions must not exceed 100 km.");
        if (Population < 100 || Population > 20_000_000)
            throw new ArgumentOutOfRangeException(nameof(Population));
        if (Terrain.GridSpacingMeters < 5 || Terrain.GridSpacingMeters > 500)
            throw new ArgumentOutOfRangeException(nameof(Terrain.GridSpacingMeters));
        if (Terrain.HeightAmplitudeMeters < 0 || Terrain.NoiseScaleMeters <= 0)
            throw new ArgumentOutOfRangeException(nameof(Terrain.HeightAmplitudeMeters));
        if (Hydrology.RiverCount < 0 || Hydrology.RiverCount > 12 || Hydrology.LakeCount < 0 || Hydrology.LakeCount > 40)
            throw new ArgumentOutOfRangeException(nameof(Hydrology));
        if (City.ArterialRoadCount < 2 || City.ArterialRoadCount > 16)
            throw new ArgumentOutOfRangeException(nameof(City.ArterialRoadCount));
        if (City.RingRoadCount < 0 || City.RingRoadCount > 5)
            throw new ArgumentOutOfRangeException(nameof(City.RingRoadCount));
        if (City.RoadDensity is < 0.05 or > 1 || City.BuildingDensity is < 0 or > 1)
            throw new ArgumentOutOfRangeException(nameof(City.RoadDensity));
        if (!Enum.IsDefined(City.Layout))
            throw new ArgumentOutOfRangeException(nameof(City.Layout));
        foreach (var district in City.Districts)
        {
            if (!Enum.IsDefined(district.Layout) || district.Layout == UrbanLayoutKind.Mixed)
                throw new ArgumentOutOfRangeException(nameof(City.Districts), "A district must have a concrete, non-mixed layout.");
            if (!double.IsFinite(district.CenterX) || !double.IsFinite(district.CenterY) ||
                district.CenterX is < 0 or > 1 || district.CenterY is < 0 or > 1)
                throw new ArgumentOutOfRangeException(nameof(City.Districts), "District centres must use normalized map coordinates.");
            if (!double.IsFinite(district.RadiusX) || !double.IsFinite(district.RadiusY) ||
                district.RadiusX <= 0 || district.RadiusY <= 0 || district.RadiusX > 3 || district.RadiusY > 3)
                throw new ArgumentOutOfRangeException(nameof(City.Districts), "District radii must be positive and at most three city radii.");
            if (!double.IsFinite(district.RotationDegrees) || !double.IsFinite(district.RoadSpacingMeters) ||
                district.RoadSpacingMeters < 0 || district.RoadSpacingMeters is > 0 and < 40 || district.RoadSpacingMeters > 1000)
                throw new ArgumentOutOfRangeException(nameof(City.Districts), "District rotation and road spacing are invalid.");
            if (!double.IsFinite(district.DevelopmentDensity) || district.DevelopmentDensity is < 0 or > 2)
                throw new ArgumentOutOfRangeException(nameof(City.Districts), "District development density must be between zero and two.");
        }
        if (City.InterchangeProbability is < 0 or > 1 || City.MinimumMajorIntersectionAngleDegrees is < 20 or > 85 || City.InterchangeClearanceMeters < 4)
            throw new ArgumentOutOfRangeException(nameof(City.InterchangeProbability));
        if (!double.IsFinite(City.CentralRoundaboutRadiusMeters) || !double.IsFinite(City.CentralSquareRadiusMeters) ||
            City.CentralSquareRadiusMeters < 12 || City.CentralRoundaboutRadiusMeters < City.CentralSquareRadiusMeters + 12 ||
            City.CentralRoundaboutRadiusMeters > 250)
            throw new ArgumentOutOfRangeException(nameof(City.CentralRoundaboutRadiusMeters));
        if (!double.IsFinite(City.WaterfrontWidthMeters) || !double.IsFinite(City.WaterfrontSetbackMeters) ||
            City.WaterfrontWidthMeters is < 4 or > 40 || City.WaterfrontSetbackMeters is < 1 or > 30 ||
            !double.IsFinite(City.WaterAccessSpacingMeters) || City.WaterAccessSpacingMeters is < 80 or > 1000)
            throw new ArgumentOutOfRangeException(nameof(City.WaterfrontWidthMeters));
        if (Buildings.MaxFloors < 1 || Buildings.MaxFloors > 200 || Buildings.AverageFloors < 1)
            throw new ArgumentOutOfRangeException(nameof(Buildings.MaxFloors));
        if (Landscape.ParkCount < 0 || Landscape.ForestCoverage is < 0 or > 1)
            throw new ArgumentOutOfRangeException(nameof(Landscape));
    }
}

public sealed class TerrainSettings
{
    public double GridSpacingMeters { get; set; } = 35;
    public double BaseElevationMeters { get; set; } = 145;
    public double HeightAmplitudeMeters { get; set; } = 105;
    public double NoiseScaleMeters { get; set; } = 1800;
    public double Roughness { get; set; } = 0.55;
    public double DomainWarpStrengthMeters { get; set; } = 240;
    public double HillExponent { get; set; } = 1.35;
    public int Octaves { get; set; } = 6;
}

public sealed class HydrologySettings
{
    public int RiverCount { get; set; } = 1;
    public int LakeCount { get; set; } = 1;
    public double RiverWidthMeters { get; set; } = 32;
    public double RiverDepthMeters { get; set; } = 3.5;
    public double LakeMinRadiusMeters { get; set; } = 90;
    public double LakeMaxRadiusMeters { get; set; } = 230;
    public double LakeDepthMeters { get; set; } = 5;
}

public sealed class CitySettings
{
    /// <summary>Normalized city centre: 0..1 relative to map dimensions.</summary>
    public double CenterX { get; set; } = 0.5;
    public double CenterY { get; set; } = 0.52;
    public double UrbanRadiusMeters { get; set; }
    public double CenterEllipticity { get; set; } = 0.82;
    public UrbanLayoutKind Layout { get; set; } = UrbanLayoutKind.Mixed;
    public List<DistrictSettings> Districts { get; set; } = new();
    public double RoadDensity { get; set; } = 0.72;
    public double BuildingDensity { get; set; } = 0.76;
    public int ArterialRoadCount { get; set; } = 4;
    public int RingRoadCount { get; set; } = 1;
    public double ArterialWidthMeters { get; set; } = 18;
    public double CollectorWidthMeters { get; set; } = 12;
    public double LocalRoadWidthMeters { get; set; } = 7;
    public double SidewalkWidthMeters { get; set; } = 2.2;
    public double MaxBuildingSlope { get; set; } = 0.16;
    public bool GenerateSidewalks { get; set; } = true;
    public bool GenerateTrafficLights { get; set; } = true;
    public bool GenerateGradeSeparatedCrossings { get; set; } = true;
    public bool GenerateInterchanges { get; set; } = true;
    public bool GenerateCentralSquare { get; set; } = true;
    public double CentralRoundaboutRadiusMeters { get; set; } = 64;
    public double CentralSquareRadiusMeters { get; set; } = 38;
    public bool GenerateWaterfronts { get; set; } = true;
    public double WaterfrontWidthMeters { get; set; } = 12;
    public double WaterfrontSetbackMeters { get; set; } = 4;
    public double WaterAccessSpacingMeters { get; set; } = 260;
    public double InterchangeProbability { get; set; } = 0.60;
    public double MinimumMajorIntersectionAngleDegrees { get; set; } = 55;
    public double InterchangeClearanceMeters { get; set; } = 6.5;
    public double ShorelineSetbackMeters { get; set; } = 28;
}

public sealed class BuildingSettings
{
    public double AverageFloors { get; set; } = 4.2;
    public int MaxFloors { get; set; } = 16;
    public double FloorHeightMeters { get; set; } = 3.1;
    public double MinFrontageMeters { get; set; } = 12;
    public double MaxFrontageMeters { get; set; } = 42;
    public double MinDepthMeters { get; set; } = 10;
    public double MaxDepthMeters { get; set; } = 28;
    public double SetbackMeters { get; set; } = 5;
    public double DowntownRadiusMeters { get; set; } = 550;
    public double IrregularFootprintProbability { get; set; } = 0.14;
}

public sealed class LandscapeSettings
{
    public int ParkCount { get; set; } = 7;
    public double ForestCoverage { get; set; } = 0.32;
    public double StreetTreeSpacingMeters { get; set; } = 34;
    public double StreetLightSpacingMeters { get; set; } = 48;
    public bool GenerateStreetFurniture { get; set; } = true;
}
