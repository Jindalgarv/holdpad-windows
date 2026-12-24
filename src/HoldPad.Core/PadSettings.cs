using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace HoldPad.Core;

/// <summary>What an edge slider changes.</summary>
public enum SliderControl { Off, Brightness, Volume }

public enum MediaCommand { PlayPause, Next, Previous, Mute }

public enum ActionKind
{
    /// <summary>playPause, next, previous or mute</summary>
    Media,
    /// <summary>A keyboard shortcut, such as "ctrl+shift+s"</summary>
    Keys,
    /// <summary>A web address, a file or folder path, or a program's name</summary>
    Open,
}

/// <summary>Something a button or shape does.</summary>
public sealed record PadAction(ActionKind Type, string Value)
{
    [JsonIgnore]
    public MediaCommand? Media => Value switch
    {
        "playPause" => MediaCommand.PlayPause,
        "next" => MediaCommand.Next,
        "previous" => MediaCommand.Previous,
        "mute" => MediaCommand.Mute,
        _ => null,
    };

    /// <summary>The action in plain words, such as "Press Ctrl+Z".</summary>
    [JsonIgnore]
    public string Summary => Type switch
    {
        ActionKind.Media => Media switch
        {
            MediaCommand.PlayPause => "Play or pause",
            MediaCommand.Next => "Next track",
            MediaCommand.Previous => "Previous track",
            MediaCommand.Mute => "Mute",
            _ => Value,
        },
        ActionKind.Keys => $"Press {KeyCombo.Parse(Value)?.ToString() ?? Value}",
        _ => $"Open {Value}",
    };

    /// <summary>What's wrong with this action, or null if it can run.</summary>
    [JsonIgnore]
    public string? Problem => Type switch
    {
        ActionKind.Media when Media == null =>
            $"“{Value}” isn't a media command. Use playPause, next, previous or mute.",
        ActionKind.Keys when KeyCombo.Parse(Value) == null =>
            $"“{Value}” isn't a shortcut HoldPad can read. Write it like ctrl+shift+s.",
        ActionKind.Open when string.IsNullOrWhiteSpace(Value) => "The action needs something to open.",
        _ => null,
    };
}

public sealed record PadButton(string Title, PadAction Action);

public sealed record PadShape(string Name, PadAction Action, IReadOnlyList<ShapeSample> Samples);

/// <summary>A problem in the settings file, worded for the person who edited it.</summary>
public sealed class SettingsException(string message) : Exception(message);

/// <summary>Everything in the settings file. Anything left out of the file keeps its default.</summary>
public sealed record PadSettings
{
    public const int MostButtons = 8;

    public HoldKey HoldKey { get; init; } = HoldKey.RightAlt;
    public bool ShowOverlay { get; init; } = true;
    public bool ShowNowPlaying { get; init; } = true;
    public SliderControl LeftEdge { get; init; } = SliderControl.Brightness;
    public SliderControl RightEdge { get; init; } = SliderControl.Volume;
    public IReadOnlyList<PadButton> Buttons { get; init; } =
    [
        new("Previous", new PadAction(ActionKind.Media, "previous")),
        new("Play", new PadAction(ActionKind.Media, "playPause")),
        new("Next", new PadAction(ActionKind.Media, "next")),
    ];
    public IReadOnlyList<PadShape> Shapes { get; init; } = StarterShapes.All;

    [JsonIgnore]
    public PadLayout Layout =>
        new(Buttons.Count, LeftEdge != SliderControl.Off, RightEdge != SliderControl.Off);

    // Reading and writing the file

    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase, allowIntegerValues: false) },
        WriteIndented = true,
        // Keeps characters such as + and “ readable in the file.
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    /// <summary>Reads the file's contents. Throws a <see cref="SettingsException"/> that can be shown as it is.</summary>
    public static PadSettings Read(string text)
    {
        PadSettings? settings;
        try
        {
            settings = JsonSerializer.Deserialize<PadSettings>(text, Options);
        }
        catch (JsonException error)
        {
            throw new SettingsException(Describe(error));
        }
        if (settings == null) throw new SettingsException("It's empty.");
        settings.Check();
        return settings;
    }

    public string FileContents() => JsonSerializer.Serialize(this, Options) + Environment.NewLine;

    private void Check()
    {
        // JSON can leave out or null anything, whatever the types say.
        if (Buttons is null || Shapes is null) throw new SettingsException("The buttons and shapes can't be null.");
        if (Buttons.Count > MostButtons) throw new SettingsException($"There can be at most {MostButtons} buttons.");
        foreach (var button in Buttons)
        {
            if (button is not { Title: not null, Action.Value: not null })
                throw new SettingsException("Every button needs a title and an action.");
            if (button.Action.Problem is { } problem)
                throw new SettingsException($"Button “{button.Title}”: {problem}");
        }

        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var shape in Shapes)
        {
            if (shape is not { Name: not null, Action.Value: not null })
                throw new SettingsException("Every shape needs a name and an action.");
            if (shape.Action.Problem is { } problem) throw new SettingsException($"Shape “{shape.Name}”: {problem}");
            if (shape.Samples is not { Count: > 0 }) throw new SettingsException($"Shape “{shape.Name}” has no drawings.");
            if (!names.Add(shape.Name)) throw new SettingsException($"Two shapes are called “{shape.Name}”.");
        }
    }

    private static string Describe(JsonException error)
    {
        // A mistake in the JSON itself comes wrapped. Anything else is a value that doesn't fit.
        if (error.InnerException is JsonException || string.IsNullOrEmpty(error.Path) || error.Path == "$")
            return $"It isn't valid JSON near line {(error.LineNumber ?? 0) + 1}. Look for a missing comma, quote or bracket.";
        var place = error.Path.TrimStart('$', '.').Replace("[", ", item ").Replace("]", "").Replace(".", ", ");
        // Count from 1, as people do.
        place = System.Text.RegularExpressions.Regex.Replace(place, @"item (\d+)", m => $"item {int.Parse(m.Groups[1].Value) + 1}");
        return $"The value of {place} isn't one HoldPad knows.";
    }
}

/// <summary>Two shapes that work straight after installing.</summary>
internal static class StarterShapes
{
    public static IReadOnlyList<PadShape> All { get; } =
    [
        Shape("Circle", new PadAction(ActionKind.Keys, "win+shift+s"), Enumerable.Range(0, 49).Select(step =>
        {
            var angle = step / 48.0 * 2 * Math.PI;
            return new PadPoint(0.5 + 0.25 * Math.Sin(angle) / PadPoint.Aspect, 0.45 + 0.25 * Math.Cos(angle));
        })),
        Shape("Z", new PadAction(ActionKind.Keys, "ctrl+z"), [new(0.35, 0.7), new(0.65, 0.7), new(0.35, 0.2), new(0.65, 0.2)]),
    ];

    private static PadShape Shape(string name, PadAction action, IEnumerable<PadPoint> stroke) =>
        new(name, action, [ShapeSample.From(stroke)!]);
}
