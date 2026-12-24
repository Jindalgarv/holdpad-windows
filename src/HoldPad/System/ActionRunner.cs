using System.ComponentModel;
using System.Diagnostics;
using System.IO;

namespace HoldPad;

/// <summary>Carries out what a button or shape is set to do.</summary>
internal static class ActionRunner
{
    /// <summary>Returns what went wrong, worded for the on-screen pad, or null if it worked.</summary>
    public static string? Run(PadAction action)
    {
        switch (action.Type)
        {
            case ActionKind.Media when action.Media is { } command:
                Keyboard.Press(command);
                return null;
            case ActionKind.Keys when KeyCombo.Parse(action.Value) is { } combo:
                Keyboard.Press(combo);
                return null;
            case ActionKind.Open:
                return Open(Environment.ExpandEnvironmentVariables(action.Value.Trim()));
            default:
                return "Unknown action";
        }
    }

    private static string? Open(string target)
    {
        try
        {
            // The shell finds web addresses, files, folders and most installed programs by name.
            Process.Start(new ProcessStartInfo(target) { UseShellExecute = true })?.Dispose();
            return null;
        }
        catch (Exception error) when (error is Win32Exception or FileNotFoundException or InvalidOperationException)
        {
            return $"Can’t open {target}";
        }
    }
}
