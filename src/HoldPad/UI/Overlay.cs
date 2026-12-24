using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using static HoldPad.Native;

namespace HoldPad;

/// <summary>A small picture of the pad near the bottom of the screen. It never takes clicks or focus.</summary>
internal sealed class Overlay
{
    private static readonly TimeSpan Fade = TimeSpan.FromSeconds(0.14);

    private readonly PadView view = new();
    private readonly Window window;
    /// <summary>Opens or closes the pad after a pause.</summary>
    private readonly DispatcherTimer visibility = new();
    /// <summary>Goes back to the resting picture after a pause.</summary>
    private readonly DispatcherTimer settling = new();
    private bool willShow;
    private bool isShown;

    public Overlay()
    {
        window = new Window
        {
            Title = "HoldPad",
            Content = view,
            Width = PadView.PadWidth,
            Height = PadView.PadHeight,
            WindowStyle = WindowStyle.None,
            ResizeMode = ResizeMode.NoResize,
            AllowsTransparency = true,
            Background = Brushes.Transparent,
            Topmost = true,
            ShowInTaskbar = false,
            ShowActivated = false,
            Focusable = false,
            IsHitTestVisible = false,
            Opacity = 0,
        };
        visibility.Tick += (_, _) =>
        {
            visibility.Stop();
            if (willShow) Show();
            else FadeOut();
        };
        settling.Tick += (_, _) => Clear();
    }

    public PadPicture Picture => view.Picture;
    public PadView View => view;

    /// <summary>The pad has just appeared, so it's worth looking up what's playing.</summary>
    public event Action? Shown;

    /// <summary>Starts again with the current settings and levels.</summary>
    public void Prepare(PadSettings settings, double? left, double? right)
    {
        settling.Stop();
        view.Picture = new PadPicture { Settings = settings, LeftLevel = left, RightLevel = right };
    }

    // Showing and hiding

    /// <summary>Waits a moment, so using the key to type a symbol doesn't flash the pad.</summary>
    public void ShowSoon() => ChangeAfter(0.2, show: true);

    /// <summary>Leaves a result on screen long enough to read.</summary>
    public void Hide()
    {
        view.Picture = view.Picture with { Finger = null };
        settling.Stop();
        ChangeAfter(view.Picture.Centre switch { PadCentre.Result => 0.8, PadCentre.Level => 0.3, _ => 0 }, show: false);
    }

    private void ChangeAfter(double seconds, bool show)
    {
        willShow = show;
        visibility.Interval = TimeSpan.FromSeconds(seconds);
        visibility.Stop();
        visibility.Start();
    }

    private void Show()
    {
        visibility.Stop();
        if (isShown || !view.Picture.Settings.ShowOverlay) return;
        isShown = true;
        if (!window.IsVisible)
        {
            window.Show();
            MakeUntouchable();
        }
        MoveToPointerScreen();
        Animate(1, null);
        Shown?.Invoke();
    }

    private void FadeOut()
    {
        if (!isShown) return;
        isShown = false;
        Animate(0, () =>
        {
            if (!isShown) window.Hide();
        });
    }

    private void Animate(double opacity, Action? finished)
    {
        // Follows "Animation effects" in Windows settings.
        var time = SystemParameters.ClientAreaAnimation ? Fade : TimeSpan.Zero;
        var animation = new DoubleAnimation(opacity, time);
        if (finished != null) animation.Completed += (_, _) => finished();
        window.BeginAnimation(UIElement.OpacityProperty, animation);
    }

    /// <summary>Lets clicks fall through to whatever is underneath.</summary>
    private void MakeUntouchable()
    {
        var handle = new WindowInteropHelper(window).Handle;
        var style = GetWindowLongPtrW(handle, GWL_EXSTYLE);
        SetWindowLongPtrW(handle, GWL_EXSTYLE, style | WS_EX_TRANSPARENT | WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW);
    }

    private void MoveToPointerScreen()
    {
        var handle = new WindowInteropHelper(window).Handle;
        GetCursorPos(out var pointer);
        var info = new MonitorInfo { Size = System.Runtime.InteropServices.Marshal.SizeOf<MonitorInfo>() };
        if (!GetMonitorInfoW(MonitorFromPoint(pointer, 2), ref info)) return;

        // Moving to a screen with another scale resizes the window, so measure it and place it again.
        for (var attempt = 0; attempt < 2; attempt++)
        {
            GetWindowRect(handle, out var size);
            var (width, height) = (size.Right - size.Left, size.Bottom - size.Top);
            var gap = height / 5;
            SetWindowPos(handle, HWND_TOPMOST,
                (info.WorkArea.Left + info.WorkArea.Right - width) / 2, info.WorkArea.Bottom - height - gap,
                0, 0, SWP_NOSIZE | SWP_NOACTIVATE);
        }
    }

    // What to show

    public void MoveFinger(PadPoint? point)
    {
        if (isShown) view.Picture = view.Picture with { Finger = point };
    }

    public void ShowSlider(PadEdge edge, SliderControl control, double? level)
    {
        settling.Stop();
        var picture = view.Picture with
        {
            ActiveEdge = edge, Highlighted = null, Stroke = [], Centre = new PadCentre.Level(control, level),
        };
        view.Picture = edge == PadEdge.Left ? picture with { LeftLevel = level } : picture with { RightLevel = level };
        Show();
    }

    public void EndSlider()
    {
        view.Picture = view.Picture with { ActiveEdge = null };
        SettleAfter(0.6);
    }

    public void Highlight(int? button)
    {
        Clear();
        view.Picture = view.Picture with { Highlighted = button };
        Show();
    }

    public void ShowStroke(IReadOnlyList<PadPoint> points)
    {
        settling.Stop();
        view.Picture = view.Picture with { Highlighted = null, Stroke = points, Centre = new PadCentre.Drawing() };
        Show();
    }

    public void ShowResult(string text, bool succeeded)
    {
        view.Picture = view.Picture with { Highlighted = null, Centre = new PadCentre.Result(text, succeeded) };
        SettleAfter(1.2);
        Show();
    }

    public void ShowTrack(Track? track) => view.Picture = view.Picture with { Track = track };

    public void Clear()
    {
        settling.Stop();
        view.Picture = view.Picture with
        {
            Highlighted = null, ActiveEdge = null, Stroke = [], Centre = new PadCentre.Resting(),
        };
    }

    private void SettleAfter(double seconds)
    {
        settling.Stop();
        settling.Interval = TimeSpan.FromSeconds(seconds);
        settling.Start();
    }
}
