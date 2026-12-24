using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace HoldPad;

/// <summary>
/// Plays pretend fingers through the real app, for "HoldPad.exe --self-test folder".
/// Nothing real is changed: levels and actions go to a pretend desktop. It saves a picture of each
/// step and a list of results, and returns 0 if everything passed.
/// </summary>
internal static class SelfTest
{
    private sealed class PretendDesktop : IDesktop
    {
        public readonly Dictionary<SliderControl, double> Levels = new() { [SliderControl.Volume] = 0.4, [SliderControl.Brightness] = 0.7 };
        public readonly List<string> Actions = [];
        public Track? Track;

        public double? ReadLevel(SliderControl control) => Levels.TryGetValue(control, out var level) ? level : null;
        public void WriteLevel(SliderControl control, double level) => Levels[control] = level;
        public Task<Track?> ReadTrack() => Task.FromResult(Track);
        public string? Run(PadAction action)
        {
            Actions.Add(action.Value);
            return null;
        }
    }

    private static readonly List<string> Results = [];
    private static bool hasFailed;
    private static string folder = "";

    public static int Run(Application app, string outputFolder)
    {
        folder = Path.GetFullPath(outputFolder);
        Directory.CreateDirectory(folder);
        app.Dispatcher.BeginInvoke(async () =>
        {
            try
            {
                await Play();
            }
            catch (Exception error)
            {
                Check($"finished without an error ({error})", false);
            }
            File.WriteAllLines(Path.Combine(folder, "results.txt"), Results);
            app.Shutdown(hasFailed ? 1 : 0);
        });
        return app.Run();
    }

    private static void Check(string what, bool passed)
    {
        Results.Add($"{(passed ? "PASS" : "FAIL")}  {what}");
        hasFailed |= !passed;
    }

    private static void Note(string what) => Results.Add($"NOTE  {what}");

    private static async Task Play()
    {
        var file = Path.Combine(folder, "settings.json");
        File.Delete(file);
        using var store = new SettingsStore(Dispatcher.CurrentDispatcher, file);
        Check("creates a settings file it can read", store.Problem == null && File.Exists(file));

        var desktop = new PretendDesktop();
        var controller = new PadController(store, desktop);
        var overlay = controller.Overlay;

        controller.SetHeld(true);
        await Pause(0.6);
        Save(overlay.View, "1-open");

        await Finger(controller, [new(0.95, 0.30), new(0.95, 0.33), new(0.95, 0.40), new(0.95, 0.484)], lift: false);
        Save(overlay.View, "2-volume");
        Check("sliding the right edge changes the volume", Math.Abs(desktop.Levels[SliderControl.Volume] - 0.62) < 0.001);
        await Lift(controller);

        await Finger(controller, [new(0.05, 0.60), new(0.05, 0.57), new(0.05, 0.50)]);
        Check("sliding the left edge changes the brightness", Math.Abs(desktop.Levels[SliderControl.Brightness] - 0.6) < 0.001);

        desktop.Track = new Track("Evening Walk", "Demo Artist", IsPlaying: true, PretendCover());
        await Finger(controller, [new(0.8, 0.9), new(0.8, 0.9)], lift: false);
        Save(overlay.View, "3-button");
        await Lift(controller);
        Check("tapping the top presses the button", desktop.Actions is ["next"]);
        await Pause(1.0);
        Save(overlay.View, "4-playing");
        Check("shows what is playing", overlay.Picture.Track?.Title == "Evening Walk");

        var circle = Enumerable.Range(0, 41).Select(step => step / 41.0 * 2 * Math.PI)
            .Select(angle => new PadPoint(0.5 - 0.22 * Math.Sin(angle) / PadPoint.Aspect, 0.42 + 0.22 * Math.Cos(angle))).ToArray();
        await Finger(controller, circle, lift: false);
        Save(overlay.View, "5-drawing");
        await Lift(controller);
        Save(overlay.View, "6-match");
        Check("drawing a circle runs its action", desktop.Actions is [.., "win+shift+s"]);

        await Finger(controller, [new(0.3, 0.3), new(0.5, 0.6), new(0.6, 0.3), new(0.4, 0.4), new(0.7, 0.6)]);
        Save(overlay.View, "7-no-match");
        Check("a scribble runs nothing", desktop.Actions.Count == 2);

        desktop.Track = desktop.Track with { IsPlaying = false, Cover = null };
        controller.SetHeld(false);
        await Pause(1.2);
        controller.SetHeld(true);
        await Pause(0.6);
        Save(overlay.View, "8-paused");
        controller.SetHeld(false);

        await TryWindows(store, controller);
        await TryHooks();
        await LookAtMachine();
    }

