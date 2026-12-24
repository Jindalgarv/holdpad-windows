using System.Diagnostics;
using System.Windows.Threading;

namespace HoldPad;

/// <summary>Connects everything: the key and touches go into the session, and its events come back out as actions.</summary>
internal sealed class PadController
{
    private readonly SettingsStore store;
    private readonly IDesktop desktop;
    private readonly PadSession session = new();
    private double? sliderLevel;
    private int trackRequest;

    public PadController(SettingsStore store, IDesktop desktop)
    {
        this.store = store;
        this.desktop = desktop;
        Overlay.Shown += () => UpdateTrack(TimeSpan.Zero);
    }

    public Overlay Overlay { get; } = new();

    /// <summary>Set while the Shapes window is waiting for a drawing. Drawings then teach instead of running actions.</summary>
    public Func<IReadOnlyList<PadPoint>, (string Text, bool Accepted)>? Teach { get; set; }

    /// <summary>Whether the pointer should stay still, and whether clicks belong to the pad.</summary>
    public event Action<bool, bool>? PointerChanged;

    public void SetHeld(bool isHeld)
    {
        if (isHeld == session.IsHeld) return;
        if (isHeld)
        {
            var settings = store.Settings;
            session.KeyDown(settings.Layout);
            Overlay.Prepare(settings, desktop.ReadLevel(settings.LeftEdge), desktop.ReadLevel(settings.RightEdge));
            Overlay.ShowSoon();
        }
        else
        {
            Handle(session.KeyUp());
            Overlay.Hide();
        }
    }

    public void Touch(IReadOnlyList<PadTouch> touches, long device)
    {
        Handle(session.Update(touches, device, Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency));
        if (session.IsHeld) Overlay.MoveFinger(session.HoldsPointer && touches.Count > 0 ? touches[0].Point : null);
    }

    private void Handle(IReadOnlyList<PadEvent> events)
    {
        PointerChanged?.Invoke(session.HoldsPointer, session.BlocksClicks);
        foreach (var padEvent in events) Handle(padEvent);
    }

    private void Handle(PadEvent padEvent)
    {
        var settings = store.Settings;
        switch (padEvent)
        {
            case PadEvent.SliderBegan(var edge):
                sliderLevel = desktop.ReadLevel(Control(edge));
                Overlay.ShowSlider(edge, Control(edge), sliderLevel);
                break;

            case PadEvent.SliderMoved(var edge, var change) when sliderLevel is { } level:
                sliderLevel = Math.Clamp(level + change, 0, 1);
                desktop.WriteLevel(Control(edge), sliderLevel.Value);
                Overlay.ShowSlider(edge, Control(edge), sliderLevel);
                break;

            case PadEvent.SliderEnded:
                sliderLevel = null;
                Overlay.EndSlider();
                break;

            case PadEvent.ButtonHighlighted(var index):
                Overlay.Highlight(index);
                break;

            case PadEvent.ButtonPressed(var index) when index < settings.Buttons.Count:
                Run(settings.Buttons[index].Action, settings.Buttons[index].Title);
                break;

            case PadEvent.StrokeChanged(var points):
                Overlay.ShowStroke(points);
                break;

            case PadEvent.StrokeEnded(var points):
                Overlay.ShowStroke(points);
                FinishStroke(points);
                break;

            case PadEvent.Cancelled:
                Overlay.Clear();
                break;
        }
    }

    private SliderControl Control(PadEdge edge) =>
        edge == PadEdge.Left ? store.Settings.LeftEdge : store.Settings.RightEdge;

    private void FinishStroke(IReadOnlyList<PadPoint> points)
    {
        if (Teach is { } teach)
        {
            var (text, accepted) = teach(points);
            Overlay.ShowResult(text, accepted);
        }
        else if (ShapeSample.From(points) is { } sample
            && ShapeMatcher.Match(sample, store.Settings.Shapes) is { } shape)
        {
            Run(shape.Action, shape.Name);
        }
        else
        {
            Overlay.ShowResult("No match", succeeded: false);
        }
    }

    private void Run(PadAction action, string title)
    {
        if (desktop.Run(action) is { } problem)
        {
            Overlay.ShowResult(problem, succeeded: false);
        }
        else if (action.Type == ActionKind.Media)
        {
            // Show the new track instead of the button's name, once the player has switched.
            Overlay.Clear();
            UpdateTrack(TimeSpan.FromSeconds(0.7));
        }
        else
        {
            Overlay.ShowResult(title, succeeded: true);
        }
    }

    /// <summary>Looks up what's playing. A newer request replaces an older one that is still on its way.</summary>
    private async void UpdateTrack(TimeSpan delay)
    {
        if (!store.Settings.ShowNowPlaying) return;
        var request = ++trackRequest;
        await Task.Delay(delay);
        if (request != trackRequest) return;
        var track = await desktop.ReadTrack();
        if (request == trackRequest) Overlay.ShowTrack(track);
    }
}
