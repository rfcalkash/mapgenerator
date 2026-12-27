using CityMapGenerator.Geometry;

namespace CityMapGenerator.Core;

public sealed class PerlinNoise
{
    private readonly int[] _p = new int[512];

    public PerlinNoise(DeterministicRandom random)
    {
        var permutation = Enumerable.Range(0, 256).ToArray();
        for (var i = permutation.Length - 1; i > 0; i--)
        {
            var j = random.Next(0, i + 1);
            (permutation[i], permutation[j]) = (permutation[j], permutation[i]);
        }
        for (var i = 0; i < 512; i++)
            _p[i] = permutation[i & 255];
    }

    public double Noise(double x, double y)
    {
        var xi = (int)Math.Floor(x) & 255;
        var yi = (int)Math.Floor(y) & 255;
        var xf = x - Math.Floor(x);
        var yf = y - Math.Floor(y);
        var u = Fade(xf);
        var v = Fade(yf);
        var aa = _p[_p[xi] + yi];
        var ab = _p[_p[xi] + yi + 1];
        var ba = _p[_p[xi + 1] + yi];
        var bb = _p[_p[xi + 1] + yi + 1];
        var x1 = Lerp(Gradient(aa, xf, yf), Gradient(ba, xf - 1, yf), u);
        var x2 = Lerp(Gradient(ab, xf, yf - 1), Gradient(bb, xf - 1, yf - 1), u);
        return Lerp(x1, x2, v);
    }

    public double Fractal(double x, double y, int octaves = 5, double lacunarity = 2.0, double gain = 0.5)
    {
        var amplitude = 1.0;
        var frequency = 1.0;
        var sum = 0.0;
        var normalization = 0.0;
        for (var i = 0; i < octaves; i++)
        {
            sum += Noise(x * frequency, y * frequency) * amplitude;
            normalization += amplitude;
            amplitude *= gain;
            frequency *= lacunarity;
        }
        return sum / normalization;
    }

    public Point2 Warp(Point2 point, double scale, double strength)
    {
        var dx = Fractal(point.X / scale + 17.3, point.Y / scale - 8.1, 3);
        var dy = Fractal(point.X / scale - 31.7, point.Y / scale + 22.9, 3);
        return point + new Point2(dx, dy) * strength;
    }

    private static double Fade(double t) => t * t * t * (t * (t * 6 - 15) + 10);
    private static double Lerp(double a, double b, double t) => a + (b - a) * t;

    private static double Gradient(int hash, double x, double y)
    {
        return (hash & 7) switch
        {
            0 => x + y,
            1 => -x + y,
            2 => x - y,
            3 => -x - y,
            4 => x,
            5 => -x,
            6 => y,
            _ => -y
        };
    }
}
