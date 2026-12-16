using System.Text.Json;
using System.Text.Json.Serialization;

namespace Mean;

public sealed class AppSettings
{
    public string MainShortcut { get; set; } = "Shift+Alt+T";
    public string Provider { get; set; } = "google";
    public string NativeLang { get; set; } = "ru";
    public string SecondLang { get; set; } = "en";
    public int DebounceMs { get; set; } = 300;
    public bool Autostart { get; set; }

    public ProviderType ProviderType => TextUtil.ParseProvider(Provider);

    public AppSettings Clone() => new()
    {
        MainShortcut = MainShortcut,
        Provider = Provider,
        NativeLang = NativeLang,
        SecondLang = SecondLang,
        DebounceMs = DebounceMs,
        Autostart = Autostart,
    };

    public AppSettings Sanitized()
    {
        var debounce = DebounceMs;
        return new AppSettings
        {
            MainShortcut = string.IsNullOrWhiteSpace(MainShortcut) ? "Shift+Alt+T" : MainShortcut.Trim(),
            Provider = string.Equals(Provider?.Trim(), "bing", StringComparison.OrdinalIgnoreCase) ? "bing" : "google",
            NativeLang = string.IsNullOrWhiteSpace(NativeLang) ? "ru" : NativeLang,
            SecondLang = string.IsNullOrWhiteSpace(SecondLang) ? "en" : SecondLang,
            DebounceMs = Math.Clamp(debounce, 150, 800),
            Autostart = Autostart,
        };
    }
}

[JsonSourceGenerationOptions(WriteIndented = true, PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(AppSettings))]
internal sealed partial class SettingsJsonContext : JsonSerializerContext
{
}

public static class SettingsStore
{
    private static readonly string DirectoryPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "mean");

    private static readonly string FilePath = Path.Combine(DirectoryPath, "settings.json");

    public static AppSettings Load()
    {
        try
        {
            if (!File.Exists(FilePath))
            {
                return new AppSettings();
            }

            var json = File.ReadAllText(FilePath);
            var loaded = JsonSerializer.Deserialize(json, SettingsJsonContext.Default.AppSettings);
            return (loaded ?? new AppSettings()).Sanitized();
        }
        catch (Exception error)
        {
            Console.Error.WriteLine($"Не удалось загрузить настройки: {error.Message}");
            return new AppSettings();
        }
    }

    public static void Save(AppSettings settings)
    {
        Directory.CreateDirectory(DirectoryPath);
        var json = JsonSerializer.Serialize(settings.Sanitized(), SettingsJsonContext.Default.AppSettings);
        File.WriteAllText(FilePath, json);
    }
}

public static class ShortcutFormat
{
    public static readonly bool IsMac = OperatingSystem.IsMacOS();

    public static string Format(string value)
    {
        return string.Join(" + ", value.Replace("CommandOrControl", IsMac ? "Cmd" : "Ctrl").Split('+'));
    }
}
