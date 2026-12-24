using System.IO;
using Windows.Media.Control;

namespace HoldPad;

/// <summary>The song or video that is playing, or that was paused.</summary>
/// <param name="Cover">The cover as an image file, if the app shares one.</param>
internal sealed record Track(string Title, string? Artist, bool IsPlaying, byte[]? Cover);

/// <summary>Asks Windows what is playing, in any app.</summary>
internal static class NowPlaying
{
    private static GlobalSystemMediaTransportControlsSessionManager? manager;

    /// <summary>Returns null when there is no track, or when Windows can't say.</summary>
    public static async Task<Track?> Read()
    {
        try
        {
            manager ??= await GlobalSystemMediaTransportControlsSessionManager.RequestAsync();
            if (manager.GetCurrentSession() is not { } session) return null;

            var details = await session.TryGetMediaPropertiesAsync();
            if (string.IsNullOrWhiteSpace(details?.Title)) return null;
            var isPlaying = session.GetPlaybackInfo()?.PlaybackStatus
                == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;
            var artist = string.IsNullOrWhiteSpace(details.Artist) ? null : details.Artist.Trim();
            return new Track(details.Title.Trim(), artist, isPlaying, await ReadCover(details));
        }
        catch (Exception)
        {
            // The answer comes from other people's apps, and nothing they do should stop the pad.
            manager = null;
            return null;
        }
    }

    private static async Task<byte[]?> ReadCover(GlobalSystemMediaTransportControlsSessionMediaProperties details)
    {
        if (details.Thumbnail == null) return null;
        try
        {
            using var source = await details.Thumbnail.OpenReadAsync();
            using var stream = source.AsStreamForRead();
            using var copy = new MemoryStream();
            await stream.CopyToAsync(copy);
            return copy.ToArray();
        }
        catch (Exception)
        {
            return null; // Players sometimes swap the cover while it's being read.
        }
    }
}
