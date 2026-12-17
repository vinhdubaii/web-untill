using System.Text.Json;

namespace WebUntill;

public sealed class SettingsStore
{
    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };
    private readonly string _path;

    public SettingsStore(string path) => _path = path;

    public Settings Load()
    {
        if (!File.Exists(_path)) return Settings.CreateDefault();
        try
        {
            var settings = JsonSerializer.Deserialize<Settings>(File.ReadAllText(_path), Options)
                           ?? Settings.CreateDefault();
            settings.Apps ??= new();
            settings.WallpaperFolders ??= new();
            return settings;
        }
        catch (JsonException)
        {
            // Keep the broken file so the user can recover their web list by hand.
            File.Copy(_path, _path + ".bad", overwrite: true);
            return Settings.CreateDefault();
        }
    }

    public void Save(Settings settings)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(_path))!);
        var temp = _path + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(settings, Options));
        File.Move(temp, _path, overwrite: true);
    }
}
