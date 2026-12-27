using System.Globalization;

namespace CityMapGenerator.Geometry;

public readonly struct Point2 : IEquatable<Point2>
{
    public Point2(double x, double y)
    {
        X = x;
        Y = y;
    }

    public double X { get; }
    public double Y { get; }
    public double Length => Math.Sqrt(X * X + Y * Y);
    public double LengthSquared => X * X + Y * Y;

    public Point2 Normalized()
    {
        var length = Length;
        return length < 1e-9 ? new Point2(1, 0) : this / length;
    }

    public Point2 Perpendicular() => new(-Y, X);
    public Point2 Rotate(double angle) => new(X * Math.Cos(angle) - Y * Math.Sin(angle), X * Math.Sin(angle) + Y * Math.Cos(angle));
    public double DistanceTo(Point2 other) => (this - other).Length;
    public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"({X:0.###}; {Y:0.###})");
    public bool Equals(Point2 other) => X.Equals(other.X) && Y.Equals(other.Y);
    public override bool Equals(object? obj) => obj is Point2 other && Equals(other);
    public override int GetHashCode() => HashCode.Combine(X, Y);

    public static Point2 operator +(Point2 a, Point2 b) => new(a.X + b.X, a.Y + b.Y);
    public static Point2 operator -(Point2 a, Point2 b) => new(a.X - b.X, a.Y - b.Y);
    public static Point2 operator -(Point2 a) => new(-a.X, -a.Y);
    public static Point2 operator *(Point2 a, double value) => new(a.X * value, a.Y * value);
    public static Point2 operator *(double value, Point2 a) => a * value;
    public static Point2 operator /(Point2 a, double value) => new(a.X / value, a.Y / value);
    public static bool operator ==(Point2 a, Point2 b) => a.Equals(b);
    public static bool operator !=(Point2 a, Point2 b) => !a.Equals(b);

    public static double Dot(Point2 a, Point2 b) => a.X * b.X + a.Y * b.Y;
    public static double Cross(Point2 a, Point2 b) => a.X * b.Y - a.Y * b.X;
    public static Point2 Lerp(Point2 a, Point2 b, double t) => a + (b - a) * t;
}

public readonly struct Point3
{
    public Point3(double x, double y, double z)
    {
        X = x;
        Y = y;
        Z = z;
    }

    public double X { get; }
    public double Y { get; }
    public double Z { get; }
}
