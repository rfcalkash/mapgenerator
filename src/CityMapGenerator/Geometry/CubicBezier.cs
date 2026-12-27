namespace CityMapGenerator.Geometry;

public sealed record CubicBezier(Point2 A, Point2 B, Point2 C, Point2 D)
{
    public Point2 Evaluate(double t)
    {
        var u = 1.0 - t;
        return A * (u * u * u) + B * (3.0 * u * u * t) + C * (3.0 * u * t * t) + D * (t * t * t);
    }

    public Point2 Tangent(double t)
    {
        var u = 1.0 - t;
        var tangent = (B - A) * (3.0 * u * u) + (C - B) * (6.0 * u * t) + (D - C) * (3.0 * t * t);
        return tangent.LengthSquared < 1e-12 ? (D - A).Normalized() : tangent.Normalized();
    }

    public IReadOnlyList<Point2> Sample(int segments)
    {
        segments = Math.Max(1, segments);
        var points = new Point2[segments + 1];
        for (var i = 0; i <= segments; i++)
            points[i] = Evaluate((double)i / segments);
        return points;
    }

    public double ApproximateLength(int segments = 16)
    {
        var points = Sample(segments);
        var length = 0.0;
        for (var i = 1; i < points.Count; i++)
            length += points[i - 1].DistanceTo(points[i]);
        return length;
    }

    public (CubicBezier Left, CubicBezier Right) Split(double t)
    {
        var ab = Point2.Lerp(A, B, t);
        var bc = Point2.Lerp(B, C, t);
        var cd = Point2.Lerp(C, D, t);
        var abc = Point2.Lerp(ab, bc, t);
        var bcd = Point2.Lerp(bc, cd, t);
        var middle = Point2.Lerp(abc, bcd, t);
        return (new CubicBezier(A, ab, abc, middle), new CubicBezier(middle, bcd, cd, D));
    }

    public static CubicBezier FromPolyline(Point2 previous, Point2 start, Point2 end, Point2 next)
    {
        var length = start.DistanceTo(end);
        var startDirection = (end - previous).Normalized();
        var endDirection = (next - start).Normalized();
        return new CubicBezier(
            start,
            start + startDirection * (length / 3.0),
            end - endDirection * (length / 3.0),
            end);
    }
}
