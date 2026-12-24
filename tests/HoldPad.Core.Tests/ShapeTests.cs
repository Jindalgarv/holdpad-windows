namespace HoldPad.Core.Tests;

public class ShapeTests
{
    private readonly IReadOnlyList<PadShape> starters = StarterShapes.All;
    private readonly PadPoint[] vShape = [new(0.30, 0.70), new(0.45, 0.20), new(0.60, 0.70)];
    private readonly PadPoint[] line = [new(0.3, 0.5), new(0.7, 0.5)];

    /// <summary>A circle that can start anywhere, run either way and stop short of closing.</summary>
    private static PadPoint[] Circle(
        double x = 0.5, double y = 0.4, double radius = 0.2, double start = 0, int direction = 1, double gap = 0) =>
        [.. Enumerable.Range(0, 41).Select(step =>
        {
            var angle = start + direction * step / 40.0 * (2 * Math.PI - gap);
            return new PadPoint(x + radius * Math.Sin(angle) / PadPoint.Aspect, y + radius * Math.Cos(angle));
        })];

    private string? Match(PadPoint[] stroke) => ShapeMatcher.Match(ShapeSample.From(stroke)!, starters)?.Name;

    [Fact]
    public void Circle_matches_from_any_start_in_either_direction()
    {
        Assert.Equal("Circle", Match(Circle()));
        Assert.Equal("Circle", Match(Circle(0.4, 0.5, 0.15, Math.PI, -1, 0.4)));
    }

    [Fact]
    public void Size_place_and_slight_tilt_do_not_matter() =>
        Assert.Equal("Z", Match([new(0.25, 0.70), new(0.70, 0.76), new(0.30, 0.14), new(0.75, 0.20)]));

    [Fact]
    public void Other_drawings_match_nothing()
    {
        Assert.Null(Match([new(0.65, 0.7), new(0.35, 0.7), new(0.65, 0.2), new(0.35, 0.2)])); // a mirrored Z
        Assert.Null(Match(line));
        Assert.Null(Match(vShape));
    }

    [Fact]
    public void An_unclear_choice_matches_nothing()
    {
        var sample = ShapeSample.From(vShape)!;
        var action = new PadAction(ActionKind.Keys, "ctrl+z");
        Assert.Null(ShapeMatcher.Match(sample, [new("A", action, [sample]), new("B", action, [sample])]));
        Assert.Null(ShapeMatcher.Match(sample, []));
    }

    [Fact]
    public void Strokes_with_nothing_to_read_are_refused()
    {
        Assert.Null(ShapeSample.From([]));
        Assert.Null(ShapeSample.From([new(0.5, 0.5)]));
        Assert.Null(ShapeSample.From(Enumerable.Repeat(new PadPoint(0.5, 0.5), 9)));
        Assert.Null(ShapeSample.From([new(double.NaN, 0.5), new(0.5, 0.5)]));
    }

    [Fact]
    public void Drawings_survive_saving()
    {
        foreach (var stroke in new[] { Circle(), vShape })
        {
            var sample = ShapeSample.From(stroke)!;
            Assert.True(ShapeMatcher.Score(sample, ShapeSample.Parse(sample.ToString())!) > 0.99);
        }
    }

    [Fact]
    public void Teaching_needs_three_similar_drawings()
    {
        var teacher = new ShapeTeacher(starters);
        Assert.Equal(ShapeTeacher.Answer.Accepted, teacher.Add(vShape));
        Assert.Equal(ShapeTeacher.Answer.Different, teacher.Add(line));
        Assert.Equal(ShapeTeacher.Answer.Unreadable, teacher.Add([]));
        Assert.Equal(ShapeTeacher.Answer.Accepted, teacher.Add([new(0.32, 0.66), new(0.45, 0.22), new(0.60, 0.72)]));
        Assert.Equal(ShapeTeacher.Answer.Finished, teacher.Add(vShape));
        Assert.Equal(3, teacher.Samples.Count);
    }

    [Fact]
    public void Teaching_refuses_a_shape_that_already_exists()
    {
        var teacher = new ShapeTeacher(starters);
        Assert.Equal(ShapeTeacher.Answer.Clashes, teacher.Add(Circle()));
        Assert.Equal("Circle", teacher.ClashingShape);
    }
}
