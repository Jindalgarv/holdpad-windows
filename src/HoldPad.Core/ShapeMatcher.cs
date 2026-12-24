namespace HoldPad.Core;

/// <summary>Finds which taught shape a drawing looks like.</summary>
public static class ShapeMatcher
{
    /// <summary>How alike two drawings must be, from -1 to 1.</summary>
    internal const double AcceptedScore = 0.88;
    /// <summary>How far ahead of the runner-up the best shape must be.</summary>
    internal const double ClearLead = 0.01;
    /// <summary>How much direction of travel counts, compared with position.</summary>
    private const double DirectionWeight = 0.6;
    private const double LargestTilt = 20 * Math.PI / 180;
    /// <summary>The most a loop and an open stroke can score against each other. Always too low to match.</summary>
    private const double MixedLimit = 0.8;

    /// <summary>The one shape that clearly matches, or null.</summary>
    public static PadShape? Match(ShapeSample sample, IReadOnlyList<PadShape> shapes)
    {
        var ranked = shapes
            .Select(shape => (Shape: shape, Score: Score(sample, shape.Samples)))
            .OrderByDescending(entry => entry.Score)
            .ToList();
        if (ranked.Count == 0 || ranked[0].Score < AcceptedScore) return null;
        if (ranked.Count > 1 && ranked[0].Score - ranked[1].Score < ClearLead) return null;
        return ranked[0].Shape;
    }

    /// <summary>The best score against any of a shape's drawings.</summary>
    public static double Score(ShapeSample sample, IEnumerable<ShapeSample> samples) =>
        samples.Select(other => Score(sample, other)).DefaultIfEmpty(-1).Max();

    internal static double Score(ShapeSample a, ShapeSample b)
    {
        if (a.IsLoop != b.IsLoop) return Math.Min(Compare(a.Line, b.Line, 0), MixedLimit);
        if (!a.IsLoop) return Compare(a.Line, b.Line, 0);

        // A loop can start anywhere and go either way round.
        var best = -1.0;
        foreach (var other in b.Loops)
            for (var shift = 0; shift < other.Points.Length; shift++)
                best = Math.Max(best, Compare(a.Loops[0], other, shift));
        return best;
    }

    /// <summary>Compares two outlines after turning one by up to <see cref="LargestTilt"/> to line them up.</summary>
    private static double Compare(ShapeSample.Outline a, ShapeSample.Outline b, int shift)
    {
        var count = a.Points.Length;
        double along = 0, across = 0;
        for (var i = 0; i < count; i++)
        {
            var other = (i + shift) % count;
            var (p, q) = (a.Points[i], b.Points[other]);
            var (d, e) = (a.Directions[i], b.Directions[other]);
            along += (1 - DirectionWeight) * (p.X * q.X + p.Y * q.Y) + DirectionWeight * (d.X * e.X + d.Y * e.Y);
            across += (1 - DirectionWeight) * (p.X * q.Y - p.Y * q.X) + DirectionWeight * (d.X * e.Y - d.Y * e.X);
        }
        var tilt = Math.Clamp(Math.Atan2(across, along), -LargestTilt, LargestTilt);
        return along * Math.Cos(tilt) + across * Math.Sin(tilt);
    }
}

/// <summary>Collects the drawings for a new shape and checks that they agree.</summary>
public sealed class ShapeTeacher(IReadOnlyList<PadShape> otherShapes)
{
    public const int DrawingsNeeded = 3;
    /// <summary>New drawings must be at least this close to the first one.</summary>
    private const double SameShape = 0.85;
    /// <summary>Closer than this to another shape, and the two would be mixed up.</summary>
    private const double TooClose = 0.97;

    public enum Answer { Accepted, Finished, Different, Clashes, Unreadable }

    private readonly List<ShapeSample> samples = [];

    public IReadOnlyList<ShapeSample> Samples => samples;
    public bool IsFinished => samples.Count >= DrawingsNeeded;
    /// <summary>The existing shape that the last drawing looked too much like.</summary>
    public string? ClashingShape { get; private set; }

    public Answer Add(IEnumerable<PadPoint> stroke)
    {
        ClashingShape = null;
        if (IsFinished) return Answer.Finished;
        if (ShapeSample.From(stroke) is not { } sample) return Answer.Unreadable;

        ClashingShape = otherShapes.FirstOrDefault(s => ShapeMatcher.Score(sample, s.Samples) >= TooClose)?.Name;
        if (ClashingShape != null) return Answer.Clashes;
        if (samples.Count > 0 && ShapeMatcher.Score(sample, samples[0]) < SameShape) return Answer.Different;

        samples.Add(sample);
        return IsFinished ? Answer.Finished : Answer.Accepted;
    }
}
