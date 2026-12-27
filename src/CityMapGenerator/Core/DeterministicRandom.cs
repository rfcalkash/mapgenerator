namespace CityMapGenerator.Core;

/// <summary>Small, reproducible PRNG whose sequence does not depend on the .NET version.</summary>
public sealed class DeterministicRandom
{
    private ulong _state;

    public DeterministicRandom(int seed)
    {
        _state = (ulong)seed + 0x9E3779B97F4A7C15UL;
        NextUInt64();
    }

    public ulong NextUInt64()
    {
        _state += 0x9E3779B97F4A7C15UL;
        var z = _state;
        z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
        z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
        return z ^ (z >> 31);
    }

    public double NextDouble() => (NextUInt64() >> 11) * (1.0 / 9007199254740992.0);
    public int Next(int minInclusive, int maxExclusive)
    {
        var range = (long)maxExclusive - minInclusive;
        return (int)(minInclusive + (long)(NextDouble() * range));
    }
    public double Range(double min, double max) => min + (max - min) * NextDouble();
    public bool Chance(double probability) => NextDouble() < probability;
    public T Pick<T>(IReadOnlyList<T> values) => values[Next(0, values.Count)];

    public double NextGaussian()
    {
        var u1 = Math.Max(1e-12, NextDouble());
        var u2 = NextDouble();
        return Math.Sqrt(-2.0 * Math.Log(u1)) * Math.Cos(2.0 * Math.PI * u2);
    }
}
