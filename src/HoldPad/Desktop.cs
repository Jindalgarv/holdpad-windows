namespace HoldPad;

/// <summary>What the pad controls. The self-test swaps this for a pretend one, so it changes nothing real.</summary>
internal interface IDesktop
{
    double? ReadLevel(SliderControl control);
    void WriteLevel(SliderControl control, double level);
    /// <summary>Returns what went wrong, or null if it worked.</summary>
    string? Run(PadAction action);
    Task<Track?> ReadTrack();
}

internal sealed class Desktop : IDesktop
{
    private readonly Brightness brightness = new();

    public Desktop() => brightness.Refresh();

    public double? ReadLevel(SliderControl control)
    {
        switch (control)
        {
            case SliderControl.Volume:
                return Volume.Read();
            case SliderControl.Brightness:
                brightness.Refresh();
                return brightness.Level;
            default:
                return null;
        }
    }

    public void WriteLevel(SliderControl control, double level)
    {
        if (control == SliderControl.Volume) Volume.Write(level);
        if (control == SliderControl.Brightness) brightness.Set(level);
    }

    public string? Run(PadAction action) => ActionRunner.Run(action);
    public Task<Track?> ReadTrack() => NowPlaying.Read();
}
