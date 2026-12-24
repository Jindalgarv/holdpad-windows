using System.Diagnostics;
using System.Windows;
using System.Windows.Threading;
using Microsoft.Win32;
using Forms = System.Windows.Forms;

namespace HoldPad;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        // Follows the light or dark mode chosen in Windows.
        app.ThemeMode = ThemeMode.System;

        if (args is ["--self-test", var folder]) return SelfTest.Run(app, folder);

        using var onlyOne = new Mutex(initiallyOwned: true, @"Local\HoldPad", out var isFirst);
        if (!isFirst) return 0;
        using var tray = new TrayApp(app);
        return app.Run();
    }
}

/// <summary>The taskbar icon, its menu, and the parts that run while HoldPad is open.</summary>
internal sealed class TrayApp : IDisposable
{
    private readonly Application app;
    private readonly SettingsStore store;
    private readonly Desktop desktop = new();
    private readonly PadController controller;
    private readonly TouchpadReader touchpad = new();
    private readonly InputHooks hooks;
    private readonly Forms.NotifyIcon icon;
    private readonly Dictionary<Type, Window> windows = [];

    public TrayApp(Application app)
    {
        this.app = app;
        store = new SettingsStore(Dispatcher.CurrentDispatcher, SettingsStore.DefaultFile);
        controller = new PadController(store, desktop);
        hooks = new InputHooks(Dispatcher.CurrentDispatcher, store.Settings.HoldKey);

        hooks.HeldChanged += controller.SetHeld;
        touchpad.Touched += controller.Touch;
        controller.PointerChanged += hooks.SetPointer;
        store.Changed += () => hooks.SetHoldKey(store.Settings.HoldKey);
        SystemEvents.SessionSwitch += OnSessionSwitch;

        var menu = new Forms.ContextMenuStrip();
        menu.Opening += (_, e) =>
        {
            FillMenu(menu);
            e.Cancel = false;
        };
        icon = new Forms.NotifyIcon
        {
            Icon = System.Drawing.Icon.ExtractAssociatedIcon(Environment.ProcessPath!),
            Text = "HoldPad",
            ContextMenuStrip = menu,
            Visible = true,
        };
        icon.MouseClick += (_, e) =>
        {
            // Open the same menu on a left click. Windows Forms only offers this privately.
            if (e.Button == Forms.MouseButtons.Left)
                typeof(Forms.NotifyIcon).GetMethod("ShowContextMenu", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)?.Invoke(icon, null);
        };

        if (touchpad.Count == 0)
            icon.ShowBalloonTip(8000, "HoldPad can’t find a precision touchpad", "Click the HoldPad icon and choose Touchpad Check to see why.", Forms.ToolTipIcon.Info);
        else
            icon.ShowBalloonTip(5000, "HoldPad is ready", $"Hold {store.Settings.HoldKey.Label} and slide a finger up the right edge of your touchpad.", Forms.ToolTipIcon.None);
    }

    public void Dispose()
    {
        SystemEvents.SessionSwitch -= OnSessionSwitch;
        icon.Dispose();
        hooks.Dispose();
        touchpad.Dispose();
        store.Dispose();
    }

    private void OnSessionSwitch(object sender, SessionSwitchEventArgs e) => hooks.Release();

    // The menu

    private void FillMenu(Forms.ContextMenuStrip menu)
    {
        store.Reload();
        var settings = store.Settings;
        menu.Items.Clear();

        AddNote(menu, touchpad.Count == 0 ? "No precision touchpad found" : $"Hold {settings.HoldKey.Label} to use the pad");
        if (store.Problem != null) AddNote(menu, $"Settings not loaded: {store.Problem}");
        menu.Items.Add(new Forms.ToolStripSeparator());

        var keys = new Forms.ToolStripMenuItem($"Hold key: {settings.HoldKey.Label}");
        foreach (var (_, key) in HoldKey.Modifiers) AddKey(keys, key);
        keys.DropDownItems.Add(new Forms.ToolStripSeparator());
        if (!settings.HoldKey.IsModifier) AddKey(keys, settings.HoldKey);
        keys.DropDownItems.Add("Other key…", null, (_, _) => Open(ChooseKey));
        menu.Items.Add(keys);

        menu.Items.Add("Shapes…", null, (_, _) => Open(() => new ShapesWindow(store, controller)));
        AddSwitch(menu, "Show pad on screen", settings.ShowOverlay, () => Save(s => s with { ShowOverlay = !s.ShowOverlay }));
        AddSwitch(menu, "Show what’s playing", settings.ShowNowPlaying, () => Save(s => s with { ShowNowPlaying = !s.ShowNowPlaying }));
        menu.Items.Add(new Forms.ToolStripSeparator());

        AddSwitch(menu, "Start with Windows", StartWithWindows.IsOn, () => StartWithWindows.IsOn = !StartWithWindows.IsOn);
        menu.Items.Add("Open settings file", null, (_, _) => Process.Start("notepad.exe", [store.File])?.Dispose());
        menu.Items.Add("Touchpad check…", null, (_, _) => Open(() => new CheckWindow(touchpad, hooks, desktop)));
        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Items.Add("Quit HoldPad", null, (_, _) => app.Shutdown());

        void AddKey(Forms.ToolStripMenuItem parent, HoldKey key) =>
            parent.DropDownItems.Add(new Forms.ToolStripMenuItem(key.Label, null, (_, _) => Save(s => s with { HoldKey = key }))
            { Checked = settings.HoldKey == key });
    }

    private static void AddNote(Forms.ContextMenuStrip menu, string text) =>
        menu.Items.Add(new Forms.ToolStripMenuItem(text) { Enabled = false });

    private static void AddSwitch(Forms.ContextMenuStrip menu, string text, bool isOn, Action toggle) =>
        menu.Items.Add(new Forms.ToolStripMenuItem(text, null, (_, _) => toggle()) { Checked = isOn });

    private void Save(Func<PadSettings, PadSettings> change)
    {
        if (store.Update(change) is { } problem)
            MessageBox.Show(problem, "HoldPad couldn’t save that", MessageBoxButton.OK, MessageBoxImage.Warning);
    }

    private KeyWindow ChooseKey()
    {
        var window = new KeyWindow(hooks);
        window.Chosen += key => Save(settings => settings with { HoldKey = key });
        return window;
    }

    /// <summary>Opens a window, or brings it to the front if it's already open.</summary>
    private void Open<T>(Func<T> make) where T : Window
    {
        if (!windows.TryGetValue(typeof(T), out var window))
        {
            window = make();
            windows[typeof(T)] = window;
            window.Closed += (_, _) => windows.Remove(typeof(T));
            window.Show();
        }
        window.Activate();
    }
}
