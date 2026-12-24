using System.Text.Json;
using System.Text.Json.Serialization;

namespace HoldPad.Core;

[Flags]
public enum KeyModifiers { None = 0, Ctrl = 1, Alt = 2, Shift = 4, Win = 8 }

/// <summary>A keyboard shortcut written as text, such as "ctrl+shift+s".</summary>
public readonly record struct KeyCombo(KeyModifiers Modifiers, int VirtualKey)
{
    /// <summary>Returns null unless the text is any number of modifiers followed by one known key.</summary>
    public static KeyCombo? Parse(string? text)
    {
        var parts = (text ?? "").ToLowerInvariant().Split('+').Select(part => part.Trim()).ToArray();
        if (!KeyNames.Codes.TryGetValue(parts[^1], out var key)) return null;

        var modifiers = KeyModifiers.None;
        foreach (var part in parts[..^1])
        {
            switch (part)
            {
                case "ctrl" or "control": modifiers |= KeyModifiers.Ctrl; break;
                case "alt": modifiers |= KeyModifiers.Alt; break;
                case "shift": modifiers |= KeyModifiers.Shift; break;
                case "win" or "windows": modifiers |= KeyModifiers.Win; break;
                default: return null;
            }
        }
        return new KeyCombo(modifiers, key);
    }

    public override string ToString()
    {
        var parts = new[] { KeyModifiers.Win, KeyModifiers.Ctrl, KeyModifiers.Alt, KeyModifiers.Shift };
        var modifiers = Modifiers;
        return string.Concat(parts.Where(m => modifiers.HasFlag(m)).Select(m => m + "+"))
            + KeyNames.Label(VirtualKey);
    }
}

/// <summary>The key that turns the touchpad into a pad, by Windows virtual-key code.</summary>
[JsonConverter(typeof(HoldKeyConverter))]
public readonly record struct HoldKey(int VirtualKey)
{
    /// <summary>Keys that type nothing by themselves. They open the pad at once.</summary>
    public static readonly IReadOnlyList<(string Name, HoldKey Key)> Modifiers =
    [
        ("rightAlt", new(0xA5)), ("leftAlt", new(0xA4)), ("rightCtrl", new(0xA3)), ("leftCtrl", new(0xA2)),
        ("rightShift", new(0xA1)), ("leftShift", new(0xA0)), ("rightWin", new(0x5C)), ("leftWin", new(0x5B)),
    ];

    public static readonly HoldKey RightAlt = new(0xA5);

    /// <summary>Other keys open the pad after a long press, and a quick tap still types them.</summary>
    public bool IsModifier
    {
        get
        {
            var key = this;
            return Modifiers.Any(m => m.Key == key);
        }
    }

    /// <summary>How the key is written in the settings file.</summary>
    public string Name
    {
        get
        {
            var key = this;
            return Modifiers.FirstOrDefault(m => m.Key == key).Name
                ?? KeyNames.NameOf(VirtualKey)
                ?? $"key{VirtualKey}";
        }
    }

    public string Label => VirtualKey switch
    {
        0xA5 => "right Alt", 0xA4 => "left Alt", 0xA3 => "right Ctrl", 0xA2 => "left Ctrl",
        0xA1 => "right Shift", 0xA0 => "left Shift", 0x5C => "right Windows key", 0x5B => "left Windows key",
        _ => KeyNames.Label(VirtualKey),
    };

    public static HoldKey? Parse(string? name)
    {
        if (name == null) return null;
        foreach (var modifier in Modifiers)
            if (modifier.Name == name) return modifier.Key;
        if (KeyNames.Codes.TryGetValue(name.ToLowerInvariant(), out var code)) return new HoldKey(code);
        return name.StartsWith("key", StringComparison.Ordinal) && int.TryParse(name[3..], out code)
            ? FromVirtualKey(code) : null;
    }

    /// <summary>Makes the hold key for a key someone pressed, or null for one that can't be held.</summary>
    public static HoldKey? FromVirtualKey(int code) =>
        // Below 8 are mouse buttons, 16 to 18 are modifiers without a side, and 231 carries typed text.
        code is >= 8 and < 255 and not (16 or 17 or 18 or 231) ? new HoldKey(code) : null;
}

internal sealed class HoldKeyConverter : JsonConverter<HoldKey>
{
    public override HoldKey Read(ref Utf8JsonReader reader, Type type, JsonSerializerOptions options) =>
        HoldKey.Parse(reader.TokenType == JsonTokenType.String ? reader.GetString() : null) ?? throw new JsonException();

    public override void Write(Utf8JsonWriter writer, HoldKey value, JsonSerializerOptions options) =>
        writer.WriteStringValue(value.Name);
}

internal static class KeyNames
{
    public static readonly Dictionary<string, int> Codes = Build();

    private static Dictionary<string, int> Build()
    {
        var codes = new Dictionary<string, int>
        {
            ["space"] = 0x20, ["enter"] = 0x0D, ["return"] = 0x0D, ["tab"] = 0x09, ["escape"] = 0x1B, ["esc"] = 0x1B,
            ["backspace"] = 0x08, ["delete"] = 0x2E, ["insert"] = 0x2D, ["home"] = 0x24, ["end"] = 0x23,
            ["pageup"] = 0x21, ["pagedown"] = 0x22, ["left"] = 0x25, ["up"] = 0x26, ["right"] = 0x27, ["down"] = 0x28,
            ["printscreen"] = 0x2C, ["capslock"] = 0x14, ["menu"] = 0x5D,
            [";"] = 0xBA, ["="] = 0xBB, [","] = 0xBC, ["-"] = 0xBD, ["."] = 0xBE, ["/"] = 0xBF, ["`"] = 0xC0,
            ["["] = 0xDB, ["\\"] = 0xDC, ["]"] = 0xDD, ["'"] = 0xDE,
        };
        for (var c = 'a'; c <= 'z'; c++) codes[c.ToString()] = 0x41 + (c - 'a');
        for (var c = '0'; c <= '9'; c++) codes[c.ToString()] = c;
        for (var i = 1; i <= 24; i++) codes[$"f{i}"] = 0x6F + i;
        return codes;
    }

    /// <summary>The usual name of a key, or null if it has none here.</summary>
    public static string? NameOf(int code) => code switch
    {
        0x1B => "escape",
        0x0D => "enter",
        _ => Codes.FirstOrDefault(entry => entry.Value == code).Key,
    };

    public static string Label(int code) => code switch
    {
        0x14 => "Caps Lock", 0x21 => "Page Up", 0x22 => "Page Down", 0x2C => "Print Screen", 0x5D => "Menu key",
        _ => NameOf(code) is { } name ? char.ToUpperInvariant(name[0]) + name[1..] : $"key {code}",
    };
}
