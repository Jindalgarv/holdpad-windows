using System.Management;

namespace HoldPad;

/// <summary>
/// The brightness of the laptop's own screen, from 0 to 1. Windows can take a while to answer, so
/// everything happens on a background thread and <see cref="Level"/> is the last known value.
/// External screens need a different method, which HoldPad doesn't have yet.
/// </summary>
internal sealed class Brightness
{
    private readonly object gate = new();
    private double? wanted;
    private bool isBusy;

    /// <summary>Null until it's known, and when no screen allows it.</summary>
    public double? Level { get; private set; }

    /// <summary>Checks the level again, in case the brightness keys were used.</summary>
    public void Refresh() => Start(null);

    public void Set(double level)
    {
        Level = Math.Clamp(level, 0, 1);
        Start(Level);
    }

    private void Start(double? level)
    {
        lock (gate)
        {
            // While one change is on its way, only the newest one after it matters.
            if (level != null) wanted = level;
            if (isBusy) return;
            isBusy = true;
        }
        Task.Run(Work);
    }

    private void Work()
    {
        while (true)
        {
            double? level;
            lock (gate)
            {
                level = wanted;
                wanted = null;
            }
            try
            {
                if (level is { } value) Write(value);
                else Level = Read();
            }
            catch (Exception)
            {
                // Screen drivers fail in many ways, and they all mean the brightness can't be changed.
                Level = null;
            }
            lock (gate)
            {
                if (wanted != null) continue;
                isBusy = false;
                return;
            }
        }
    }

    private static double? Read()
    {
        using var search = new ManagementObjectSearcher(@"root\wmi", "SELECT CurrentBrightness FROM WmiMonitorBrightness WHERE Active = TRUE");
        using var screens = search.Get();
        foreach (var screen in screens)
            using (screen) return Convert.ToByte(screen["CurrentBrightness"]) / 100.0;
        return null;
    }

    private static void Write(double level)
    {
        using var search = new ManagementObjectSearcher(@"root\wmi", "SELECT * FROM WmiMonitorBrightnessMethods WHERE Active = TRUE");
        using var screens = search.Get();
        foreach (var screen in screens.Cast<ManagementObject>())
            using (screen) screen.InvokeMethod("WmiSetBrightness", [1u, (byte)Math.Round(level * 100)]);
    }
}
