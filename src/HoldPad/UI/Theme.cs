using System.Windows.Media;

namespace HoldPad;

/// <summary>Amber always means "your finger is doing this". Everything at rest is grey or white.</summary>
internal static class Theme
{
    public static readonly Brush Pad = Solid(0xF5, 0x17, 0x1A, 0x1F);
    public static readonly Brush Ink = Solid(0xFF, 0x17, 0x1A, 0x1F);
    public static readonly Brush Key = Solid(0x14, 0xFF, 0xFF, 0xFF);
    public static readonly Brush Line = Solid(0x29, 0xFF, 0xFF, 0xFF);
    public static readonly Brush Level = Solid(0x6B, 0xFF, 0xFF, 0xFF);
    public static readonly Brush Text = Solid(0xEB, 0xFF, 0xFF, 0xFF);
    public static readonly Brush Quiet = Solid(0xA3, 0xFF, 0xFF, 0xFF);
    public static readonly Brush Accent = Solid(0xFF, 0xFF, 0xB2, 0x24);

    public static readonly FontFamily Font = new("Segoe UI Variable Text, Segoe UI, Inter");

    private static SolidColorBrush Solid(byte alpha, byte red, byte green, byte blue)
    {
        var brush = new SolidColorBrush(Color.FromArgb(alpha, red, green, blue));
        brush.Freeze();
        return brush;
    }

    public static Pen Stroke(Brush brush, double width) =>
        new(brush, width) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };
}
