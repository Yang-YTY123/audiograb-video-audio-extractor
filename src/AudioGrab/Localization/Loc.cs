using System.Globalization;
using System.Text.Json;
using AudioGrab.Core;

namespace AudioGrab.Localization;

/// <summary>
/// Central language service. Every visible app string is looked up here by key; a missing
/// key falls back to the other catalog and finally to the key itself, never to blank output.
/// </summary>
public static class Loc
{
    public const string Chinese = "zh-Hans";
    public const string English = "en";

    private const string ResourcePrefix = "AudioGrab.Localization.Strings.";
    private static readonly object Sync = new();
    private static readonly Dictionary<string, string> ChineseCatalog = LoadCatalog(Chinese);
    private static readonly Dictionary<string, string> EnglishCatalog = LoadCatalog(English);
    private static Dictionary<string, string> _active = EnglishCatalog;
    private static Dictionary<string, string> _fallback = ChineseCatalog;
    private static string _language = English;

    static Loc()
    {
        _language = DetectSystemLanguage();
        ApplyCore(_language);
    }

    public static event EventHandler? LanguageChanged;

    public static string Language
    {
        get
        {
            lock (Sync)
            {
                return _language;
            }
        }
    }

    /// <summary>
    /// Detects the Windows display language. Any Chinese variant (Simplified, Traditional,
    /// zh-Hans, zh-Hant, zh-CN, zh-TW, zh-HK, zh-MO and similar) maps to Chinese; everything
    /// else maps to English.
    /// </summary>
    public static string DetectFromCulture(CultureInfo? culture)
    {
        CultureInfo effective = culture ?? CultureInfo.CurrentUICulture;
        if (string.Equals(effective.TwoLetterISOLanguageName, "zh", StringComparison.OrdinalIgnoreCase) ||
            effective.Name.StartsWith("zh", StringComparison.OrdinalIgnoreCase))
        {
            return Chinese;
        }

        return English;
    }

    public static string DetectSystemLanguage() => DetectFromCulture(CultureInfo.CurrentUICulture);

    public static bool TryNormalizeLanguage(string? value, out string language)
    {
        string trimmed = (value ?? string.Empty).Trim();
        if (trimmed.StartsWith("zh", StringComparison.OrdinalIgnoreCase))
        {
            language = Chinese;
            return true;
        }

        if (trimmed.Equals(English, StringComparison.OrdinalIgnoreCase) ||
            trimmed.StartsWith("en-", StringComparison.OrdinalIgnoreCase) ||
            trimmed.Equals("en", StringComparison.OrdinalIgnoreCase))
        {
            language = English;
            return true;
        }

        language = string.Empty;
        return false;
    }

    /// <summary>
    /// Applies the persisted language. Only when no valid persisted choice exists does it
    /// detect the Windows display language, and that first determination is saved immediately
    /// so later launches keep it untouched even if the user never clicks the switch button.
    /// </summary>
    public static void Initialize(AppSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);

        bool needsSave = false;
        string language;
        if (TryNormalizeLanguage(settings.Language, out string stored))
        {
            language = stored;
            if (!string.Equals(settings.Language, stored, StringComparison.Ordinal))
            {
                settings.Language = stored;
                needsSave = true;
            }
        }
        else
        {
            language = DetectSystemLanguage();
            settings.Language = language;
            needsSave = true;
        }

        lock (Sync)
        {
            ApplyCore(language);
        }

        if (needsSave)
        {
            settings.Save();
        }
    }

    /// <summary>
    /// Switches the active language and optionally persists it through the supplied settings.
    /// Returns false only for an invalid language code or a persistence failure; the in-memory
    /// language still changes so the UI remains responsive even if the disk is read-only.
    /// </summary>
    public static bool SetLanguage(string language, AppSettings? settings = null)
    {
        if (!TryNormalizeLanguage(language, out string canonical))
        {
            return false;
        }

        bool changed;
        lock (Sync)
        {
            changed = !string.Equals(_language, canonical, StringComparison.Ordinal);
            ApplyCore(canonical);
        }

        bool saved = true;
        if (settings is not null)
        {
            settings.Language = canonical;
            saved = settings.Save();
        }

        if (changed)
        {
            LanguageChanged?.Invoke(null, EventArgs.Empty);
        }

        return saved;
    }

    public static string Toggle(AppSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        string next = Language == Chinese ? English : Chinese;
        return SetLanguage(next, settings) ? next : string.Empty;
    }

    public static string T(string key, params object?[]? args)
    {
        if (string.IsNullOrWhiteSpace(key))
        {
            return string.Empty;
        }

        Dictionary<string, string> active;
        Dictionary<string, string> fallback;
        lock (Sync)
        {
            active = _active;
            fallback = _fallback;
        }

        if (!active.TryGetValue(key, out string? template) &&
            !fallback.TryGetValue(key, out template))
        {
            // A missing key must stay visible and non-blank rather than crash or disappear.
            return key;
        }

        if (args is null || args.Length == 0)
        {
            return template;
        }

        try
        {
            var resolved = new object?[args.Length];
            for (int i = 0; i < args.Length; i++)
            {
                resolved[i] = args[i] is LocalizedText text ? text.Resolve() : args[i];
            }

            return string.Format(CultureInfo.InvariantCulture, template, resolved);
        }
        catch (FormatException)
        {
            return template;
        }
    }

    public static LocalizedText Message(string key, params object?[] args) => new(key, args);

    private static void ApplyCore(string language)
    {
        _language = language;
        if (language == Chinese)
        {
            _active = ChineseCatalog;
            _fallback = EnglishCatalog;
        }
        else
        {
            _active = EnglishCatalog;
            _fallback = ChineseCatalog;
        }
    }

    private static Dictionary<string, string> LoadCatalog(string language)
    {
        try
        {
            using Stream? stream = typeof(Loc).Assembly.GetManifestResourceStream(ResourcePrefix + language + ".json");
            if (stream is null)
            {
                return new Dictionary<string, string>(StringComparer.Ordinal);
            }

            Dictionary<string, string>? loaded = JsonSerializer.Deserialize<Dictionary<string, string>>(stream);
            return loaded is null
                ? new Dictionary<string, string>(StringComparer.Ordinal)
                : new Dictionary<string, string>(loaded, StringComparer.Ordinal);
        }
        catch
        {
            // Embedded resources are compiled-in; a damaged catalog should still never crash the app.
            return new Dictionary<string, string>(StringComparer.Ordinal);
        }
    }
}
