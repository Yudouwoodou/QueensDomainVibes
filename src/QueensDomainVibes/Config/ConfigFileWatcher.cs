namespace QueensDomainVibes.Config;

/// <summary>Loads the settings file, and loads it again whenever it has been saved.</summary>
public sealed class ConfigFileWatcher
{
    private readonly string _path;
    private readonly Action<string>? _log;
    private (DateTime Written, long Length)? _loadedVersion;
    private string? _lastProblem;

    public ConfigFileWatcher(string path, Action<string>? log = null)
    {
        _path = path;
        _log = log;
    }

    /// <summary>
    /// Returns new settings if the file changed and is valid, otherwise null: the caller keeps what it has.
    /// A missing file is created with the defaults the first time.
    /// </summary>
    public ModConfig? Poll()
    {
        try
        {
            var file = new FileInfo(_path);
            if (!file.Exists)
            {
                return _loadedVersion == null ? CreateDefault() : null;
            }

            (DateTime, long) version = (file.LastWriteTimeUtc, file.Length);
            if (version == _loadedVersion)
            {
                return null;
            }

            string json = File.ReadAllText(_path);
            _loadedVersion = version;
            ModConfig config = ModConfig.Parse(json);
            _lastProblem = null;
            _log?.Invoke($"Settings loaded from {_path}");
            return config;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or FormatException)
        {
            // A file that is still being saved can fail to open. It is tried again on the next call.
            if (ex.Message != _lastProblem)
            {
                _lastProblem = ex.Message;
                _log?.Invoke($"Settings file not used: {ex.Message}");
            }

            return null;
        }
    }

    private ModConfig CreateDefault()
    {
        File.WriteAllText(_path, ModConfig.Default.ToJson());
        var file = new FileInfo(_path);
        _loadedVersion = (file.LastWriteTimeUtc, file.Length);
        _log?.Invoke($"Settings file created: {_path}");
        return ModConfig.Default;
    }
}
