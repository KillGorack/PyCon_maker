using System.Text.Json;

namespace IconLibrary.Core;

/// <summary>Remembered settings, saved as JSON in the user's app-data folder (IconLibrary/settings.json).</summary>
public sealed class Settings
{
    public string LibraryPath { get; set; } = "";
    public string Color { get; set; } = "";            // "" = default (currentColor)
    public double StrokeWidth { get; set; } = 2;
    public double Size { get; set; } = 24;
    public bool NonScaling { get; set; }
    public bool Dark { get; set; } = true;

    static string File => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "IconLibrary", "settings.json");

    public static Settings Load()
    {
        try { return JsonSerializer.Deserialize<Settings>(System.IO.File.ReadAllText(File)) ?? new(); }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException) { return new(); }
    }

    public void Save()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(File)!);
        System.IO.File.WriteAllText(File, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
    }

    public void ResetCustomizer()
    {
        var d = new Settings();
        (Color, StrokeWidth, Size, NonScaling) = (d.Color, d.StrokeWidth, d.Size, d.NonScaling);
    }
}
