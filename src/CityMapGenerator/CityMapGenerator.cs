using System.Diagnostics;
using CityMapGenerator.Core;
using CityMapGenerator.Generation;
using CityMapGenerator.Models;

namespace CityMapGenerator;

/// <summary>Entry point for deterministic, engine-independent procedural city generation.</summary>
public sealed class CityMapGenerator
{
    public CityMap Generate(MapGenerationSettings settings)
    {
        settings.Validate();
        var stopwatch = Stopwatch.StartNew();
        var root = new DeterministicRandom(settings.Seed);
        var terrainRandom = new DeterministicRandom(root.Next(int.MinValue, int.MaxValue));
        var hydrologyRandom = new DeterministicRandom(root.Next(int.MinValue, int.MaxValue));
        var roadRandom = new DeterministicRandom(root.Next(int.MinValue, int.MaxValue));
        var parkRandom = new DeterministicRandom(root.Next(int.MinValue, int.MaxValue));
        var buildingRandom = new DeterministicRandom(root.Next(int.MinValue, int.MaxValue));
        var landscapeRandom = new DeterministicRandom(root.Next(int.MinValue, int.MaxValue));
        var terrainNoise = new PerlinNoise(terrainRandom);
        var layoutNoise = new PerlinNoise(new DeterministicRandom(root.Next(int.MinValue, int.MaxValue)));

        var baseTerrain = TerrainGenerator.Generate(settings, terrainNoise);
        var hydrology = HydrologyGenerator.Generate(baseTerrain, settings, hydrologyRandom, terrainNoise);
        var map = new CityMap
        {
            Settings = settings,
            Terrain = hydrology.Terrain,
            WaterBodies = hydrology.WaterBodies
        };

        var roads = RoadNetworkGenerator.Generate(settings, map.Terrain, map.WaterBodies, roadRandom, layoutNoise);
        map.RoadNodes.AddRange(roads.Nodes);
        map.Roads.AddRange(roads.Roads);
        map.Districts.AddRange(roads.Districts);
        map.CityBlocks.AddRange(roads.Blocks);
        map.Squares.AddRange(roads.Squares);
        map.Roundabouts.AddRange(roads.Roundabouts);
        map.Intersections.AddRange(roads.Intersections);
        map.Interchanges.AddRange(roads.Interchanges);
        map.Sidewalks.AddRange(roads.Sidewalks);
        map.TrafficLights.AddRange(roads.TrafficLights);
        map.PedestrianCrossings.AddRange(roads.PedestrianCrossings);

        WaterfrontGenerator.Generate(map);
        LandscapeGenerator.GenerateParks(map, parkRandom, layoutNoise);
        foreach (var square in map.Squares)
            map.LandUseAreas.Add(new LandUseArea
            {
                Id = map.LandUseAreas.Count, Kind = LandUseKind.Plaza, Boundary = square.Boundary, TreeDensityPerHectare = 55
            });
        BuildingGenerator.Generate(map, buildingRandom);
        LandscapeGenerator.GenerateNaturalAreasAndFurniture(map, landscapeRandom, layoutNoise);

        stopwatch.Stop();
        map.Statistics = new GenerationStats
        {
            GenerationTime = stopwatch.Elapsed,
            UrbanRadiusMeters = CityGeometry.UrbanRadius(settings),
            TotalRoadLengthMeters = map.Roads.Sum(r => r.Centerline.ApproximateLength(4)),
            EstimatedResidents = EstimatePopulation(map)
        };
        return map;
    }

    private static int EstimatePopulation(CityMap map)
    {
        var residents = map.Buildings.Sum(building =>
        {
            var usageFactor = building.Usage switch
            {
                BuildingUsage.Residential => 1.0,
                BuildingUsage.MixedUse => 0.55,
                BuildingUsage.Civic => 0.05,
                _ => 0
            };
            // Includes walls, circulation and the low-rise share typical of a small city.
            return building.Footprint.Area() * building.Floors * usageFactor / 72.0;
        });
        return (int)Math.Round(residents);
    }
}
