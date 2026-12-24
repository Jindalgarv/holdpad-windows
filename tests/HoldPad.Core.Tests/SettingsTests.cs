namespace HoldPad.Core.Tests;

public class SettingsTests
{
    private static string Problem(string text) => Assert.Throws<SettingsException>(() => PadSettings.Read(text)).Message;

    [Fact]
    public void Defaults_survive_saving()
    {
        var settings = new PadSettings();
        var copy = PadSettings.Read(settings.FileContents());
        Assert.Equal(HoldKey.RightAlt, copy.HoldKey);
        Assert.Equal(settings.Buttons, copy.Buttons);
        Assert.Equal(settings.Shapes.Select(s => (s.Name, s.Action)), copy.Shapes.Select(s => (s.Name, s.Action)));
        Assert.Contains("\"holdKey\": \"rightAlt\"", settings.FileContents());
        Assert.Contains("win+shift+s", settings.FileContents());
    }

    [Fact]
    public void Anything_left_out_keeps_its_default()
    {
        var settings = PadSettings.Read("""{ "holdKey": "space", "leftEdge": "off", }""");
        Assert.Equal(new HoldKey(0x20), settings.HoldKey);
        Assert.False(settings.Layout.HasLeftSlider);
        Assert.Equal(SliderControl.Volume, settings.RightEdge);
        Assert.Equal(3, settings.Buttons.Count);
    }

    [Theory]
    [InlineData("""{ "holdKey": "space" """, "It isn't valid JSON near line 1. Look for a missing comma, quote or bracket.")]
    [InlineData("""{ "holdKey": "banana" }""", "The value of holdKey isn't one HoldPad knows.")]
    [InlineData("""{ "holdKey": 5 }""", "The value of holdKey isn't one HoldPad knows.")]
    [InlineData("""{ "leftEdge": "sound" }""", "The value of leftEdge isn't one HoldPad knows.")]
    [InlineData("""{ "buttons": null }""", "The buttons and shapes can't be null.")]
    [InlineData("""{ "buttons": [{ "title": "Copy" }] }""", "Every button needs a title and an action.")]
    [InlineData("""{ "buttons": [{ "title": "Copy", "action": { "type": "keys", "value": "ctrl+banana" } }] }""",
        "Button “Copy”: “ctrl+banana” isn't a shortcut HoldPad can read. Write it like ctrl+shift+s.")]
    [InlineData("""{ "buttons": [{ "title": "Copy", "action": { "type": "jump", "value": "x" } }] }""",
        "The value of buttons, item 1, action, type isn't one HoldPad knows.")]
    [InlineData("""{ "shapes": [{ "name": "A", "action": { "type": "keys", "value": "a" }, "samples": ["nonsense"] }] }""",
        "The value of shapes, item 1, samples, item 1 isn't one HoldPad knows.")]
    [InlineData("""{ "shapes": [{ "name": "A", "action": { "type": "keys", "value": "a" }, "samples": [] }] }""",
        "Shape “A” has no drawings.")]
    [InlineData("null", "It's empty.")]
    public void Mistakes_are_explained(string text, string message) => Assert.Equal(message, Problem(text));

    [Fact]
    public void Too_many_buttons_and_repeated_shapes_are_refused()
    {
        var settings = new PadSettings();
        Assert.Contains("at most 8", Problem((settings with { Buttons = [.. Enumerable.Repeat(settings.Buttons[0], 9)] }).FileContents()));
        Assert.Contains("Two shapes", Problem((settings with { Shapes = [settings.Shapes[0], settings.Shapes[0]] }).FileContents()));
    }

    [Fact]
    public void Actions_read_as_plain_words()
    {
        Assert.Equal("Press Win+Shift+S", new PadAction(ActionKind.Keys, "win+shift+s").Summary);
        Assert.Equal("Press Ctrl+Page Down", new PadAction(ActionKind.Keys, "ctrl + pagedown").Summary);
        Assert.Equal("Play or pause", new PadAction(ActionKind.Media, "playPause").Summary);
        Assert.Equal("Open notepad", new PadAction(ActionKind.Open, "notepad").Summary);
    }
}

public class KeyTests
{
    [Fact]
    public void Reads_shortcuts()
    {
        Assert.Equal(new KeyCombo(KeyModifiers.Ctrl | KeyModifiers.Shift, 0x53), KeyCombo.Parse(" Ctrl + shift+S "));
        Assert.Equal(new KeyCombo(KeyModifiers.None, 0x20), KeyCombo.Parse("space"));
    }

