using System.Globalization;
using CityMapGenerator;
using CityMapGenerator.Export;

var output = Path.Combine(Environment.CurrentDirectory, "output", "small-city");
var settings = new MapGenerationSettings();
for (var i = 0; i < args.Length; i++)
{
    var next = () => args[++i];
    switch (args[i])
    {
        case "--output": output = Path.GetFullPath(next()); break;
        case "--seed": settings.Seed = int.Parse(next(), CultureInfo.InvariantCulture); break;
        case "--population": settings.Population = int.Parse(next(), CultureInfo.InvariantCulture); break;
        case "--rivers": settings.Hydrology.RiverCount = int.Parse(next(), CultureInfo.InvariantCulture); break;
        case "--lakes": settings.Hydrology.LakeCount = int.Parse(next(), CultureInfo.InvariantCulture); break;
        case "--width": settings.WidthMeters = double.Parse(next(), CultureInfo.InvariantCulture); break;
        case "--height": settings.HeightMeters = double.Parse(next(), CultureInfo.InvariantCulture); break;
        case "--relief": settings.Terrain.HeightAmplitudeMeters = double.Parse(next(), CultureInfo.InvariantCulture); break;
        case "--road-density": settings.City.RoadDensity = double.Parse(next(), CultureInfo.InvariantCulture); break;
        case "--layout": settings.City.Layout = Enum.Parse<CityMapGenerator.UrbanLayoutKind>(next(), true); break;
        case "--floors": settings.Buildings.AverageFloors = double.Parse(next(), CultureInfo.InvariantCulture); break;
        default: throw new ArgumentException($"Unknown argument: {args[i]}");
    }
}

var map = new CityMapGenerator.CityMapGenerator().Generate(settings);
Directory.CreateDirectory(output);
var jsonPath = Path.Combine(output, "map.json");
var svgPath = Path.Combine(output, "preview.svg");
MapJsonExporter.Save(map, jsonPath);
SvgMapExporter.Save(map, svgPath);

Console.WriteLine($"Seed: {settings.Seed}");
Console.WriteLine($"Terrain vertices: {map.Terrain.Vertices.Length:N0}");
Console.WriteLine($"Water bodies: {map.WaterBodies.Count}");
Console.WriteLine($"Districts: {map.Districts.Count} ({string.Join(", ", map.Districts.GroupBy(d => d.Layout).Select(g => $"{g.Key}: {g.Count()}"))})");
Console.WriteLine($"Roads: {map.Roads.Count:N0}; intersections: {map.Intersections.Count:N0}; interchanges: {map.Interchanges.Count}");
Console.WriteLine($"City blocks: {map.CityBlocks.Count:N0}; courtyards: {map.LandUseAreas.Count(a => a.Kind == CityMapGenerator.Models.LandUseKind.Courtyard):N0}; service drives: {map.Roads.Count(r => r.Class == CityMapGenerator.Models.RoadClass.Service):N0}");
Console.WriteLine($"Squares: {map.Squares.Count}; roundabouts: {map.Roundabouts.Count}; waterfront sections: {map.Waterfronts.Count}; water accesses: {map.Waterfronts.Sum(w => w.Accesses.Count)}");
Console.WriteLine($"Water bridge segments: {map.Roads.Count(r => r.Structure == CityMapGenerator.Models.RoadStructure.WaterBridge)}; overpass segments: {map.Roads.Count(r => r.Structure == CityMapGenerator.Models.RoadStructure.RoadOverpass)}");
Console.WriteLine($"Buildings: {map.Buildings.Count:N0}; estimated residents: {map.Statistics.EstimatedResidents:N0}");
Console.WriteLine($"Parks/forests/fields: {map.LandUseAreas.Count}; urban objects: {map.UrbanObjects.Count:N0}");
Console.WriteLine($"Generation time: {map.Statistics.GenerationTime.TotalSeconds:0.00} s");
Console.WriteLine($"JSON: {jsonPath}");
Console.WriteLine($"SVG:  {svgPath}");