    private static async Task TryWindows(SettingsStore store, PadController controller)
    {
        var shapes = new ShapesWindow(store, controller) { WindowStartupLocation = WindowStartupLocation.Manual, Left = 20, Top = 20, ThemeMode = ThemeMode.Light };
        shapes.Show();
        await Pause(0.5);
        SaveWindow(shapes, "9-shapes");

        ((TextBox)shapes.FindName("NameBox")).Text = "Tick";
        ((TextBox)shapes.FindName("ValueBox")).Text = "ctrl+s";
        Press(shapes, "DrawButton");
        controller.SetHeld(true);
        PadPoint[][] ticks =
        [
            [new(0.30, 0.45), new(0.40, 0.25), new(0.65, 0.70)],
            [new(0.32, 0.45), new(0.41, 0.27), new(0.64, 0.68)],
            [new(0.31, 0.47), new(0.42, 0.26), new(0.66, 0.71)],
        ];
        foreach (var tick in ticks) await Finger(controller, Smooth(tick));
        controller.SetHeld(false);
        await Pause(0.3);
        SaveWindow(shapes, "10-taught");
        Press(shapes, "SaveButton");
        Check("teaches and saves a new shape", store.Settings.Shapes.Any(shape => shape.Name == "Tick"));
        Check("the new shape is in the file", PadSettings.Read(File.ReadAllText(store.File)).Shapes.Count == 3);
        shapes.Close();
        Check("closing the window stops teaching", controller.Teach == null);

        // An edit made in Notepad, first with a mistake and then fixed.
        var good = File.ReadAllText(store.File);
        File.WriteAllText(store.File, good.Replace("\"holdKey\": \"rightAlt\"", "\"holdKey\": \"banana\""));
        store.Reload();
        Check("explains a mistake in the file", store.Problem == "The value of holdKey isn't one HoldPad knows.");
        Check("doesn't overwrite a file with a mistake", store.Update(settings => settings with { Shapes = [] }) != null
            && File.ReadAllText(store.File).Contains("banana"));
        File.WriteAllText(store.File, good.Replace("\"holdKey\": \"rightAlt\"", "\"holdKey\": \"space\""));
        await Pause(1);
        Check("notices the fixed file by itself", store.Problem == null && store.Settings.HoldKey.Name == "space");
    }

    /// <summary>Presses real keys, because the hooks can't be tried any other way. Uses F13 to F15, which do nothing.</summary>
    private static async Task TryHooks()
    {
        const int hold = 0x7C, other = 0x7D;
        using var mouse = new MouseWatcher();
        using var hooks = new InputHooks(Dispatcher.CurrentDispatcher, new HoldKey(hold));
        var changes = new List<bool>();
        hooks.HeldChanged += changes.Add;
        Check("Windows accepts the keyboard hook", hooks.IsRunning);

        using (var touchpad = new TouchpadReader())
        {
            var check = new CheckWindow(touchpad, hooks, new Desktop()) { ThemeMode = ThemeMode.Light };
            check.Show();
            await Pause(0.5);
            SaveWindow(check, "11-check");
            check.Close();
        }

        Send(hold, isUp: false);
        await Pause(0.6);
        if (changes.Count == 0)
        {
            Note("key presses don't reach this session, so the hold key wasn't tested");
            Send(hold, isUp: true);
            return;
        }
        Check("a long press opens the pad", changes is [true]);

        Check("the pointer moves while no finger is down", await mouse.Try(Move) == 1);
        hooks.SetPointer(isHeld: true, clicksBlocked: true);
        Check("the pointer stays still while a finger uses the pad", await mouse.Try(Move) == 0);
        Check("pressing the touchpad clicks nothing", await mouse.Try(LeftDown, LeftUp) == 0);
        hooks.SetPointer(isHeld: false, clicksBlocked: false);
        Check("a tap-to-click that arrives late clicks nothing", await mouse.Try(LeftDown, LeftUp) == 0);
        Check("the pointer moves again afterwards", await mouse.Try(Move) == 1);
        await Pause(0.4);
        Check("clicking works again afterwards", await mouse.Try(LeftDown, LeftUp) == 2);

        Send(hold, isUp: true);
        await Pause(0.2);
        Check("letting go closes the pad", changes is [true, false]);

        Send(hold, isUp: false);
        await Pause(0.05);
        Send(hold, isUp: true);
        Send(hold, isUp: false);
        await Pause(0.05);
        Send(other, isUp: false);
        await Pause(0.5);
        Send(other, isUp: true);
        Send(hold, isUp: true);
        await Pause(0.2);
        Check("quick taps and fast typing don't open the pad", changes.Count == 2);

        var recorded = 0;
        hooks.Record(key => recorded = key);
        await Pause(0.1);
        Send(other, isUp: false);
        Send(other, isUp: true);
        await Pause(0.2);
        Check("records a new hold key", recorded == other);

        var choose = new KeyWindow(hooks) { ThemeMode = ThemeMode.Dark };
        choose.Show();
        choose.Activate();
        await Pause(0.4);
        Send(0x14, isUp: false); // Caps Lock
        Send(0x14, isUp: true);
        await Pause(0.3);
        SaveWindow(choose, "12-key");
        choose.Close();
    }

