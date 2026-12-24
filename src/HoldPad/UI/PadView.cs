using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace HoldPad;

/// <summary>What the middle of the on-screen pad is showing.</summary>
internal abstract record PadCentre
{
    /// <summary>The current track, or a reminder of the shapes.</summary>
    public sealed record Resting : PadCentre;
    /// <summary>A slider is moving. The level is null when it can't be changed.</summary>
    public sealed record Level(SliderControl Control, double? Value) : PadCentre;
    public sealed record Drawing : PadCentre;
    public sealed record Result(string Text, bool Succeeded) : PadCentre;
}

/// <summary>Everything the on-screen pad shows.</summary>
internal sealed record PadPicture
{
    public PadSettings Settings { get; init; } = new();
    public double? LeftLevel { get; init; }
    public double? RightLevel { get; init; }
    public PadEdge? ActiveEdge { get; init; }
    public int? Highlighted { get; init; }
    public IReadOnlyList<PadPoint> Stroke { get; init; } = [];
    public PadPoint? Finger { get; init; }
    public PadCentre Centre { get; init; } = new PadCentre.Resting();
    public Track? Track { get; init; }
}

/// <summary>Draws the pad to the same proportions as the real zones, so it works as a map for the finger.</summary>
internal sealed class PadView : FrameworkElement
{
    public const double PadWidth = 400, PadHeight = 250;
    private const double EdgeWidth = PadWidth * PadLayout.EdgeWidth;

    private static readonly Geometry PreviousIcon = Icon("M-0.5,-7.5 V7.5 L-12.5,0 Z M12.5,-7.5 V7.5 L0.5,0 Z");
    private static readonly Geometry NextIcon = Icon("M-12.5,-7.5 V7.5 L-0.5,0 Z M0.5,-7.5 V7.5 L12.5,0 Z");
    private static readonly Geometry PlayIcon = Icon("M-12,-7.5 V7.5 L0,0 Z M2,-7.5 H5.5 V7.5 H2 Z M8,-7.5 H11.5 V7.5 H8 Z");
    private static readonly Geometry SpeakerIcon = Icon("M-7,-2.5 H-3.5 L0.5,-6 V6 L-3.5,2.5 H-7 Z");
    private static readonly Geometry SoundIcon = Icon("M3,-2.5 Q5,0 3,2.5 M6,-4.5 Q9.5,0 6,4.5");
    private static readonly Geometry SilentIcon = Icon("M3,-2.5 L8,2.5 M8,-2.5 L3,2.5");
    private static readonly Geometry TickIcon = Icon("M-6,0.5 L-1.5,5 L6.5,-4.5");

    private PadPicture picture = new();
    private byte[]? coverSource;
    private ImageSource? cover;

    public PadView()
    {
        Width = PadWidth;
        Height = PadHeight;
    }

    public PadPicture Picture
    {
        get => picture;
        set
        {
            if (value == picture) return;
            picture = value;
            InvalidateVisual();
        }
    }

    private double StripHeight => picture.Settings.Buttons.Count == 0 ? 0 : PadHeight * PadLayout.StripHeight;

    private static Geometry Icon(string path)
    {
        var geometry = Geometry.Parse(path);
        geometry.Freeze();
        return geometry;
    }

    protected override void OnRender(DrawingContext draw)
    {
        draw.DrawRoundedRectangle(Theme.Pad, new Pen(Theme.Line, 1), new Rect(0.5, 0.5, PadWidth - 1, PadHeight - 1), 22, 22);
        DrawButtons(draw);
        if (picture.Settings.LeftEdge != SliderControl.Off)
            DrawSlider(draw, EdgeWidth / 2, picture.Settings.LeftEdge, picture.LeftLevel, picture.ActiveEdge == PadEdge.Left);
        if (picture.Settings.RightEdge != SliderControl.Off)
            DrawSlider(draw, PadWidth - EdgeWidth / 2, picture.Settings.RightEdge, picture.RightLevel, picture.ActiveEdge == PadEdge.Right);

        // A finished drawing stays visible behind its result, but faintly.
        draw.PushOpacity(picture.Centre is PadCentre.Drawing ? 1 : 0.18);
        DrawStroke(draw, picture.Stroke, new Rect(0, 0, PadWidth, PadHeight), Theme.Accent, 5);
        draw.Pop();

        DrawCentre(draw, new Rect(EdgeWidth, StripHeight, PadWidth - 2 * EdgeWidth, PadHeight - StripHeight));
        if (picture.Finger is { } finger) DrawFinger(draw, finger, new Rect(0, 0, PadWidth, PadHeight));
    }

    /// <summary>Draws a finger's path, scaled from touchpad positions to <paramref name="area"/>.</summary>
    public static void DrawStroke(DrawingContext draw, IReadOnlyList<PadPoint> points, Rect area, Brush brush, double width)
    {
        if (points.Count < 2) return;
        var path = new StreamGeometry();
        using (var pen = path.Open())
        {
            pen.BeginFigure(Place(points[0], area), isFilled: false, isClosed: false);
            pen.PolyLineTo([.. points.Skip(1).Select(point => Place(point, area))], isStroked: true, isSmoothJoin: true);
        }
        path.Freeze();
        draw.DrawGeometry(null, Theme.Stroke(brush, width), path);
    }

