using System.Windows;

namespace HoldPad;

/// <summary>Records a new hold key.</summary>
internal sealed partial class KeyWindow : Window
{
    private readonly InputHooks hooks;
    private HoldKey? key;

    public KeyWindow(InputHooks hooks)
    {
        this.hooks = hooks;
        InitializeComponent();
        KeyFrame.Background = Theme.Ink;
        KeyName.Foreground = Theme.Accent;
        Note.Text = "The Fn key works inside the keyboard, so Windows never sees it.";
        // Only take keys while this window is in front, so the rest of Windows keeps working.
        Activated += (_, _) => hooks.Record(Show);
        Deactivated += (_, _) => hooks.Record(null);
        Closed += (_, _) => hooks.Record(null);
    }

    public event Action<HoldKey>? Chosen;

    private void Show(int virtualKey)
    {
        key = HoldKey.FromVirtualKey(virtualKey);
        KeyName.Text = key?.Label ?? "…";
        Note.Text = key switch
        {
            null => "That key can’t be used. Choose another one.",
            { IsModifier: true } => "The pad opens as soon as you hold this key. Shortcuts that use it still work.",
            _ => "A quick tap still types this key. A long press opens the pad, so holding it no longer repeats it.",
        };
        UseButton.IsEnabled = key != null;
    }

    private void OnCancel(object sender, RoutedEventArgs e) => Close();

    private void OnUse(object sender, RoutedEventArgs e)
    {
        if (key is not { } chosen) return;
        Close();
        Chosen?.Invoke(chosen);
    }
}
