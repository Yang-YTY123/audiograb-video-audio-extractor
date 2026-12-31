using System.Text.Json;

namespace AudioGrab.Core;

public sealed class AppSettings
{
    public const int MinConcurrency = 1;
    public const int MaxConcurrency = 8;
    public const int DefaultConcurrency = 3;

    public string OutputDirectory { get; set; } = "";
    public int Concurrency { get; set; } = DefaultConcurrency;
    public bool PreTrimOnDrop { get; set; }

    /// <summary>
    /// Persisted interface language ("zh-Hans" or "en"). Empty means no choice has ever been
    /// stored, so the next startup performs the one-time Windows display-language detection.
    /// </summary>
    public string Language { get; set; } = "";

    public static string SettingsDirectory
    {
        get
        {
            string? overridden = Environment.GetEnvironmentVariable("AUDIOGRAB_SETTINGS_DIR");
            if (!string.IsNullOrWhiteSpace(overridden))
            {
                return Path.GetFullPath(overridden);
            }

            return Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "AudioGrab");
        }
    }

    public static string SettingsFilePath => Path.Combine(SettingsDirectory, "settings.json");

    public static AppSettings Load()
    {
        try
        {
            string path = SettingsFilePath;
            if (File.Exists(path))
            {
                string json = File.ReadAllText(path);
                var loaded = JsonSerializer.Deserialize<AppSettings>(json);
                if (loaded is not null)
                {
                    loaded.Normalize();
                    return loaded;
                }
            }
        }
        catch
        {
            // A damaged settings file must never prevent the app from starting.
        }

        return new AppSettings();
    }

    public void Normalize()
    {
        OutputDirectory = (OutputDirectory ?? "").Trim().Trim('"').Trim();
        Concurrency = Math.Clamp(Concurrency, MinConcurrency, MaxConcurrency);
        Language = (Language ?? "").Trim();
    }

    public bool Save()
    {
        try
        {
            Normalize();
            Directory.CreateDirectory(SettingsDirectory);
            string json = JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true });
            string path = SettingsFilePath;
            string temp = path + ".tmp";
            File.WriteAllText(temp, json);
            File.Move(temp, path, true);
            return true;
        }
        catch
        {
            // Settings persistence is best effort; callers can still report the failure.
            return false;
        }
    }
}
