using CityMapGenerator.Core;
using CityMapGenerator.Geometry;
using CityMapGenerator.Models;

namespace CityMapGenerator.Generation;

internal sealed record RoadDraft(
    List<Point2> Points,
    RoadClass Class,
    double Width,
    int? CorridorId = null,
    bool IsRingRoad = false,
    int InterchangeId = -1,
    double StartLiftMeters = 0,
    double EndLiftMeters = 0,
    int DistrictId = -1,
    int RoundaboutId = -1);

internal sealed record GradeCrossing(
    int Id,
    Point2 Position,
    int LowerDraftIndex,
    int UpperDraftIndex,
    double AngleDegrees,
    bool HasRamps,
    double RadiusMeters = 150,
    double ApproachRadiusMeters = 310,
    double ClearanceMeters = 6.5);

internal static class InterchangePlanner
{
    public static List<GradeCrossing> Plan(List<RoadDraft> drafts, MapGenerationSettings settings, HydrologyQuery hydrology, DeterministicRandom random)
    {
        var crossings = new List<GradeCrossing>();
        if (!settings.City.GenerateInterchanges) return crossings;
        var majorCount = drafts.Count;
        for (var i = 0; i < majorCount; i++)
        for (var j = i + 1; j < majorCount; j++)
        {
            if (!IsMajor(drafts[i]) || !IsMajor(drafts[j]) || drafts[i].CorridorId == drafts[j].CorridorId) continue;
            if (!FindCrossing(drafts[i], drafts[j], out var position, out var angle)) continue;
            if (hydrology.IsWater(position, 25)) continue;
            var acute = angle < settings.City.MinimumMajorIntersectionAngleDegrees;
            if (!acute && !random.Chance(settings.City.InterchangeProbability)) continue;
            var crowded = crossings.Any(c => c.Position.DistanceTo(position) < 280);
            if (crowded && !acute) continue;
            // A stable corridor priority prevents cycles where A passes over B and B over A nearby.
            var upper = (drafts[i].CorridorId ?? i) > (drafts[j].CorridorId ?? j) ? i : j;
            var lower = upper == i ? j : i;
            var crossing = new GradeCrossing(crossings.Count, position, lower, upper, angle, !crowded, ClearanceMeters: settings.City.InterchangeClearanceMeters);
            crossings.Add(crossing);
            if (!crowded) AddDiamondRamps(drafts, i, j, upper, crossing, settings);
        }
        return crossings;
    }

    private static bool IsMajor(RoadDraft draft) => draft.Class == RoadClass.Arterial || draft.IsRingRoad;

    private static bool FindCrossing(RoadDraft first, RoadDraft second, out Point2 position, out double angle)
    {
        for (var i = 0; i < first.Points.Count - 1; i++)
        for (var j = 0; j < second.Points.Count - 1; j++)
        {
            if (!Geometry2D.SegmentIntersection(first.Points[i], first.Points[i + 1], second.Points[j], second.Points[j + 1], out _, out _)) continue;
            position = Point2.Lerp(first.Points[i], first.Points[i + 1],
                Geometry2D.SegmentIntersection(first.Points[i], first.Points[i + 1], second.Points[j], second.Points[j + 1], out var t, out _) ? t : 0);
            var a = (first.Points[i + 1] - first.Points[i]).Normalized();
            var b = (second.Points[j + 1] - second.Points[j]).Normalized();
            angle = Math.Acos(Math.Clamp(Math.Abs(Point2.Dot(a, b)), 0, 1)) * 180 / Math.PI;
            return true;
        }
        position = default;
        angle = 90;
        return false;
    }

    private static void AddDiamondRamps(List<RoadDraft> drafts, int firstIndex, int secondIndex, int upperIndex, GradeCrossing crossing, MapGenerationSettings settings)
    {
        var first = PointAlong(drafts[firstIndex], crossing.Position, -145);
        var firstBack = PointAlong(drafts[firstIndex], crossing.Position, 145);
        var second = PointAlong(drafts[secondIndex], crossing.Position, -145);
        var secondBack = PointAlong(drafts[secondIndex], crossing.Position, 145);
        var firstPoints = new[] { first, firstBack };
        var secondPoints = new[] { second, secondBack };
        var lift = settings.City.InterchangeClearanceMeters;
        foreach (var a in firstPoints)
        foreach (var b in secondPoints)
        {
            // Opposite quadrants would cross the centre; retain the two natural quadrants per direction pair.
            var midpoint = (a + b) * 0.5;
            if (midpoint.DistanceTo(crossing.Position) < 55) continue;
            var control = crossing.Position + (midpoint - crossing.Position) * 0.12;
            var points = SampleQuadratic(a, control, b, 16);
            var startLift = firstIndex == upperIndex ? lift : 0;
            var endLift = secondIndex == upperIndex ? lift : 0;
            drafts.Add(new RoadDraft(points, RoadClass.Ramp, 6.5, InterchangeId: crossing.Id,
                StartLiftMeters: startLift, EndLiftMeters: endLift));
        }
    }

    private static Point2 PointAlong(RoadDraft draft, Point2 center, double signedDistance)
    {
        var nearest = 0;
        var best = double.PositiveInfinity;
        for (var i = 0; i < draft.Points.Count; i++)
        {
            var distance = draft.Points[i].DistanceTo(center);
            if (distance >= best) continue;
            best = distance;
            nearest = i;
        }
        var remaining = Math.Abs(signedDistance);
        var step = signedDistance < 0 ? -1 : 1;
        var index = nearest;
        while (remaining > 0)
        {
            var next = index + step;
            if (next < 0 || next >= draft.Points.Count) break;
            var length = draft.Points[index].DistanceTo(draft.Points[next]);
            if (length >= remaining)
                return Point2.Lerp(draft.Points[index], draft.Points[next], remaining / length);
            remaining -= length;
            index = next;
        }
        return draft.Points[index];
    }

    private static List<Point2> SampleQuadratic(Point2 a, Point2 b, Point2 c, int segments)
    {
        var result = new List<Point2>();
        for (var i = 0; i <= segments; i++)
        {
            var t = (double)i / segments;
            var u = 1 - t;
            result.Add(a * (u * u) + b * (2 * u * t) + c * (t * t));
        }
        return result;
    }
}
