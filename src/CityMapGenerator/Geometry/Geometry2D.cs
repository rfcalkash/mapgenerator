namespace CityMapGenerator.Geometry;

public static class Geometry2D
{
    public static bool Contains(Polygon2 polygon, Point2 point)
    {
        var inside = false;
        var points = polygon.Points;
        for (int i = 0, j = points.Count - 1; i < points.Count; j = i++)
        {
            var a = points[i];
            var b = points[j];
            if (((a.Y > point.Y) != (b.Y > point.Y)) &&
                point.X < (b.X - a.X) * (point.Y - a.Y) / (b.Y - a.Y) + a.X)
                inside = !inside;
        }
        return inside;
    }

    public static double DistanceToSegment(Point2 point, Point2 a, Point2 b, out double t)
    {
        var ab = b - a;
        var denominator = ab.LengthSquared;
        t = denominator < 1e-12 ? 0 : Math.Clamp(Point2.Dot(point - a, ab) / denominator, 0, 1);
        return point.DistanceTo(a + ab * t);
    }

    public static double DistanceToPolyline(Point2 point, IReadOnlyList<Point2> line)
    {
        var best = double.PositiveInfinity;
        for (var i = 1; i < line.Count; i++)
            best = Math.Min(best, DistanceToSegment(point, line[i - 1], line[i], out _));
        return best;
    }

    public static bool SegmentIntersection(Point2 a, Point2 b, Point2 c, Point2 d, out double t, out double u)
    {
        var r = b - a;
        var s = d - c;
        var denominator = Point2.Cross(r, s);
        t = u = 0;
        if (Math.Abs(denominator) < 1e-9) return false;
        var delta = c - a;
        t = Point2.Cross(delta, s) / denominator;
        u = Point2.Cross(delta, r) / denominator;
        return t is >= 0 and <= 1 && u is >= 0 and <= 1;
    }

    public static bool PolygonsOverlap(Polygon2 first, Polygon2 second)
    {
        if (!first.Bounds().Intersects(second.Bounds())) return false;
        for (var i = 0; i < first.Points.Count; i++)
        {
            var a = first.Points[i];
            var b = first.Points[(i + 1) % first.Points.Count];
            for (var j = 0; j < second.Points.Count; j++)
            {
                var c = second.Points[j];
                var d = second.Points[(j + 1) % second.Points.Count];
                if (SegmentIntersection(a, b, c, d, out _, out _)) return true;
            }
        }
        return Contains(first, second.Points[0]) || Contains(second, first.Points[0]);
    }

    public static Polygon2 Rectangle(Point2 center, Point2 axis, double width, double depth)
    {
        axis = axis.Normalized();
        var normal = axis.Perpendicular();
        var x = axis * (width * 0.5);
        var y = normal * (depth * 0.5);
        return new Polygon2(new[] { center - x - y, center + x - y, center + x + y, center - x + y });
    }

    public static Polygon2 OffsetPolyline(IReadOnlyList<Point2> line, double startOffset, double endOffset)
    {
        var left = new List<Point2>();
        var right = new List<Point2>();
        for (var i = 0; i < line.Count; i++)
        {
            var tangent = i == 0 ? line[1] - line[0] : i == line.Count - 1 ? line[^1] - line[^2] : line[i + 1] - line[i - 1];
            var normal = tangent.Normalized().Perpendicular();
            left.Add(line[i] + normal * startOffset);
            right.Add(line[i] + normal * endOffset);
        }
        right.Reverse();
        left.AddRange(right);
        return new Polygon2(left);
    }

    public static double PolylineLength(IReadOnlyList<Point2> line)
    {
        var result = 0.0;
        for (var i = 1; i < line.Count; i++) result += line[i - 1].DistanceTo(line[i]);
        return result;
    }
}
