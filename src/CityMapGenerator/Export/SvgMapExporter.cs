using System.Globalization;
using System.Text;
using CityMapGenerator.Geometry;
using CityMapGenerator.Models;

namespace CityMapGenerator.Export;

/// <summary>Dependency-free top-down preview; the JSON remains the primary output.</summary>
public static class SvgMapExporter
{
    private const double PreviewWidth = 1400;

    public static void Save(CityMap map, string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        File.WriteAllText(path, ToSvg(map));
    }

    public static string ToSvg(CityMap map)
    {
        var scale = PreviewWidth / map.Settings.WidthMeters;
        var height = map.Settings.HeightMeters * scale;
        CurrentMapHeight = height;
        var svg = new StringBuilder(1_000_000);
        svg.AppendLine($"<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"{F(PreviewWidth)}\" height=\"{F(height)}\" viewBox=\"0 0 {F(PreviewWidth)} {F(height)}\">");
        svg.AppendLine("<rect width=\"100%\" height=\"100%\" fill=\"#e8eddf\"/>");
        svg.AppendLine("<g stroke-linejoin=\"round\" stroke-linecap=\"round\">");
        DrawTerrain(svg, map, scale);

        foreach (var area in map.LandUseAreas.Where(a => a.Kind is LandUseKind.Agriculture or LandUseKind.Meadow))
            DrawPolygon(svg, area.Boundary, scale, area.Kind == LandUseKind.Agriculture ? "#d9d6a5" : "#c7ddb1", "none", 0.8);
        foreach (var area in map.LandUseAreas.Where(a => a.Kind == LandUseKind.Forest))
            DrawPolygon(svg, area.Boundary, scale, "#9fc6a1", "#87b58e", 0.72);
        foreach (var area in map.LandUseAreas.Where(a => a.Kind is LandUseKind.Park or LandUseKind.Sports))
            DrawPolygon(svg, area.Boundary, scale, "#9fd39e", "#79b77e", 0.95);
        foreach (var area in map.LandUseAreas.Where(a => a.Kind == LandUseKind.Courtyard))
            DrawPolygon(svg, area.Boundary, scale, "#b8d3a8", "#9fbd91", 0.9);
        foreach (var area in map.LandUseAreas.Where(a => a.Kind == LandUseKind.Plaza))
            DrawPolygon(svg, area.Boundary, scale, "#d9c7a7", "#b9a582", 1);

        foreach (var body in map.WaterBodies)
        {
            if (body.Kind == WaterKind.Lake) DrawPolygon(svg, body.Outline!, scale, "#77bfd9", "#5ba7c5", 1);
            else DrawLine(svg, body.Centerline, scale, "#78c4df", body.AverageWidthMeters * scale);
        }

        foreach (var front in map.Waterfronts)
        {
            DrawPolygon(svg, front.Footprint, scale, "#d8cfb8", "#b8aa8e", 1);
            DrawLine(svg, front.Promenade, scale, "#eee6d2", 1.1);
        }

        foreach (var road in map.Roads.OrderBy(r => r.Level).ThenBy(r => r.Class))
        {
            var points = road.Centerline.Sample(4);
            DrawLine(svg, points, scale, road.IsBridge ? "#80756b" : "#b6b0a6", (road.WidthMeters + 0.4) * scale);
        }
        foreach (var road in map.Roads.OrderBy(r => r.Level).ThenBy(r => r.Class))
        {
            var color = road.Class switch { RoadClass.Arterial => "#f3eee2", RoadClass.Collector => "#f6f3eb", _ => "#faf9f4" };
            DrawLine(svg, road.Centerline.Sample(4), scale, color, Math.Max(0.7, road.WidthMeters * scale));
        }

        foreach (var building in map.Buildings)
        {
            var color = building.Floors >= 10 ? "#9c867b"
                : building.Floors >= 6 ? "#b69d92"
                : building.Usage switch
            {
                BuildingUsage.Commercial => "#c99e91", BuildingUsage.Civic => "#b99caf",
                BuildingUsage.Industrial => "#b9b1a3", BuildingUsage.MixedUse => "#c5aaa0", _ => "#c8bfb2"
            };
            DrawPolygon(svg, building.Footprint, scale, color, "#968d84", 1);
        }
        foreach (var access in map.Waterfronts.SelectMany(front => front.Accesses))
            DrawLine(svg, new[] { access.Start, access.End }, scale,
                access.Kind == WaterAccessKind.Pier ? "#8c7354" : "#c2a77d", access.Kind == WaterAccessKind.Pier ? 2.2 : 1.5);
        foreach (var crossing in map.PedestrianCrossings.Where(c => c.Kind != CrossingKind.Ground))
            DrawLine(svg, new[] { crossing.Start, crossing.End }, scale, crossing.Kind == CrossingKind.Overpass ? "#d29a52" : "#746c88", 1.8);

        svg.AppendLine("</g></svg>");
        return svg.ToString();
    }

