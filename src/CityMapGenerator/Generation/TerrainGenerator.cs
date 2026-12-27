using CityMapGenerator.Core;
using CityMapGenerator.Geometry;
using CityMapGenerator.Models;

namespace CityMapGenerator.Generation;

internal static class TerrainGenerator
{
    public static TerrainMesh Generate(MapGenerationSettings settings, PerlinNoise noise)
    {
        var terrain = settings.Terrain;
        var columns = (int)Math.Ceiling(settings.WidthMeters / terrain.GridSpacingMeters) + 1;
        var rows = (int)Math.Ceiling(settings.HeightMeters / terrain.GridSpacingMeters) + 1;
        var spacingX = settings.WidthMeters / (columns - 1);
        var spacingY = settings.HeightMeters / (rows - 1);
        var vertices = new Point3[columns * rows];

        for (var row = 0; row < rows; row++)
        {
            for (var column = 0; column < columns; column++)
            {
                var x = column * spacingX;
                var y = row * spacingY;
                var p = noise.Warp(new Point2(x, y), terrain.NoiseScaleMeters, terrain.DomainWarpStrengthMeters);
                var nx = p.X / terrain.NoiseScaleMeters;
                var ny = p.Y / terrain.NoiseScaleMeters;
                var broad = noise.Fractal(nx, ny, terrain.Octaves, 2.03, terrain.Roughness);
                var ridge = 1.0 - Math.Abs(noise.Fractal(nx * 0.55 + 12.4, ny * 0.55 - 7.6, 4));
                var signed = Math.Sign(broad) * Math.Pow(Math.Abs(broad), terrain.HillExponent);
                var elevation = terrain.BaseElevationMeters + terrain.HeightAmplitudeMeters * (signed * 0.78 + (ridge - 0.65) * 0.32);
                vertices[row * columns + column] = new Point3(x, y, elevation);
            }
        }

        return new TerrainMesh
        {
            Columns = columns,
            Rows = rows,
            Width = settings.WidthMeters,
            Height = settings.HeightMeters,
            SpacingX = spacingX,
            SpacingY = spacingY,
            Vertices = vertices
        };
    }

    public static TerrainMesh WithVertices(TerrainMesh source, Point3[] vertices) => new()
    {
        Columns = source.Columns,
        Rows = source.Rows,
        Width = source.Width,
        Height = source.Height,
        SpacingX = source.SpacingX,
        SpacingY = source.SpacingY,
        Vertices = vertices
    };
}
