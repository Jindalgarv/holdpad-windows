using System.Windows;
using System.Windows.Controls;

namespace HoldPad;

/// <summary>Lists the shapes and teaches new ones.</summary>
internal sealed partial class ShapesWindow : Window
{
    private readonly SettingsStore store;
    private readonly PadController controller;
    private ShapeTeacher? teacher;
    private string? note;

    public ShapesWindow(SettingsStore store, PadController controller)
    {
        this.store = store;
        this.controller = controller;
        InitializeComponent();
        store.Changed += Refresh;
        Closed += (_, _) =>
        {
            store.Changed -= Refresh;
            controller.Teach = null;
        };
        Refresh();
    }

    private ActionKind Kind => KindBox.SelectedIndex switch { 1 => ActionKind.Open, 2 => ActionKind.Media, _ => ActionKind.Keys };

    private PadAction Action =>
        new(Kind, Kind == ActionKind.Media ? (string)((ComboBoxItem)MediaBox.SelectedItem).Tag : ValueBox.Text.Trim());

    /// <summary>What still has to happen before the shape can be saved, or null if it's ready.</summary>
    private string? Missing
    {
        get
        {
            var name = NameBox.Text.Trim();
            if (name.Length == 0) return "Give the shape a name.";
            if (store.Settings.Shapes.Any(shape => shape.Name.Equals(name, StringComparison.OrdinalIgnoreCase)))
                return $"There’s already a shape called “{name}”.";
            if (Kind != ActionKind.Media && ValueBox.Text.Trim().Length == 0)
                return Kind == ActionKind.Keys ? "Type the shortcut it should press." : "Type what it should open.";
            return Action.Problem ?? (teacher?.IsFinished == true ? null : $"Draw the shape {ShapeTeacher.DrawingsNeeded} times.");
        }
    }

    private void Refresh()
    {
        if (!IsInitialized) return;

        ShapeList.Children.Clear();
        foreach (var shape in store.Settings.Shapes) ShapeList.Children.Add(Row(shape));
        if (store.Settings.Shapes.Count == 0) ShapeList.Children.Add(new TextBlock { Text = "None yet. Add one below.", Opacity = 0.75 });

        var isMedia = Kind == ActionKind.Media;
        ValueBox.Visibility = isMedia ? Visibility.Collapsed : Visibility.Visible;
        MediaBox.Visibility = isMedia ? Visibility.Visible : Visibility.Collapsed;
        ValueLabel.Target = isMedia ? MediaBox : ValueBox;
        ValueLabel.Content = Kind switch
        {
            ActionKind.Keys => "_Shortcut, such as ctrl+shift+s",
            ActionKind.Open => @"_Program, path or address, such as notepad or https://example.com",
            _ => "_Command",
        };

        var samples = teacher?.Samples ?? [];
        var isDrawing = teacher is { IsFinished: false };
        Drawings.Children.Clear();
        for (var i = 0; i < ShapeTeacher.DrawingsNeeded; i++)
        {
            Drawings.Children.Add(new ShapePicture
            {
                Sample = i < samples.Count ? samples[i] : null,
                Number = i + 1,
                IsNext = isDrawing && i == samples.Count,
                Margin = new Thickness(0, 0, 10, 0),
            });
        }
        DrawButton.Content = teacher == null ? "Draw it" : "Start again";
        SaveButton.IsEnabled = Missing == null;
        Hint.Text = note ?? (isDrawing
            ? $"Hold {store.Settings.HoldKey.Label} and draw it in the middle of the touchpad ({samples.Count + 1} of {ShapeTeacher.DrawingsNeeded})."
            : Missing ?? "Ready to save.");
        controller.Teach = isDrawing ? Receive : null;
    }

    private UIElement Row(PadShape shape)
    {
        var delete = new Button { Content = "Delete", Padding = new Thickness(12, 4, 12, 4), VerticalAlignment = VerticalAlignment.Center };
        System.Windows.Automation.AutomationProperties.SetName(delete, $"Delete {shape.Name}");
        delete.Click += (_, _) => Delete(shape);
        DockPanel.SetDock(delete, Dock.Right);

        var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 12, 0) };
        text.Children.Add(new TextBlock { Text = shape.Name });
        text.Children.Add(new TextBlock { Text = shape.Action.Summary, Opacity = 0.75, FontSize = 13, TextTrimming = TextTrimming.CharacterEllipsis });

        var row = new DockPanel { Margin = new Thickness(0, 0, 4, 8) };
        row.Children.Add(delete);
        row.Children.Add(new ShapePicture { Sample = shape.Samples[0] });
        row.Children.Add(text);
        return row;
    }

    /// <summary>Takes one drawing from the touchpad. Returns what to show on the pad.</summary>
    private (string Text, bool Accepted) Receive(IReadOnlyList<PadPoint> points)
    {
        var answer = teacher!.Add(points);
        note = answer switch
        {
            ShapeTeacher.Answer.Different => "That one looked different from the first. Try it again.",
            ShapeTeacher.Answer.Clashes => $"That’s too close to “{teacher.ClashingShape}”. Try a different shape.",
            ShapeTeacher.Answer.Unreadable => "That was too short to read. Try a bigger one.",
            _ => null,
        };
        var count = teacher.Samples.Count;
        Refresh();
        return note == null ? ($"{count} of {ShapeTeacher.DrawingsNeeded}", true) : ("Try again", false);
    }

    private void OnEdited(object sender, RoutedEventArgs e)
    {
        note = null;
        Refresh();
    }

    private void OnKindChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!IsInitialized) return;
        note = null;
        ValueBox.Clear();
        Refresh();
    }

    private void OnDraw(object sender, RoutedEventArgs e)
    {
        teacher = new ShapeTeacher(store.Settings.Shapes);
        note = null;
        Refresh();
    }

    private void OnSave(object sender, RoutedEventArgs e)
    {
        if (Missing != null || teacher == null) return;
        var shape = new PadShape(NameBox.Text.Trim(), Action, [.. teacher.Samples]);
        var problem = store.Update(settings => settings with { Shapes = [.. settings.Shapes, shape] });
        if (problem == null)
        {
            teacher = null;
            NameBox.Clear();
            ValueBox.Clear();
        }
        note = problem;
        Refresh();
    }

    private void Delete(PadShape shape)
    {
        var answer = MessageBox.Show(this, $"Delete “{shape.Name}” and its drawings?", "HoldPad",
            MessageBoxButton.OKCancel, MessageBoxImage.Question, MessageBoxResult.Cancel);
        if (answer != MessageBoxResult.OK) return;
        note = store.Update(settings => settings with { Shapes = [.. settings.Shapes.Where(other => other.Name != shape.Name)] });
        Refresh();
    }
}