    /// <summary>Shows where a finger is, so you can find a zone without looking at your hand.</summary>
    public static void DrawFinger(DrawingContext draw, PadPoint finger, Rect area) =>
        draw.DrawEllipse(new SolidColorBrush(Color.FromArgb(0x48, 255, 255, 255)),
            new Pen(new SolidColorBrush(Color.FromArgb(0xD9, 255, 255, 255)), 1.5), Place(finger, area), 10.5, 10.5);

    private static Point Place(PadPoint point, Rect area) =>
        new(area.X + area.Width * point.X, area.Y + area.Height * (1 - point.Y));

    // Edges

    private void DrawButtons(DrawingContext draw)
    {
        var buttons = picture.Settings.Buttons;
        if (buttons.Count == 0) return;
        const double margin = 8, gap = 6;
        var width = (PadWidth - 2 * margin - gap * (buttons.Count - 1)) / buttons.Count;
        for (var i = 0; i < buttons.Count; i++)
        {
            var area = new Rect(margin + i * (width + gap), margin, width, StripHeight - margin - 2);
            var isActive = picture.Highlighted == i;
            var ink = isActive ? Theme.Ink : Theme.Text;
            draw.DrawRoundedRectangle(isActive ? Theme.Accent : Theme.Key, null, area, 12, 12);

            var centre = new Point(area.X + area.Width / 2, area.Y + area.Height / 2);
            var icon = buttons[i].Action is { Type: ActionKind.Media } action
                ? action.Media switch
                {
                    MediaCommand.Previous => PreviousIcon,
                    MediaCommand.Next => NextIcon,
                    MediaCommand.PlayPause => PlayIcon,
                    _ => null,
                }
                : null;
            if (icon != null) DrawIcon(draw, icon, centre, ink, null);
            else DrawText(draw, buttons[i].Title, 13, FontWeights.Medium, ink, area.Width - 12, 1, centre);
        }
    }

    private void DrawSlider(DrawingContext draw, double x, SliderControl control, double? level, bool isActive)
    {
        const double bottomGap = 36;
        var top = StripHeight + 12;
        var width = isActive ? 20.0 : 12.0;
        var track = new Rect(x - width / 2, top, width, PadHeight - bottomGap - top);
        var shape = new RectangleGeometry(track, width / 2, width / 2);
        draw.PushClip(shape);
        draw.DrawRectangle(Theme.Key, null, track);
        var height = track.Height * Math.Clamp(level ?? 0, 0, 1);
        draw.DrawRectangle(isActive ? Theme.Accent : Theme.Level, null, new Rect(track.X, track.Bottom - height, width, height));
        draw.Pop();

        var ink = isActive ? Theme.Accent : Theme.Quiet;
        var centre = new Point(x, PadHeight - 20);
        if (control == SliderControl.Volume)
        {
            var speaker = new Point(centre.X - 1, centre.Y);
            DrawIcon(draw, SpeakerIcon, speaker, ink, null);
            DrawIcon(draw, level == 0 ? SilentIcon : SoundIcon, speaker, null, Theme.Stroke(ink, 1.6));
        }
        else
        {
            draw.DrawEllipse(ink, null, centre, 3.2, 3.2);
            for (var ray = 0; ray < 8; ray++)
            {
                var direction = new Vector(Math.Cos(ray * Math.PI / 4), Math.Sin(ray * Math.PI / 4));
                draw.DrawLine(Theme.Stroke(ink, 1.6), centre + direction * 5.6, centre + direction * 7.6);
            }
        }
    }

    private static void DrawIcon(DrawingContext draw, Geometry icon, Point centre, Brush? fill, Pen? pen)
    {
        draw.PushTransform(new TranslateTransform(centre.X, centre.Y));
        draw.DrawGeometry(fill, pen, icon);
        draw.Pop();
    }

    // Middle

    private void DrawCentre(DrawingContext draw, Rect area)
    {
        var middle = new Point(area.X + area.Width / 2, area.Y + area.Height / 2);
        switch (picture.Centre)
        {
            case PadCentre.Level(var control, { } level):
                DrawText(draw, $"{Math.Round(level * 100)}%", 46, FontWeights.SemiBold, Theme.Text, area.Width, 1, new(middle.X, middle.Y - 8));
                DrawText(draw, Label(control), 14, FontWeights.Normal, Theme.Quiet, area.Width, 1, new(middle.X, middle.Y + 30));
                break;

            case PadCentre.Level(var control, null):
                DrawText(draw, $"{Label(control)} can’t be changed on this device", 15, FontWeights.Medium, Theme.Text, area.Width - 48, 3, middle);
                break;

            case PadCentre.Result(var text, var succeeded):
                var badge = new Point(middle.X, middle.Y - 20);
                if (succeeded)
                {
                    draw.DrawEllipse(Theme.Accent, null, badge, 14, 14);
                    DrawIcon(draw, TickIcon, badge, null, Theme.Stroke(Theme.Ink, 2.6));
                }
                else
                {
                    draw.DrawEllipse(null, new Pen(Theme.Quiet, 2.2), badge, 13, 13);
                    DrawText(draw, "?", 17, FontWeights.SemiBold, Theme.Quiet, 28, 1, badge);
                }
                DrawText(draw, text, 17, FontWeights.SemiBold, Theme.Text, area.Width - 32, 2, new(middle.X, middle.Y + 20));
                break;

            case PadCentre.Resting when picture.Track is { } track:
                DrawTrack(draw, track, area);
                break;

            case PadCentre.Resting:
                DrawShapeReminder(draw, middle);
                break;
        }
    }

