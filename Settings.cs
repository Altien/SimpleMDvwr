using System.IO;
using System.Text.Json;
using Microsoft.Win32;

namespace SimpleMDvwr;

// The only persisted state: theme preference and the association "don't ask again" flag.
// Stored as %LOCALAPPDATA%\SimpleMDvwr\settings.json.
internal sealed class Settings
{
    public string Theme { get; set; } = "auto";  // auto | light | dark
    public bool AssociationPromptDismissed { get; set; }

    private static string Dir => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SimpleMDvwr");
    private static string FilePath => Path.Combine(Dir, "settings.json");

    public static Settings Load()
    {
        try
        {
            if (File.Exists(FilePath))
                return JsonSerializer.Deserialize<Settings>(File.ReadAllText(FilePath)) ?? new Settings();
        }
        catch { /* corrupt/unreadable -> defaults */ }
        return new Settings();
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(Dir);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch { /* best effort */ }
    }

    // Resolved light/dark for rendering ("auto" -> current OS setting).
    public string Resolve() => Theme is "light" or "dark" ? Theme : OsTheme();

    // Cycle order for the toggle button: auto -> light -> dark -> auto.
    public string CycleNext() => Theme switch { "auto" => "light", "light" => "dark", _ => "auto" };

    private static string OsTheme()
    {
        try
        {
            var v = Registry.GetValue(
                @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize",
                "AppsUseLightTheme", 1);
            if (v is int i && i == 0) return "dark";
        }
        catch { /* default to light */ }
        return "light";
    }
}
