using System.Globalization;
using System.IO;
using System.Text.Json;

namespace Novelsoul;

/// <summary>
/// Application-wide interface language. The choice is stored in its own settings file, never in a
/// book, so switching language cannot touch the manuscript. Missing keys fall back to Chinese and
/// are recorded so tests can fail loudly instead of showing a raw key.
/// </summary>
public static class Localization
{
    public const string DefaultLanguage = "zh-CN";

    public static readonly IReadOnlyList<string> Languages = new[] { "zh-CN", "ja-JP", "en-US" };

    private static readonly Dictionary<string, string> SelfNames = new(StringComparer.Ordinal)
    {
        ["zh-CN"] = "简体中文",
        ["ja-JP"] = "日本語",
        ["en-US"] = "English"
    };

    public static string DisplayName(string code) => SelfNames.TryGetValue(code, out var name) ? name : code;

    public static bool IsSupported(string? code) => code != null && SelfNames.ContainsKey(code);

    public static string Current { get; private set; } = DefaultLanguage;

    public static event Action? Changed;

    private static readonly HashSet<string> missingKeys = new(StringComparer.Ordinal);
    public static IReadOnlyCollection<string> MissingKeys => missingKeys;
    public static void ClearMissingKeys() => missingKeys.Clear();

    /// <summary>Non-null when the settings file was unreadable and Chinese was used instead.</summary>
    public static string? LoadWarning { get; private set; }

    private static bool loaded;
    private static string settingsPath = DefaultSettingsPath();

    public static string DefaultSettingsPath() => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Novelsoul", "settings.json");

    public static string SettingsPath
    {
        get => settingsPath;
        set { settingsPath = value; loaded = false; }
    }

    public static void ResetForTests(string? path = null)
    {
        Current = DefaultLanguage;
        missingKeys.Clear();
        LoadWarning = null;
        loaded = false;
        if (path != null) settingsPath = path;
    }

    public static void EnsureLoaded()
    {
        if (loaded) return;
        loaded = true;
        LoadWarning = null;
        try
        {
            if (!File.Exists(settingsPath)) { Current = DefaultLanguage; return; }
            using var document = JsonDocument.Parse(File.ReadAllText(settingsPath));
            string? code = document.RootElement.ValueKind == JsonValueKind.Object &&
                document.RootElement.TryGetProperty("language", out var element) &&
                element.ValueKind == JsonValueKind.String
                ? element.GetString()
                : null;
            if (IsSupported(code)) { Current = code!; return; }
            Current = DefaultLanguage;
            LoadWarning = "invalid-language";
        }
        catch (Exception ex)
        {
            Current = DefaultLanguage;
            LoadWarning = ex.Message;
        }
    }

    /// <summary>
    /// Applies a language, then persists it. The language still changes when the settings file
    /// cannot be written; the returned message lets the caller warn the author.
    /// </summary>
    public static string? Set(string code)
    {
        EnsureLoaded();
        if (!IsSupported(code)) return "unsupported-language";
        Current = code;
        string? error = null;
        try { Save(); }
        catch (Exception ex) { error = ex.Message; }
        Changed?.Invoke();
        return error;
    }

    private static void Save()
    {
        string? directory = Path.GetDirectoryName(settingsPath);
        if (string.IsNullOrEmpty(directory)) throw new IOException("settings path has no directory");
        Directory.CreateDirectory(directory);
        string temporary = settingsPath + ".tmp";
        File.WriteAllText(temporary, JsonSerializer.Serialize(new SettingsFile { Language = Current }));
        File.Move(temporary, settingsPath, true);
    }

    private sealed class SettingsFile
    {
        public string Language { get; set; } = DefaultLanguage;
    }

    public static string T(string key, params object?[] arguments)
    {
        if (!Strings.TryGet(key, out var entry))
        {
            missingKeys.Add("key:" + key);
            return key;
        }
        string? text = entry.For(Current);
        if (text == null)
        {
            missingKeys.Add(Current + ":" + key);
            text = entry.Zh;
        }
        return arguments.Length == 0
            ? text
            : string.Format(CultureInfo.InvariantCulture, text, arguments);
    }

    /// <summary>Chinese source text for a key, used by tests and by the static UI capture.</summary>
    public static string? Source(string key) => Strings.TryGet(key, out var entry) ? entry.Zh : null;

    public sealed record CatalogItem(string Key, string Zh, string Ja, string En);

    /// <summary>Read-only view of every interface string, for coverage and placeholder checks.</summary>
    public static IReadOnlyList<CatalogItem> Catalog { get; } =
        Strings.All.Select(entry => new CatalogItem(entry.Key, entry.Zh, entry.Ja, entry.En)).ToList();

    private static readonly Dictionary<string, string> AllTexts = new(StringComparer.Ordinal);

    internal static bool TryKeyForChinese(string text, out string key)
    {
        if (Strings.KeyForChinese.TryGetValue(text, out var entry)) { key = entry.Key; return true; }
        if (AllTexts.Count == 0)
        {
            foreach (var candidate in Strings.All)
                foreach (string? value in new[] { candidate.Zh, candidate.Ja, candidate.En })
                    if (!string.IsNullOrEmpty(value)) AllTexts.TryAdd(value, candidate.Key);
        }
        if (AllTexts.TryGetValue(text, out string? found)) { key = found; return true; }
        key = "";
        return false;
    }
}
