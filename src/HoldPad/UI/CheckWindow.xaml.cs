using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;

namespace HoldPad;

/// <summary>Shows what HoldPad sees, to find out why it doesn't work on someone's laptop.</summary>
internal sealed partial class CheckWindow : Window
{
    private readonly TouchpadReader touchpad;
    private readonly InputHooks hooks;
    private readonly Desktop desktop;
    private readonly FingerView fingers = new();
    private int frames, mostFingers;

    public CheckWindow(TouchpadReader touchpad, InputHooks hooks, Desktop desktop)
    {
        this.touchpad = touchpad;
        this.hooks = hooks;
        this.desktop = desktop;
        InitializeComponent();
        Surface.Content = fingers;
        touchpad.Touched += OnTouched;

        var refresh = new DispatcherTimer { Interval = TimeSpan.FromSeconds(0.5) };
        refresh.Tick += (_, _) => Refresh();
        refresh.Start();
        Closed += (_, _) =>
        {
            refresh.Stop();
            touchpad.Touched -= OnTouched;
        };
        Refresh();
    }

    private void OnTouched(IReadOnlyList<PadTouch> touches, long device)
    {
        frames++;
        mostFingers = Math.Max(mostFingers, touches.Count);
        fingers.Show(touches);
    }

    private void Refresh()
    {
        Headline.Text = touchpad.Count == 0 ? "No precision touchpad found"
            : frames == 0 ? "Touchpad found. Waiting for your finger…"
            : "Your touchpad works with HoldPad";
        static string Percent(double? level) => level is { } value ? $"{Math.Round(value * 100)}%" : "can’t be changed";
        Details.Text = string.Join('\n',
            $"Precision touchpads: {touchpad.Count}",
            $"Touch updates seen: {frames}, with up to {mostFingers} fingers",
            $"Hold key: {(hooks.IsRunning ? "working" : "blocked by Windows")}",
            $"Volume: {Percent(desktop.ReadLevel(SliderControl.Volume))}",
            $"Brightness: {Percent(desktop.ReadLevel(SliderControl.Brightness))}",
            $"{RuntimeInformation.OSDescription}, {RuntimeInformation.OSArchitecture}, HoldPad {GetType().Assembly.GetName().Version?.ToString(3)}");
    }

    private void OnCopy(object sender, RoutedEventArgs e)
    {
        try
        {
            Clipboard.SetText($"{Headline.Text}\n{Details.Text}");
        }
        catch (COMException)
        {
            // Another program is using the clipboard. Pressing the button again works.
        }
    }

    private sealed class FingerView : FrameworkElement
    {
        private IReadOnlyList<PadTouch> touches = [];

        public FingerView()
        {
            Width = 480;
            Height = 480 / PadPoint.Aspect;
        }

        public void Show(IReadOnlyList<PadTouch> newTouches)
        {
            touches = newTouches;
            InvalidateVisual();
        }

        protected override void OnRender(DrawingContext draw)
        {
            var area = new Rect(0, 0, Width, Height);
            draw.DrawRoundedRectangle(Theme.Ink, new Pen(Theme.Line, 1), new Rect(0.5, 0.5, Width - 1, Height - 1), 18, 18);
            foreach (var touch in touches) PadView.DrawFinger(draw, touch.Point, area);
        }
    }
}
