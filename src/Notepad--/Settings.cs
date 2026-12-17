using System.IO;
using System.Text.Json;

namespace NotepadMM;

/// <summary>What the program remembers between two runs: %APPDATA%\Notepad--\settings.json.</summary>
internal sealed class Settings
{
    public double FontSize { get; set; } = 13.5;
    public bool WordWrap { get; set; }
    public bool ShowWhitespace { get; set; }
    public bool ShowEndOfLine { get; set; }
    public bool LineNumbers { get; set; } = true;
    public double Width { get; set; } = 1100;
    public double Height { get; set; } = 720;
    public bool Maximized { get; set; }
    public List<string> Recent { get; set; } = [];
    public List<string> Session { get; set; } = [];

    private static string FileName =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Notepad--", "settings.json");

    public static Settings Load()
    {
        try
        {
            return File.Exists(FileName) ? JsonSerializer.Deserialize<Settings>(File.ReadAllText(FileName)) ?? new Settings() : new Settings();
        }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException)
        {
            return new Settings();
        }
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FileName)!);
            File.WriteAllText(FileName, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // Not being able to remember the settings must not stop the program from closing.
        }
    }

    public void AddRecent(string path)
    {
        Recent.RemoveAll(p => string.Equals(p, path, StringComparison.OrdinalIgnoreCase));
        Recent.Insert(0, path);
        if (Recent.Count > 10) Recent.RemoveRange(10, Recent.Count - 10);
    }
}
