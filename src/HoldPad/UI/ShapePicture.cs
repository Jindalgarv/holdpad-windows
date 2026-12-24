using System.Globalization;
using System.Windows;
using System.Windows.Media;

namespace HoldPad;

/// <summary>A small picture of one drawing, or an empty numbered frame.</summary>
internal sealed class ShapePicture : FrameworkElement
{
    public ShapePicture()
    {
        Width = 80;
        Height = 50;
    }

    public ShapeSample? Sample { get; init; }
    public int? Number { get; init; }
    /// <summary>Marks the frame that the next drawing will fill.</summary>
    public bool IsNext { get; init; }

    protected override void OnRender(DrawingContext draw)
    {
        var area = new Rect(0, 0, Width, Height);
        draw.DrawRoundedRectangle(Theme.Ink, new Pen(Theme.Line, 1), new Rect(0.5, 0.5, Width - 1, Height - 1), 6, 6);
        if (Sample != null)
        {
            PadView.DrawStroke(draw, Sample.Points, area, Theme.Accent, 2.5);
        }
        else if (Number != null)
        {
            var text = new FormattedText($"{Number}", CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
                new Typeface(Theme.Font, FontStyles.Normal, FontWeights.Normal, FontStretches.Normal), 14,
                IsNext ? Theme.Accent : Theme.Quiet, VisualTreeHelper.GetDpi(this).PixelsPerDip);
            draw.DrawText(text, new Point((Width - text.Width) / 2, (Height - text.Height) / 2));
        }
        if (IsNext) draw.DrawRoundedRectangle(null, new Pen(Theme.Accent, 2), new Rect(1, 1, Width - 2, Height - 2), 5, 5);
    }
}
