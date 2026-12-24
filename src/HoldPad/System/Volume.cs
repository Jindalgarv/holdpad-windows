using System.Runtime.InteropServices;

namespace HoldPad;

/// <summary>The volume of the current speakers or headphones, from 0 to 1.</summary>
internal static class Volume
{
    /// <summary>The current volume, or null when nothing can play sound.</summary>
    public static double? Read()
    {
        try
        {
            var endpoint = Open();
            endpoint.GetMasterVolumeLevelScalar(out var level);
            return level;
        }
        catch (Exception error) when (IsMissing(error))
        {
            return null;
        }
    }

    public static void Write(double level)
    {
        try
        {
            var endpoint = Open();
            endpoint.SetMasterVolumeLevelScalar((float)Math.Clamp(level, 0, 1), 0);
            // Turning the volume up should be heard, so take the sound off mute.
            if (level > 0) endpoint.SetMute(false, 0);
        }
        catch (Exception error) when (IsMissing(error))
        {
            // The device was unplugged while sliding.
        }
    }

    private static bool IsMissing(Exception error) => error is COMException or InvalidCastException or NotImplementedException;

    private static IAudioEndpointVolume Open()
    {
        var devices = (IMMDeviceEnumerator)new MMDeviceEnumerator();
        const int output = 0, multimedia = 1, everything = 23;
        devices.GetDefaultAudioEndpoint(output, multimedia, out var device);
        var id = typeof(IAudioEndpointVolume).GUID;
        device.Activate(ref id, everything, 0, out var endpoint);
        return (IAudioEndpointVolume)endpoint;
    }

    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
    private class MMDeviceEnumerator;

    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDeviceEnumerator
    {
        void EnumAudioEndpoints(int flow, int states, out nint devices);
        void GetDefaultAudioEndpoint(int flow, int role, out IMMDevice device);
    }

    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDevice
    {
        void Activate(ref Guid id, int context, nint parameters, [MarshalAs(UnmanagedType.IUnknown)] out object result);
    }

    // The methods must stay in this order, because Windows finds them by position.
    [ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioEndpointVolume
    {
        void RegisterControlChangeNotify(nint callback);
        void UnregisterControlChangeNotify(nint callback);
        void GetChannelCount(out int count);
        void SetMasterVolumeLevel(float decibels, nint context);
        void SetMasterVolumeLevelScalar(float level, nint context);
        void GetMasterVolumeLevel(out float decibels);
        void GetMasterVolumeLevelScalar(out float level);
        void SetChannelVolumeLevel(int channel, float decibels, nint context);
        void SetChannelVolumeLevelScalar(int channel, float level, nint context);
        void GetChannelVolumeLevel(int channel, out float decibels);
        void GetChannelVolumeLevelScalar(int channel, out float level);
        void SetMute([MarshalAs(UnmanagedType.Bool)] bool mute, nint context);
        void GetMute([MarshalAs(UnmanagedType.Bool)] out bool mute);
    }
}