    [Theory]
    [InlineData("")]
    [InlineData("ctrl")]
    [InlineData("ctrl+")]
    [InlineData("+4")]
    [InlineData("cmd+4")]
    [InlineData(null)]
    public void Refuses_what_it_cannot_press(string? text) => Assert.Null(KeyCombo.Parse(text));

    [Fact]
    public void Every_key_that_can_be_chosen_survives_saving()
    {
        for (var code = 0; code < 300; code++)
            if (HoldKey.FromVirtualKey(code) is { } key)
                Assert.Equal(key, HoldKey.Parse(key.Name));
        Assert.Null(HoldKey.FromVirtualKey(1)); // a mouse button
        Assert.Null(HoldKey.Parse("key17"));
        Assert.True(HoldKey.RightAlt.IsModifier);
        Assert.Equal("Caps Lock", HoldKey.Parse("capslock")!.Value.Label);
    }
}

public class HoldKeyTrackerTests
{
    private readonly HoldKeyTracker alt = new(HoldKey.RightAlt);
    private readonly HoldKeyTracker space = new(new HoldKey(0x20));

    [Fact]
    public void A_modifier_opens_the_pad_at_once()
    {
        Assert.Equal(new KeyAnswer(true, PadChange.Open), alt.HoldKeyDown(false));
        Assert.Equal(new KeyAnswer(true), alt.HoldKeyDown(false)); // Windows repeats keys that are down
        Assert.Equal(new KeyAnswer(true, PadChange.Close), alt.HoldKeyUp(false));
    }

    [Fact]
    public void A_quick_tap_of_a_modifier_still_does_its_job()
    {
        alt.HoldKeyDown(false);
        Assert.Equal(new KeyAnswer(true, PadChange.Close, Retype.Tap), alt.HoldKeyUp(true));
    }

    [Fact]
    public void Right_Alt_still_types_symbols()
    {
        alt.HoldKeyDown(false);
        Assert.Equal(new KeyAnswer(true, PadChange.Close, Retype.HoldThenThis), alt.OtherKeyDown());
        Assert.True(alt.IsTyping);
        Assert.False(alt.HoldKeyDown(false).Swallow);
        Assert.False(alt.OtherKeyDown().Swallow);
        Assert.Equal(new KeyAnswer(false), alt.HoldKeyUp(false));
    }

    [Fact]
    public void Shortcuts_are_left_alone()
    {
        Assert.Equal(new KeyAnswer(false), alt.HoldKeyDown(true));
        Assert.Equal(new KeyAnswer(false), alt.HoldKeyUp(false));
        Assert.Equal(new KeyAnswer(false), space.HoldKeyDown(true));
        Assert.Equal(new KeyAnswer(false), space.HoldKeyUp(false));
    }

    [Fact]
    public void A_quick_tap_of_an_ordinary_key_types_it()
    {
        Assert.Equal(new KeyAnswer(true, StartTimer: true), space.HoldKeyDown(false));
        Assert.Equal(new KeyAnswer(true, Retype: Retype.Tap), space.HoldKeyUp(true));
        Assert.Equal(new KeyAnswer(false), space.TimerEnded());
    }

    [Fact]
    public void A_long_press_opens_the_pad_and_types_nothing()
    {
        space.HoldKeyDown(false);
        Assert.Equal(new KeyAnswer(false, PadChange.Open), space.TimerEnded());
        Assert.True(space.HoldKeyDown(false).Swallow);
        Assert.Equal(new KeyAnswer(true, PadChange.Close), space.HoldKeyUp(true));
    }

    [Fact]
    public void Fast_typing_keeps_its_order()
    {
        space.HoldKeyDown(false);
        Assert.Equal(new KeyAnswer(true, Retype: Retype.HoldThenThis), space.OtherKeyDown());
        Assert.Equal(new KeyAnswer(false), space.TimerEnded());
        Assert.Equal(new KeyAnswer(false), space.HoldKeyUp(false));
    }

    [Fact]
    public void Letting_go_early_ignores_the_key_until_it_is_released()
    {
        alt.HoldKeyDown(false);
        Assert.True(alt.LetGo());
        Assert.Equal(new KeyAnswer(true), alt.HoldKeyDown(false));
        Assert.Equal(new KeyAnswer(true), alt.HoldKeyUp(false));
        Assert.Equal(PadChange.Open, alt.HoldKeyDown(false).Pad);
    }
}