    /// <summary>These depend on the machine, so they are only reported.</summary>
    private static async Task LookAtMachine()
    {
        using var touchpad = new TouchpadReader();
        Check("Windows accepts the touchpad reader", touchpad.IsRegistered);
        Note($"precision touchpads: {touchpad.Count}");
        Note($"volume: {Volume.Read()?.ToString("P0") ?? "not available"}");
        var brightness = new Brightness();
        brightness.Refresh();
        await Pause(2);
        Note($"brightness: {brightness.Level?.ToString("P0") ?? "not available"}");
        Note($"now playing: {(await NowPlaying.Read())?.Title ?? "nothing"}");
    }

    private const int Move = 0x1, LeftDown = 0x2, LeftUp = 0x4;

    /// <summary>
    /// Counts pretend mouse events that get past HoldPad. Windows asks the newest hook first, so this one,
    /// made earlier, only sees what HoldPad lets through. It stops them too, so nothing is really clicked.
    /// </summary>
    private sealed class MouseWatcher : IDisposable
    {
        private readonly Native.HookProc proc;
        private readonly nint hook;
        private int seen;

        public MouseWatcher()
        {
            proc = (code, w, l) =>
            {
                var isPretend = code >= 0 && (Marshal.ReadInt32(l, 12) & 1) != 0;
                if (!isPretend) return Native.CallNextHookEx(hook, code, w, l);
                seen++;
                return 1;
            };
            hook = Native.SetWindowsHookExW(Native.WH_MOUSE_LL, proc, Native.GetModuleHandleW(null), 0);
        }

        public async Task<int> Try(params int[] events)
        {
            await Pause(0.05);
            seen = 0;
            foreach (var flags in events) mouse_event(flags, 1, 1, 0, 0);
            await Pause(0.1);
            return seen;
        }

        public void Dispose() => Native.UnhookWindowsHookEx(hook);

        [DllImport("user32")]
        private static extern void mouse_event(int flags, int x, int y, int data, nuint extraInfo);
    }

    // Helpers

    private static Task Pause(double seconds) => Task.Delay(TimeSpan.FromSeconds(seconds));

    private static async Task Finger(PadController controller, IReadOnlyList<PadPoint> path, bool lift = true)
    {
        foreach (var point in path)
        {
            controller.Touch([new PadTouch(1, point)], 1);
            await Pause(0.01);
        }
        await Pause(0.1);
        if (lift) await Lift(controller);
    }

    private static async Task Lift(PadController controller)
    {
        controller.Touch([], 1);
        await Pause(0.1);
    }

    private static PadPoint[] Smooth(PadPoint[] corners) =>
        [.. corners.Zip(corners.Skip(1)).SelectMany(side => Enumerable.Range(0, 10).Select(step => new PadPoint(
            side.First.X + (side.Second.X - side.First.X) * step / 9,
            side.First.Y + (side.Second.Y - side.First.Y) * step / 9)))];

    private static void Press(FrameworkElement window, string name) =>
        ((Button)window.FindName(name)).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

    private static void Send(int key, bool isUp)
    {
        // Without HoldPad's mark, its hook treats this as a real key press.
        var input = Keyboard.Event(key, isUp);
        input.Data.Key.ExtraInfo = 0;
        Keyboard.Send([input]);
    }

    private static byte[] PretendCover()
    {
        var visual = new DrawingVisual();
        using (var draw = visual.RenderOpen())
        {
            draw.DrawRectangle(new LinearGradientBrush(Color.FromRgb(255, 120, 92), Color.FromRgb(107, 63, 212), 45), null, new Rect(0, 0, 200, 200));
            draw.DrawEllipse(Brushes.White, null, new Point(100, 100), 46, 46);
        }
        return Png(visual, 200, 200, 1);
    }

    private static void SaveWindow(Window window, string name) =>
        Save((FrameworkElement)window.Content, name, window.ThemeMode == ThemeMode.Dark ? Color.FromRgb(32, 32, 32) : Color.FromRgb(243, 243, 243));

    private static void Save(FrameworkElement view, string name, Color? background = null)
    {
        view.UpdateLayout();
        var visual = new DrawingVisual();
        var margin = background == null ? 0 : 24;
        var size = new Size(view.ActualWidth + 2 * margin, view.ActualHeight + 2 * margin);
        using (var draw = visual.RenderOpen())
        {
            if (background is { } colour) draw.DrawRectangle(new SolidColorBrush(colour), null, new Rect(size));
            draw.DrawRectangle(new VisualBrush(view) { Stretch = Stretch.None }, null, new Rect(margin, margin, view.ActualWidth, view.ActualHeight));
        }
        File.WriteAllBytes(Path.Combine(folder, $"{name}.png"), Png(visual, size.Width, size.Height, 2));
    }

    private static byte[] Png(Visual visual, double width, double height, double scale)
    {
        var bitmap = new RenderTargetBitmap((int)(width * scale), (int)(height * scale), 96 * scale, 96 * scale, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var stream = new MemoryStream();
        encoder.Save(stream);
        return stream.ToArray();
    }
}
