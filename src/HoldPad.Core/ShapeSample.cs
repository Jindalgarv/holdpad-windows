using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace HoldPad.Core;

/// <summary>One drawing of a shape, reduced to evenly spaced points so drawings can be compared.</summary>
[JsonConverter(typeof(ShapeSampleConverter))]
public sealed class ShapeSample
{
    internal const int PointCount = 48;
    /// <summary>A stroke counts as a loop when its ends are this close, compared with its size.</summary>
    internal const double LoopGap = 0.45;

    /// <summary>Position and direction of travel at each point, centred and scaled to a standard size.</summary>
    internal sealed record Outline(PadPoint[] Points, PadPoint[] Directions);

    private ShapeSample(PadPoint[] points, Outline line, Outline[] loops)
    {
        Points = points;
        Line = line;
        Loops = loops;
    }

    /// <summary>The drawing in touchpad coordinates, for showing and saving.</summary>
    public IReadOnlyList<PadPoint> Points { get; }
    internal Outline Line { get; }
    /// <summary>Filled only when the drawing is a loop: the same loop drawn each way round.</summary>
    internal Outline[] Loops { get; }

    public bool IsLoop => Loops.Length > 0;

    /// <summary>Returns null when there is nothing to compare, such as a stroke that never moved.</summary>
    public static ShapeSample? From(IEnumerable<PadPoint> stroke)
    {
        var real = stroke.Where(p => double.IsFinite(p.X) && double.IsFinite(p.Y)).ToList();
        var even = Resample(real, PointCount);
        if (even == null) return null;

        // Work in square units from here on, so the comparison sees the shape the finger drew.
        var square = even.Select(ToSquare).ToArray();
        var size = Math.Max(
            square.Max(p => p.X) - square.Min(p => p.X),
            square.Max(p => p.Y) - square.Min(p => p.Y));

        Outline[] loops = [];
        if (even[0].DistanceTo(even[^1]) < LoopGap * size && Length(even) > 2 * size
            && Resample([.. real, real[0]], PointCount + 1) is { } closed)
        {
            var loop = closed.SkipLast(1).Select(ToSquare).ToArray();
            loops = [MakeOutline(loop, isLoop: true), MakeOutline([.. loop.Reverse()], isLoop: true)];
        }
        return new ShapeSample(even, MakeOutline(square, isLoop: false), loops);
    }

    private static PadPoint ToSquare(PadPoint p) => new(p.X * PadPoint.Aspect, p.Y);

    internal static double Length(IReadOnlyList<PadPoint> path)
    {
        var total = 0.0;
        for (var i = 1; i < path.Count; i++) total += path[i - 1].DistanceTo(path[i]);
        return total;
    }

    /// <summary>Places <paramref name="count"/> points at equal distances along the path.</summary>
    private static PadPoint[]? Resample(IReadOnlyList<PadPoint> path, int count)
    {
        var total = Length(path);
        if (path.Count < 2 || total <= 0.0001) return null;

        var result = new PadPoint[count];
        result[0] = path[0];
        result[^1] = path[^1];
        var segment = 1;
        var travelled = 0.0;
        for (var step = 1; step < count - 1; step++)
        {
            var target = total * step / (count - 1);
            while (segment < path.Count - 1 && travelled + path[segment - 1].DistanceTo(path[segment]) < target)
            {
                travelled += path[segment - 1].DistanceTo(path[segment]);
                segment++;
            }
            var (from, to) = (path[segment - 1], path[segment]);
            var size = from.DistanceTo(to);
            var part = size > 0 ? Math.Min(1, (target - travelled) / size) : 0;
            result[step] = new PadPoint(from.X + (to.X - from.X) * part, from.Y + (to.Y - from.Y) * part);
        }
        return result;
    }

    private static Outline MakeOutline(PadPoint[] path, bool isLoop)
    {
        var count = path.Length;
        var centre = new PadPoint(path.Average(p => p.X), path.Average(p => p.Y));
        var size = Math.Sqrt(path.Sum(p => Square(p.X - centre.X) + Square(p.Y - centre.Y)));
        var scale = size > 0 ? 1 / size : 0;

        var points = new PadPoint[count];
        var directions = new PadPoint[count];
        for (var i = 0; i < count; i++)
        {
            points[i] = new PadPoint((path[i].X - centre.X) * scale, (path[i].Y - centre.Y) * scale);

            var before = isLoop ? (i + count - 2) % count : Math.Max(i - 2, 0);
            var after = isLoop ? (i + 2) % count : Math.Min(i + 2, count - 1);
            var dx = path[after].X - path[before].X;
            var dy = path[after].Y - path[before].Y;
            var length = Math.Sqrt(dx * dx + dy * dy);
            var unit = length > 0 ? 1 / (length * Math.Sqrt(count)) : 0;
            directions[i] = new PadPoint(dx * unit, dy * unit);
        }
        return new Outline(points, directions);
    }

    private static double Square(double value) => value * value;

    /// <summary>One short line, such as "120,800 131,799 …", in thousandths of the pad. The Mac app uses the same format.</summary>
    public override string ToString() => string.Join(' ', Points.Select(p =>
        string.Create(CultureInfo.InvariantCulture, $"{Math.Round(p.X * 1000)},{Math.Round(p.Y * 1000)}")));

    public static ShapeSample? Parse(string text)
    {
        var points = new List<PadPoint>();
        foreach (var pair in text.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            var numbers = pair.Split(',');
            if (numbers.Length == 2
                && double.TryParse(numbers[0], NumberStyles.Float, CultureInfo.InvariantCulture, out var x)
                && double.TryParse(numbers[1], NumberStyles.Float, CultureInfo.InvariantCulture, out var y))
                points.Add(new PadPoint(x / 1000, y / 1000));
        }
        return From(points);
    }
}

internal sealed class ShapeSampleConverter : JsonConverter<ShapeSample>
{
    public override ShapeSample Read(ref Utf8JsonReader reader, Type type, JsonSerializerOptions options)
    {
        var text = reader.TokenType == JsonTokenType.String ? reader.GetString() : null;
        return (text == null ? null : ShapeSample.Parse(text)) ?? throw new JsonException();
    }

    public override void Write(Utf8JsonWriter writer, ShapeSample value, JsonSerializerOptions options) =>
        writer.WriteStringValue(value.ToString());
}
