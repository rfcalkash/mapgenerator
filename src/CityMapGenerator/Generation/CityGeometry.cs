using CityMapGenerator.Geometry;

namespace CityMapGenerator.Generation;

internal static class CityGeometry
{
    public static Point2 Center(MapGenerationSettings settings) => new(
        settings.WidthMeters * Math.Clamp(settings.City.CenterX, 0.05, 0.95),
        settings.HeightMeters * Math.Clamp(settings.City.CenterY, 0.05, 0.95));

    public static double UrbanRadius(MapGenerationSettings settings)
    {
        if (settings.City.UrbanRadiusMeters > 0) return settings.City.UrbanRadiusMeters;
        var fromPopulation = 550 + Math.Sqrt(settings.Population) * 6.5;
        return Math.Clamp(fromPopulation, 650, Math.Min(settings.WidthMeters, settings.HeightMeters) * 0.44);
    }

    public static double NormalizedDistance(MapGenerationSettings settings, Point2 point)
    {
        var delta = point - Center(settings);
        var radius = UrbanRadius(settings);
        return Math.Sqrt(delta.X * delta.X + delta.Y * delta.Y / (settings.City.CenterEllipticity * settings.City.CenterEllipticity)) / radius;
    }

    public static bool IsUrban(MapGenerationSettings settings, Point2 point, double scale = 1) => NormalizedDistance(settings, point) <= scale;

    public static double Urbanity(MapGenerationSettings settings, Point2 point)
    {
        var d = NormalizedDistance(settings, point);
        return Math.Exp(-d * d * 1.6);
    }
}