    private static void DrawTerrain(StringBuilder svg, CityMap map, double scale)
    {
        var terrain = map.Terrain;
        var min = terrain.Vertices.Min(v => v.Z);
        var max = terrain.Vertices.Max(v => v.Z);
        var step = Math.Max(1, (int)Math.Ceiling(Math.Max(terrain.Columns, terrain.Rows) / 100.0));
        for (var row = 0; row < terrain.Rows - 1; row += step)
        for (var column = 0; column < terrain.Columns - 1; column += step)
        {
            var nextRow = Math.Min(terrain.Rows - 1, row + step);
            var nextColumn = Math.Min(terrain.Columns - 1, column + step);
            var a = terrain.Vertex(column, row);
            var b = terrain.Vertex(nextColumn, row);
            var c = terrain.Vertex(nextColumn, nextRow);
            var d = terrain.Vertex(column, nextRow);
            var elevation = (a.Z + b.Z + c.Z + d.Z) * 0.25;
            var t = Math.Clamp((elevation - min) / Math.Max(1, max - min), 0, 1);
            var dx = b.Z - d.Z;
            var dy = d.Z - a.Z;
            var shade = Math.Clamp(0.94 + (dx - dy) / Math.Max(1, max - min) * 0.35, 0.78, 1.08);
            var color = TerrainColor(t, shade);
            var polygon = new Polygon2(new[] { new Point2(a.X, a.Y), new Point2(b.X, b.Y), new Point2(c.X, c.Y), new Point2(d.X, d.Y) });
            DrawPolygon(svg, polygon, scale, color, color, 0.25);
        }
    }

    private static string TerrainColor(double t, double shade)
    {
        var low = (r: 218, g: 229, b: 198);
        var high = (r: 188, g: 181, b: 155);
        int Channel(int a, int b) => (int)Math.Clamp((a + (b - a) * t) * shade, 0, 255);
        return $"#{Channel(low.r, high.r):x2}{Channel(low.g, high.g):x2}{Channel(low.b, high.b):x2}";
    }

    private static void DrawPolygon(StringBuilder svg, Polygon2 polygon, double scale, string fill, string stroke, double opacity)
    {
        svg.Append("<polygon fill=\"").Append(fill).Append("\" stroke=\"").Append(stroke)
            .Append("\" stroke-width=\"0.45\" opacity=\"").Append(F(opacity)).Append("\" points=\"");
        foreach (var p in polygon.Points)
            svg.Append(F(p.X * scale)).Append(',').Append(F(CurrentMapHeight - p.Y * scale)).Append(' ');
        svg.AppendLine("\"/>");
    }

    private static void DrawLine(StringBuilder svg, IReadOnlyList<Point2> points, double scale, string color, double width)
    {
        if (points.Count < 2) return;
        svg.Append("<polyline fill=\"none\" stroke=\"").Append(color).Append("\" stroke-width=\"").Append(F(width)).Append("\" points=\"");
        foreach (var p in points) svg.Append(F(p.X * scale)).Append(',').Append(F(CurrentMapHeight - p.Y * scale)).Append(' ');
        svg.AppendLine("\"/>");
    }

    [ThreadStatic] private static double _currentMapHeight;
    private static double CurrentMapHeight { get => _currentMapHeight; set => _currentMapHeight = value; }
    private static string F(double value) => value.ToString("0.##", CultureInfo.InvariantCulture);
}
