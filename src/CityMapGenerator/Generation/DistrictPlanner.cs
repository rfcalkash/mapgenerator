using CityMapGenerator.Core;
using CityMapGenerator.Geometry;
using CityMapGenerator.Models;

namespace CityMapGenerator.Generation;

internal static class DistrictPlanner
{
    public static List<District> Create(MapGenerationSettings settings, DeterministicRandom random)
    {
        var center = CityGeometry.Center(settings);
        var radius = CityGeometry.UrbanRadius(settings);
        var result = new List<District>();
        if (settings.City.Layout != UrbanLayoutKind.Mixed)
        {
            result.Add(CreateDistrict(0, settings.City.Layout, center, radius * 1.15,
                settings.City.Layout == UrbanLayoutKind.Linear ? radius * 0.52 : radius * 1.02, 0, 1));
            return result;
        }

        if (settings.City.Districts.Count > 0)
        {
            foreach (var source in settings.City.Districts)
            {
                var districtCenter = new Point2(source.CenterX * settings.WidthMeters, source.CenterY * settings.HeightMeters);
                result.Add(CreateDistrict(result.Count, source.Layout, districtCenter, radius * source.RadiusX, radius * source.RadiusY,
                    source.RotationDegrees * Math.PI / 180, source.DevelopmentDensity, source.RoadSpacingMeters));
            }
            return result;
        }

        var templates = new[]
        {
            (Kind: UrbanLayoutKind.RadialRing, X: 0.0, Y: 0.0, Rx: 0.46, Ry: 0.44),
            (Kind: UrbanLayoutKind.DiagonalGrid, X: -0.43, Y: 0.25, Rx: 0.66, Ry: 0.58),
            (Kind: UrbanLayoutKind.OrthogonalGrid, X: 0.43, Y: 0.22, Rx: 0.64, Ry: 0.60),
            (Kind: UrbanLayoutKind.Organic, X: -0.30, Y: -0.43, Rx: 0.65, Ry: 0.56),
            (Kind: UrbanLayoutKind.CurvilinearSuburb, X: 0.43, Y: -0.42, Rx: 0.67, Ry: 0.55)
        };
        foreach (var template in templates)
        {
            var p = center + new Point2(template.X * radius, template.Y * radius);
            result.Add(CreateDistrict(result.Count, template.Kind, p, radius * template.Rx, radius * template.Ry,
                random.Range(-0.28, 0.28), random.Range(0.88, 1.08)));
        }
        return result;
    }

    public static District Nearest(IReadOnlyList<District> districts, Point2 point)
    {
        return districts.OrderBy(d => NormalizedDistance(d, point)).First();
    }

    public static bool Contains(District district, Point2 point, double scale = 1) => NormalizedDistance(district, point) <= scale;

    public static double NormalizedDistance(District district, Point2 point)
    {
        var local = (point - district.Center).Rotate(-district.RotationRadians);
        return Math.Sqrt(local.X * local.X / (district.RadiusX * district.RadiusX) + local.Y * local.Y / (district.RadiusY * district.RadiusY));
    }

    private static District CreateDistrict(int id, UrbanLayoutKind layout, Point2 center, double radiusX, double radiusY, double rotation, double density, double roadSpacing = 0)
    {
        var boundary = new List<Point2>();
        for (var i = 0; i < 48; i++)
        {
            var angle = Math.PI * 2 * i / 48;
            boundary.Add(center + new Point2(Math.Cos(angle) * radiusX, Math.Sin(angle) * radiusY).Rotate(rotation));
        }
        return new District
        {
            Id = id, Layout = layout, Center = center, RadiusX = radiusX, RadiusY = radiusY,
            RotationRadians = rotation, DevelopmentDensity = density, RoadSpacingMeters = roadSpacing, Boundary = new Polygon2(boundary)
        };
    }
}
