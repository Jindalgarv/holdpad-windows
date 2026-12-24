using System.IO;
using System.Windows.Threading;

namespace HoldPad;

/// <summary>Loads and saves the settings file, and notices when someone has edited it.</summary>
internal sealed class SettingsStore : IDisposable
{
    private readonly Dispatcher dispatcher;
    private readonly FileSystemWatcher? watcher;
    private DateTime loadedVersion;

    public SettingsStore(Dispatcher dispatcher, string file)
    {
        this.dispatcher = dispatcher;
        File = file;
        try
        {
            var folder = Path.GetDirectoryName(file)!;
            Directory.CreateDirectory(folder);
            if (!System.IO.File.Exists(file)) Write(Settings);
            watcher = new FileSystemWatcher(folder, Path.GetFileName(file)) { EnableRaisingEvents = true };
            watcher.Changed += OnFileChanged;
            watcher.Created += OnFileChanged;
            watcher.Renamed += OnFileChanged;
        }
        catch (Exception error) when (IsFileError(error))
        {
            Problem = "The file can’t be created.";
            return;
        }
        loadedVersion = default;
        Reload();
    }

    public static string DefaultFile =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "HoldPad", "settings.json");

    public string File { get; }
    public PadSettings Settings { get; private set; } = new();

    /// <summary>What's wrong with the file. Until it's fixed, the last good settings stay in use.</summary>
    public string? Problem { get; private set; }

    /// <summary>Raised on the main thread.</summary>
    public event Action? Changed;

    /// <summary>Reads the file again if it has changed.</summary>
    public void Reload()
    {
        try
        {
            var version = System.IO.File.GetLastWriteTimeUtc(File);
            if (version == loadedVersion) return;
            Settings = PadSettings.Read(System.IO.File.ReadAllText(File));
            loadedVersion = version;
            Problem = null;
        }
        catch (SettingsException error)
        {
            Problem = error.Message;
            loadedVersion = default;
        }
        catch (Exception error) when (IsFileError(error))
        {
            Problem = "The file can’t be opened.";
            loadedVersion = default;
        }
        Changed?.Invoke();
    }

    /// <summary>
    /// Changes the settings and saves them. Never overwrites a file that has a mistake in it.
    /// Returns what went wrong, or null if it worked.
    /// </summary>
    public string? Update(Func<PadSettings, PadSettings> change)
    {
        Reload();
        if (Problem != null) return "Fix the settings file first, so nothing in it gets lost.";
        var changed = change(Settings);
        try
        {
            Write(changed);
        }
        catch (Exception error) when (IsFileError(error))
        {
            return "The settings file can’t be saved.";
        }
        Settings = changed;
        Changed?.Invoke();
        return null;
    }

    public void Dispose() => watcher?.Dispose();

    private void Write(PadSettings settings)
    {
        // Write a copy first, so a crash halfway can't leave half a file.
        var draft = File + ".new";
        System.IO.File.WriteAllText(draft, settings.FileContents());
        System.IO.File.Move(draft, File, overwrite: true);
        loadedVersion = System.IO.File.GetLastWriteTimeUtc(File);
    }

    // Editors save in several steps, so wait until they're done.
    private void OnFileChanged(object sender, FileSystemEventArgs e) =>
        Task.Delay(200).ContinueWith(_ => dispatcher.BeginInvoke(Reload), TaskScheduler.Default);

    private static bool IsFileError(Exception error) => error is IOException or UnauthorizedAccessException;
}
