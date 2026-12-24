namespace HoldPad.Core;

/// <summary>Something the pad wants the app to do.</summary>
public abstract record PadEvent
{
    public sealed record SliderBegan(PadEdge Edge) : PadEvent;
    /// <summary>A change from -1 to 1, where 1 is the whole range.</summary>
    public sealed record SliderMoved(PadEdge Edge, double Change) : PadEvent;
    public sealed record SliderEnded(PadEdge Edge) : PadEvent;
    /// <summary>The button under the finger, or null when the finger has slid off it.</summary>
    public sealed record ButtonHighlighted(int? Index) : PadEvent;
    public sealed record ButtonPressed(int Index) : PadEvent;
    public sealed record StrokeChanged(IReadOnlyList<PadPoint> Points) : PadEvent;
    public sealed record StrokeEnded(IReadOnlyList<PadPoint> Points) : PadEvent;
    /// <summary>The gesture stopped without a result.</summary>
    public sealed record Cancelled : PadEvent;
}

/// <summary>
/// Turns the held key and raw touches into pad events. It has no clock and makes no system calls,
/// so tests can play touches into it.
/// </summary>
public sealed class PadSession
{
    /// <summary>Moving this far (in fractions of the pad's height) changes a slider by its whole range.</summary>
    internal const double SliderTravel = 0.7;
    /// <summary>A slider ignores movement smaller than this, so a resting finger doesn't drift it.</summary>
    internal const double SliderDeadZone = 0.015;
    /// <summary>A finger in the middle must move this far before it counts as drawing.</summary>
    internal const double DrawThreshold = 0.03;
    /// <summary>Strokes shorter than this are ignored.</summary>
    internal const double MinimumStroke = 0.25;
    /// <summary>A button must be released within this many seconds.</summary>
    internal const double LongestTap = 1.0;

    private sealed class Track
    {
        public required int Id;
        public required long Device;
        public required PadZone Zone;
        public required PadPoint Start;
        public required PadPoint Last;
        public required double StartTime;
        /// <summary>The finger was already down when the key was pressed.</summary>
        public required bool WasResting;
        public bool HasMoved;
        public bool IsInsideButton = true;
        public readonly List<PadPoint> Points = [];
    }

    private static readonly PadEvent[] Nothing = [];

    private readonly Dictionary<long, IReadOnlyList<PadTouch>> fingersDown = [];
    private readonly HashSet<int> restingFingers = [];
    private PadLayout layout;
    private Track? track;
    /// <summary>Several fingers landed on this touchpad. Leave them to Windows until they have all lifted.</summary>
    private long? ignoredDevice;

    public bool IsHeld { get; private set; }

    /// <summary>True while the pointer should stay where it is.</summary>
    public bool HoldsPointer => IsHeld && track != null;

    /// <summary>True while a press belongs to the pad. A still finger in the middle keeps its normal click.</summary>
    public bool BlocksClicks => HoldsPointer && (track!.Zone.Kind != ZoneKind.Canvas || track.HasMoved);

    public void KeyDown(PadLayout newLayout)
    {
        layout = newLayout;
        IsHeld = true;
        track = null;
        ignoredDevice = null;
        restingFingers.Clear();
        foreach (var touch in fingersDown.Values.SelectMany(touches => touches)) restingFingers.Add(touch.Id);
    }

    /// <summary>Releasing the key ends a stroke or slider, but never presses a button.</summary>
    public IReadOnlyList<PadEvent> KeyUp()
    {
        if (!IsHeld) return Nothing;
        IsHeld = false;
        ignoredDevice = null;
        var last = track;
        track = null;
        if (last == null) return Nothing;
        return last.Zone.Kind == ZoneKind.Button ? [new PadEvent.Cancelled()] : Finish(last, last.StartTime);
    }

    /// <summary>Takes every finger currently on one touchpad. An empty list means they all lifted.</summary>
    public IReadOnlyList<PadEvent> Update(IReadOnlyList<PadTouch> touches, long device, double time)
    {
        if (touches.Count == 0) fingersDown.Remove(device);
        else fingersDown[device] = touches;
        if (!IsHeld) return Nothing;

        if (ignoredDevice != null)
        {
            if (ignoredDevice == device && touches.Count == 0) ignoredDevice = null;
            return Nothing;
        }

        if (track == null)
        {
            if (touches.Count == 0) return Nothing;
            if (touches.Count == 1) return Begin(touches[0], device, time);
            ignoredDevice = device;
            return Nothing;
        }

        if (track.Device != device) return Nothing;
        if (touches.Count > 1)
        {
            ignoredDevice = device;
            track = null;
            return [new PadEvent.Cancelled()];
        }
        if (touches.Count == 0 || touches[0].Id != track.Id)
        {
            var last = track;
            track = null;
            return Finish(last, time);
        }
        return Move(track, touches[0].Point);
    }

    private IReadOnlyList<PadEvent> Begin(PadTouch finger, long device, double time)
    {
        var zone = layout.ZoneAt(finger.Point);
        track = new Track
        {
            Id = finger.Id, Device = device, Zone = zone, Start = finger.Point, Last = finger.Point,
            StartTime = time, WasResting = restingFingers.Contains(finger.Id),
        };
        // Finger numbers get reused, so only the first touch after the key press can be a resting one.
        restingFingers.Clear();

        return zone.Kind switch
        {
            ZoneKind.Slider => [new PadEvent.SliderBegan(zone.Edge)],
            ZoneKind.Button => [new PadEvent.ButtonHighlighted(zone.Button)],
            _ => Nothing,
        };
    }

    private IReadOnlyList<PadEvent> Move(Track finger, PadPoint point)
    {
        var previous = finger.Last;
        finger.Last = point;

        switch (finger.Zone.Kind)
        {
            case ZoneKind.Slider:
                if (finger.HasMoved)
                {
                    var change = (point.Y - previous.Y) / SliderTravel;
                    return change == 0 ? Nothing : [new PadEvent.SliderMoved(finger.Zone.Edge, change)];
                }
                finger.HasMoved = Math.Abs(point.Y - finger.Start.Y) > SliderDeadZone;
                return Nothing;

            case ZoneKind.Button:
                var isInside = layout.ZoneAt(point) == finger.Zone;
                if (isInside == finger.IsInsideButton) return Nothing;
                finger.IsInsideButton = isInside;
                return [new PadEvent.ButtonHighlighted(isInside ? finger.Zone.Button : null)];

            default:
                if (finger.HasMoved)
                {
                    finger.Points.Add(point);
                }
                else
                {
                    if (point.DistanceTo(finger.Start) <= DrawThreshold) return Nothing;
                    finger.HasMoved = true;
                    finger.Points.Add(finger.Start);
                    finger.Points.Add(point);
                }
                return [new PadEvent.StrokeChanged([.. finger.Points])];
        }
    }

    private static IReadOnlyList<PadEvent> Finish(Track finger, double time)
    {
        switch (finger.Zone.Kind)
        {
            case ZoneKind.Slider:
                return [new PadEvent.SliderEnded(finger.Zone.Edge)];

            case ZoneKind.Button:
                var isTap = time - finger.StartTime <= LongestTap;
                return isTap && finger.IsInsideButton && !finger.WasResting
                    ? [new PadEvent.ButtonPressed(finger.Zone.Button)]
                    : [new PadEvent.Cancelled()];

            default:
                if (!finger.HasMoved) return Nothing;
                return ShapeSample.Length(finger.Points) >= MinimumStroke
                    ? [new PadEvent.StrokeEnded(finger.Points)]
                    : [new PadEvent.Cancelled()];
        }
    }
}
