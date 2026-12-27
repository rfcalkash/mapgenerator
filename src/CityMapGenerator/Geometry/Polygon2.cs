namespace CityMapGenerator.Geometry;

public sealed record Polygon2(IReadOnlyList<Point2> Points)
{
    public double SignedArea()
    {
        var area = 0.0;
        for (var i = 0; i < Points.Count; i++)
            area += Point2.Cross(Points[i], Points[(i + 1) % Points.Count]);
        return area * 0.5;
    }

    public double Area() => Math.Abs(SignedArea());

    public Point2 Centroid()
    {
        if (Points.Count == 0) return default;
        var sum = new Point2();
        foreach (var point in Points) sum += point;
        return sum / Points.Count;
    }

    public Bounds2 Bounds()
    {
        var minX = double.PositiveInfinity;
        var minY = double.PositiveInfinity;
        var maxX = double.NegativeInfinity;
        var maxY = double.NegativeInfinity;
        foreach (var p in Points)
        {
            minX = Math.Min(minX, p.X);
            minY = Math.Min(minY, p.Y);
            maxX = Math.Max(maxX, p.X);
            maxY = Math.Max(maxY, p.Y);
        }
        return new Bounds2(minX, minY, maxX, maxY);
    }
}

public readonly record struct Bounds2(double MinX, double MinY, double MaxX, double MaxY)
{
    public bool Intersects(Bounds2 other, double margin = 0) =>
        MinX - margin <= other.MaxX && MaxX + margin >= other.MinX &&
        MinY - margin <= other.MaxY && MaxY + margin >= other.MinY;

    public bool Contains(Point2 p, double margin = 0) =>
        p.X >= MinX - margin && p.X <= MaxX + margin && p.Y >= MinY - margin && p.Y <= MaxY + margin;
}
