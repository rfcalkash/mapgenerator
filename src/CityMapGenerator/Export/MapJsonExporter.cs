using System.Text.Json;
using System.Text.Json.Serialization;
using CityMapGenerator.Models;

namespace CityMapGenerator.Export;

public static class MapJsonExporter
{
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.Never,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) }
    };

    public static string ToJson(CityMap map, bool indented = true)
    {
        var options = new JsonSerializerOptions(Options) { WriteIndented = indented };
        return JsonSerializer.Serialize(map, options);
    }

    public static void Save(CityMap map, string path, bool indented = true)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        File.WriteAllText(path, ToJson(map, indented));
    }

    public static CityMap Load(string path) => LoadFromJson(File.ReadAllText(path));

    public static CityMap LoadFromJson(string json) =>
        JsonSerializer.Deserialize<CityMap>(json, Options) ?? throw new InvalidDataException("The map JSON is empty.");
}
