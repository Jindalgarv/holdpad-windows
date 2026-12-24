namespace HoldPad.Core;

/// <summary>A position on the touchpad. X and Y run from 0 to 1, with 0,0 at the bottom left.</summary>
public readonly record struct PadPoint(double X, double Y)
{
    /// <summary>How much wider than tall a touchpad is. Without this, a circle would look like an oval.</summary>
    public const double Aspect = 1.6;

    /// <summary>Distance measured in touchpad heights.</summary>
    public double DistanceTo(PadPoint other)
    {
        var dx = (X - other.X) * Aspect;
        var dy = Y - other.Y;
        return Math.Sqrt(dx * dx + dy * dy);
    }
}

/// <summary>One finger on the touchpad.</summary>
public readonly record struct PadTouch(int Id, PadPoint Point);

public enum PadEdge { Left, Right }

public enum ZoneKind { Canvas, Button, Slider }

/// <summary>What a finger controls, decided by where it lands.</summary>
public readonly record struct PadZone(ZoneKind Kind, int Button = 0, PadEdge Edge = PadEdge.Left)
{
    public static readonly PadZone Canvas = new(ZoneKind.Canvas);
    public static PadZone ForButton(int index) => new(ZoneKind.Button, Button: index);
    public static PadZone ForSlider(PadEdge edge) => new(ZoneKind.Slider, Edge: edge);
}

/// <summary>Where the buttons, sliders and drawing area are.</summary>
public readonly record struct PadLayout(int ButtonCount, bool HasLeftSlider = true, bool HasRightSlider = true)
{
    /// <summary>Height of the button strip at the top.</summary>
    public const double StripHeight = 0.22;
    /// <summary>Width of each slider.</summary>
    public const double EdgeWidth = 0.10;

    public PadZone ZoneAt(PadPoint point)
    {
        if (ButtonCount > 0 && point.Y >= 1 - StripHeight)
            return PadZone.ForButton(Math.Clamp((int)(point.X * ButtonCount), 0, ButtonCount - 1));
        if (HasLeftSlider && point.X <= EdgeWidth) return PadZone.ForSlider(PadEdge.Left);
        if (HasRightSlider && point.X >= 1 - EdgeWidth) return PadZone.ForSlider(PadEdge.Right);
        return PadZone.Canvas;
    }
}
