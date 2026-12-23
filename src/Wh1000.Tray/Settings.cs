using System.IO;
using System.Text.Json;

namespace Wh1000.Tray;

sealed class Settings
{
    static readonly string FilePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Wh1000Tray", "settings.json");

    public int AmbientLevel { get; set; } = 20;
    public bool FocusOnVoice { get; set; }

    public static Settings Load()
    {
        try
        {
            var settings = JsonSerializer.Deserialize<Settings>(File.ReadAllText(FilePath)) ?? new();
            settings.AmbientLevel = Math.Clamp(settings.AmbientLevel, 1, 20);
            return settings;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException) { return new(); }
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(this));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } // Bez zapisu działa dalej.
    }
}