    private static string Label(SliderControl control) => control == SliderControl.Volume ? "Volume" : "Brightness";

    private void DrawTrack(DrawingContext draw, Track track, Rect area)
    {
        const double coverSize = 92, gap = 14;
        var image = Cover(track.Cover);
        var left = image == null ? area.X + 18 : area.X + 14 + coverSize + gap;
        var width = area.Right - 14 - left;

        var title = Format(track.Title, image == null ? 19 : 17, FontWeights.SemiBold, track.IsPlaying ? Theme.Text : Theme.Quiet, width, image == null ? 2 : 3);
        var artist = track.Artist == null ? null : Format(track.Artist, 14, FontWeights.Normal, Theme.Quiet, width, 1);
        var paused = track.IsPlaying ? null : Format("Paused", 12, FontWeights.Medium, Theme.Quiet, width, 1);
        FormattedText[] lines = [.. new[] { title, artist, paused }.OfType<FormattedText>()];
        const double spacing = 4;
        var height = lines.Sum(line => line.Height) + spacing * (lines.Length - 1);
        var y = area.Y + (area.Height - height) / 2;

        if (image != null)
        {
            // Keep the cover and its text together in the middle.
            var textWidth = lines.Max(line => line.Width);
            var shift = Math.Max(0, (width - textWidth) / 2);
            left += shift;
            var frame = new Rect(area.X + 14 + shift, area.Y + (area.Height - coverSize) / 2, coverSize, coverSize);
            draw.PushClip(new RectangleGeometry(frame, 10, 10));
            draw.PushOpacity(track.IsPlaying ? 1 : 0.55);
            var scale = Math.Max(coverSize / image.Width, coverSize / image.Height);
            var size = new Size(image.Width * scale, image.Height * scale);
            draw.DrawImage(image, new Rect(new Point(frame.X + (coverSize - size.Width) / 2, frame.Y + (coverSize - size.Height) / 2), size));
            draw.Pop();
            draw.Pop();
        }
        foreach (var line in lines)
        {
            if (image == null) line.TextAlignment = TextAlignment.Center;
            draw.DrawText(line, new Point(left, y));
            y += line.Height + spacing;
        }
    }

    private ImageSource? Cover(byte[]? data)
    {
        if (ReferenceEquals(data, coverSource)) return cover;
        coverSource = data;
        cover = null;
        if (data == null) return null;
        try
        {
            var image = new BitmapImage();
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.DecodePixelHeight = 276; // Enough for a screen at 300%.
            image.StreamSource = new MemoryStream(data);
            image.EndInit();
            image.Freeze();
            cover = image;
        }
        catch (Exception error) when (error is NotSupportedException or IOException or ArgumentException or InvalidOperationException)
        {
            // Not an image Windows can read. The title is enough.
        }
        return cover;
    }

    /// <summary>With nothing playing, the space reminds you which shapes you can draw.</summary>
    private void DrawShapeReminder(DrawingContext draw, Point middle)
    {
        var shapes = picture.Settings.Shapes.Take(4).ToList();
        if (shapes.Count == 0)
        {
            DrawText(draw, "Add shapes from the taskbar icon", 14, FontWeights.Normal, Theme.Quiet, 280, 2, middle);
            return;
        }
        const double step = 76;
        var x = middle.X - step * (shapes.Count - 1) / 2;
        foreach (var shape in shapes)
        {
            DrawStroke(draw, shape.Samples[0].Points, new Rect(x - 36, middle.Y - 36, 72, 45), Theme.Quiet, 2.5);
            DrawText(draw, shape.Name, 12, FontWeights.Normal, Theme.Quiet, step - 6, 1, new Point(x, middle.Y + 24));
            x += step;
        }
    }

    // Text

    private void DrawText(DrawingContext draw, string text, double size, FontWeight weight, Brush brush, double width, int lines, Point centre)
    {
        var formatted = Format(text, size, weight, brush, width, lines);
        formatted.TextAlignment = TextAlignment.Center;
        draw.DrawText(formatted, new Point(centre.X - width / 2, centre.Y - formatted.Height / 2));
    }

    private FormattedText Format(string text, double size, FontWeight weight, Brush brush, double width, int lines) =>
        new(text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
            new Typeface(Theme.Font, FontStyles.Normal, weight, FontStretches.Normal), size, brush,
            VisualTreeHelper.GetDpi(this).PixelsPerDip)
        {
            MaxTextWidth = Math.Max(width, 1),
            MaxLineCount = lines,
            Trimming = TextTrimming.CharacterEllipsis,
        };
}
