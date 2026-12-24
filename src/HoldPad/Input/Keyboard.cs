using static HoldPad.Native;

namespace HoldPad;

/// <summary>Presses keys for the person.</summary>
internal static class Keyboard
{
    /// <summary>Marks HoldPad's own key presses, so its keyboard hook leaves them alone.</summary>
    public const nuint Marker = 0x484F4C44;

    public static void Press(KeyCombo combo)
    {
        var modifiers = new List<int>();
        if (combo.Modifiers.HasFlag(KeyModifiers.Ctrl)) modifiers.Add(0xA2);
        if (combo.Modifiers.HasFlag(KeyModifiers.Alt)) modifiers.Add(0xA4);
        if (combo.Modifiers.HasFlag(KeyModifiers.Shift)) modifiers.Add(0xA0);
        if (combo.Modifiers.HasFlag(KeyModifiers.Win)) modifiers.Add(0x5B);

        Send([
            .. modifiers.Select(key => Event(key, isUp: false)),
            Event(combo.VirtualKey, isUp: false),
            Event(combo.VirtualKey, isUp: true),
            .. modifiers.AsEnumerable().Reverse().Select(key => Event(key, isUp: true)),
        ]);
    }

    public static void Press(MediaCommand command)
    {
        var key = command switch
        {
            MediaCommand.Next => 0xB0,
            MediaCommand.Previous => 0xB1,
            MediaCommand.PlayPause => 0xB3,
            _ => 0xAD,
        };
        Send([Event(key, isUp: false), Event(key, isUp: true)]);
    }

    public static Input Event(int virtualKey, bool isUp)
    {
        // The arrow keys, media keys and their neighbours need this, or Windows takes them for the number pad.
        var isExtended = virtualKey is >= 0x21 and <= 0x2E or 0x5B or 0x5C or 0x5D or 0xA3 or 0xA5 or >= 0xAD and <= 0xB7;
        return Event(virtualKey, MapVirtualKeyW(virtualKey, 0), isExtended, isUp);
    }

    public static Input Event(int virtualKey, int scanCode, bool isExtended, bool isUp) => new()
    {
        Type = INPUT_KEYBOARD,
        Data = new InputData
        {
            Key = new KeyInput
            {
                VirtualKey = (ushort)virtualKey,
                ScanCode = (ushort)scanCode,
                Flags = (isExtended ? KEYEVENTF_EXTENDEDKEY : 0) | (isUp ? KEYEVENTF_KEYUP : 0),
                ExtraInfo = Marker,
            },
        },
    };

    public static void Send(Input[] inputs)
    {
        unsafe { SendInput(inputs.Length, inputs, sizeof(Input)); }
    }
}
