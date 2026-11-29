using System.Text.Json;
using SmartSwitcher.Core.Models;

namespace SmartSwitcher.Core.Services;

public sealed class SettingsStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true
    };

    private readonly string _settingsPath;

    public SettingsStore(string? customPath = null)
    {
        if (!string.IsNullOrWhiteSpace(customPath))
        {
            _settingsPath = customPath;
        }
        else
        {
            var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            var dir = Path.Combine(appData, "SmartSwitcher");
            Directory.CreateDirectory(dir);
            _settingsPath = Path.Combine(dir, "settings.json");
        }
    }

    public string SettingsPath => _settingsPath;

    public AppSettings Load()
    {
        try
        {
            if (!File.Exists(_settingsPath))
            {
                var defaults = new AppSettings();
                Save(defaults);
                return defaults;
            }

            var json = File.ReadAllText(_settingsPath);
            using var doc = JsonDocument.Parse(json);
            int version = doc.RootElement.TryGetProperty("SchemaVersion", out var verProp) &&
                          verProp.ValueKind == JsonValueKind.Number
                ? verProp.GetInt32()
                : 0;

            var loaded = JsonSerializer.Deserialize<AppSettings>(json, JsonOptions);
            if (loaded is null)
                return new AppSettings();

            if (version < 4)
            {
                if (version < 3)
                {
                    loaded = loaded with
                    {
                        SchemaVersion = 4,
                        MinAutoSwitchWordLength = 1,
                        SmartTricksEnabled = true,
                        LiveMidWordSwitchEnabled = true,
                        AutoSwitchPasswordsToEn = true,
                        CaretBadgeEnabled = true,
                        AutoFixCapsLockEnabled = true,
                        SelectionCaseEnabled = true,
                        SelectionCaseHotkey = string.IsNullOrWhiteSpace(loaded.SelectionCaseHotkey) ? "Alt+Pause" : loaded.SelectionCaseHotkey,
                        PaletteId = string.IsNullOrWhiteSpace(loaded.PaletteId) ? "marigold" : loaded.PaletteId
                    };
                }
                else
                {
                    loaded = loaded with
                    {
                        SchemaVersion = 4,
                        SmartTricksEnabled = true,
                        LiveMidWordSwitchEnabled = true,
                        PaletteId = string.IsNullOrWhiteSpace(loaded.PaletteId) ? "marigold" : loaded.PaletteId
                    };
                }

                Save(loaded);
            }

            return loaded;
        }
        catch
        {
            return new AppSettings();
        }
    }

    public void Save(AppSettings settings)
    {
        try
        {
            var dir = Path.GetDirectoryName(_settingsPath);
            if (!string.IsNullOrEmpty(dir))
            {
                Directory.CreateDirectory(dir);
            }

            var json = JsonSerializer.Serialize(settings, JsonOptions);
            File.WriteAllText(_settingsPath, json);
        }
        catch
        {
            // Ignore IO errors when saving settings
        }
    }
}
