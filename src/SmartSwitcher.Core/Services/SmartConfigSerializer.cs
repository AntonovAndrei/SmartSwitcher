using System.Text.Json;
using System.Text.Json.Serialization;
using SmartSwitcher.Core.Models;

namespace SmartSwitcher.Core.Services;

/// <summary>
/// Unified .ssconfig JSON profile serializer for exporting and importing all SmartSwitcher settings,
/// color palette/theme choices, hotkeys, and word/application exception lists.
/// </summary>
public static class SmartConfigSerializer
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    private static readonly HashSet<string> ValidPalettes = new(StringComparer.OrdinalIgnoreCase)
    {
        "marigold", "emerald", "seaglass", "riviera", "botanical", "amethyst", "ember", "bauhaus"
    };

    private static readonly HashSet<string> ValidHotkeys = new(StringComparer.OrdinalIgnoreCase)
    {
        "Alt+Pause", "Ctrl+Shift+U", "Win+Alt+C"
    };

    public sealed record SmartConfigDocument
    {
        public string App { get; init; } = "SmartSwitcher";
        public int SchemaVersion { get; init; } = 1;
        public AppearanceSection? Appearance { get; init; }
        public SwitchingSection? Switching { get; init; }
        public SystemSection? System { get; init; }
        public ExceptionsSection? Exceptions { get; init; }
    }

    public sealed record AppearanceSection
    {
        public string? Palette { get; init; }
        public string? Theme { get; init; }
        public bool? CaretBadge { get; init; }
        public bool? SoundEnabled { get; init; }
        public string? SoundPreset { get; init; }
    }

    public sealed record SwitchingSection
    {
        public bool? AutoSwitch { get; init; }
        public bool? LiveMidWordSwitch { get; init; }
        public bool? TyposAndCaps { get; init; }
        public bool? AutoFixCapsLock { get; init; }
        public bool? YoFicator { get; init; }
        public bool? SingleShift { get; init; }
        public bool? DoubleShiftUndo { get; init; }
        public bool? PauseHotkey { get; init; }
        public bool? BreakSelection { get; init; }
        public bool? SelectionCase { get; init; }
        public string? SelectionCaseHotkey { get; init; }
    }

    public sealed record SystemSection
    {
        public bool? ExcludePasswords { get; init; }
        public bool? AutoSwitchPasswordsToEn { get; init; }
        public bool? ExcludeGames { get; init; }
        public bool? Autostart { get; init; }
        public bool? StartMinimized { get; init; }
    }

    public sealed record ExceptionsSection
    {
        public List<string>? Words { get; init; }
        public List<string>? LearnedWords { get; init; }
        public List<string>? Apps { get; init; }
    }

    public static string ExportJson(AppSettings settings)
    {
        var doc = new SmartConfigDocument
        {
            App = "SmartSwitcher",
            SchemaVersion = 1,
            Appearance = new AppearanceSection
            {
                Palette = ValidPalettes.Contains(settings.PaletteId) ? settings.PaletteId.ToLowerInvariant() : "marigold",
                Theme = settings.DarkMode ? "dark" : "light",
                CaretBadge = settings.CaretBadgeEnabled,
                SoundEnabled = settings.SoundEnabled,
                SoundPreset = settings.SoundPreset.ToString()
            },
            Switching = new SwitchingSection
            {
                AutoSwitch = settings.AutoSwitchEnabled,
                LiveMidWordSwitch = settings.LiveMidWordSwitchEnabled,
                TyposAndCaps = settings.SmartTricksEnabled && settings.TypoCorrectionEnabled,
                AutoFixCapsLock = settings.AutoFixCapsLockEnabled,
                YoFicator = settings.YoFicatorEnabled,
                SingleShift = settings.SingleShiftEnabled,
                DoubleShiftUndo = settings.DoubleShiftEnabled,
                PauseHotkey = settings.BothShiftsPauseEnabled,
                BreakSelection = settings.PauseBreakEnabled,
                SelectionCase = settings.SelectionCaseEnabled,
                SelectionCaseHotkey = ValidHotkeys.Contains(settings.SelectionCaseHotkey) ? settings.SelectionCaseHotkey : "Alt+Pause"
            },
            System = new SystemSection
            {
                ExcludePasswords = settings.PasswordProtectionEnabled,
                AutoSwitchPasswordsToEn = settings.AutoSwitchPasswordsToEn,
                ExcludeGames = settings.AutoExcludeGamesAndIdes,
                Autostart = settings.AutoStartWithWindows,
                StartMinimized = settings.StartMinimizedToTray
            },
            Exceptions = new ExceptionsSection
            {
                Words = settings.ExceptionWords.Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(x => x, StringComparer.OrdinalIgnoreCase).ToList(),
                LearnedWords = settings.LearnedExceptionWords.Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(x => x, StringComparer.OrdinalIgnoreCase).ToList(),
                Apps = settings.ExceptionApps.Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(x => x, StringComparer.OrdinalIgnoreCase).ToList()
            }
        };

        return JsonSerializer.Serialize(doc, JsonOptions);
    }

    public static bool TryImportJson(string json, AppSettings baseSettings, out AppSettings result, out string? error)
    {
        result = baseSettings;
        error = null;

        if (string.IsNullOrWhiteSpace(json))
        {
            error = "Файл конфигурации пуст.";
            return false;
        }

        try
        {
            var doc = JsonSerializer.Deserialize<SmartConfigDocument>(json, JsonOptions);
            if (doc is null || (doc.Appearance is null && doc.Switching is null && doc.System is null && doc.Exceptions is null))
            {
                error = "Формат файла не соответствует профилю .ssconfig.";
                return false;
            }

            var updated = baseSettings;

            if (doc.Appearance is { } a)
            {
                if (!string.IsNullOrWhiteSpace(a.Palette) && ValidPalettes.Contains(a.Palette))
                    updated = updated with { PaletteId = a.Palette.ToLowerInvariant() };

                if (!string.IsNullOrWhiteSpace(a.Theme))
                    updated = updated with { DarkMode = string.Equals(a.Theme, "dark", StringComparison.OrdinalIgnoreCase) };

                if (a.CaretBadge.HasValue)
                    updated = updated with { CaretBadgeEnabled = a.CaretBadge.Value };

                if (a.SoundEnabled.HasValue)
                    updated = updated with { SoundEnabled = a.SoundEnabled.Value };

                if (!string.IsNullOrWhiteSpace(a.SoundPreset) &&
                    Enum.TryParse<SoundPreset>(a.SoundPreset, ignoreCase: true, out var parsedPreset))
                {
                    updated = updated with { SoundPreset = parsedPreset };
                }
            }

            if (doc.Switching is { } sw)
            {
                updated = updated with
                {
                    AutoSwitchEnabled = sw.AutoSwitch ?? updated.AutoSwitchEnabled,
                    LiveMidWordSwitchEnabled = sw.LiveMidWordSwitch ?? updated.LiveMidWordSwitchEnabled,
                    SmartTricksEnabled = sw.TyposAndCaps ?? updated.SmartTricksEnabled,
                    TypoCorrectionEnabled = sw.TyposAndCaps ?? updated.TypoCorrectionEnabled,
                    AutoFixCapsLockEnabled = sw.AutoFixCapsLock ?? updated.AutoFixCapsLockEnabled,
                    YoFicatorEnabled = sw.YoFicator ?? updated.YoFicatorEnabled,
                    SingleShiftEnabled = sw.SingleShift ?? updated.SingleShiftEnabled,
                    DoubleShiftEnabled = sw.DoubleShiftUndo ?? updated.DoubleShiftEnabled,
                    BothShiftsPauseEnabled = sw.PauseHotkey ?? updated.BothShiftsPauseEnabled,
                    PauseBreakEnabled = sw.BreakSelection ?? updated.PauseBreakEnabled,
                    SelectionCaseEnabled = sw.SelectionCase ?? updated.SelectionCaseEnabled,
                    SelectionCaseHotkey = !string.IsNullOrWhiteSpace(sw.SelectionCaseHotkey) && ValidHotkeys.Contains(sw.SelectionCaseHotkey)
                        ? ValidHotkeys.First(h => string.Equals(h, sw.SelectionCaseHotkey, StringComparison.OrdinalIgnoreCase))
                        : updated.SelectionCaseHotkey
                };
            }

            if (doc.System is { } sys)
            {
                updated = updated with
                {
                    PasswordProtectionEnabled = sys.ExcludePasswords ?? updated.PasswordProtectionEnabled,
                    AutoSwitchPasswordsToEn = sys.AutoSwitchPasswordsToEn ?? updated.AutoSwitchPasswordsToEn,
                    AutoExcludeGamesAndIdes = sys.ExcludeGames ?? updated.AutoExcludeGamesAndIdes,
                    AutoStartWithWindows = sys.Autostart ?? updated.AutoStartWithWindows,
                    StartMinimizedToTray = sys.StartMinimized ?? updated.StartMinimizedToTray
                };
            }

            if (doc.Exceptions is { } ex)
            {
                if (ex.Words is not null)
                {
                    updated = updated with
                    {
                        ExceptionWords = ex.Words
                            .Select(w => w.Trim().ToLowerInvariant())
                            .Where(w => !string.IsNullOrEmpty(w))
                            .Distinct(StringComparer.OrdinalIgnoreCase)
                            .OrderBy(w => w, StringComparer.OrdinalIgnoreCase)
                            .ToList()
                    };
                }

                if (ex.LearnedWords is not null)
                {
                    updated = updated with
                    {
                        LearnedExceptionWords = ex.LearnedWords
                            .Select(w => w.Trim().ToLowerInvariant())
                            .Where(w => !string.IsNullOrEmpty(w))
                            .Distinct(StringComparer.OrdinalIgnoreCase)
                            .OrderBy(w => w, StringComparer.OrdinalIgnoreCase)
                            .ToList()
                    };
                }

                if (ex.Apps is not null)
                {
                    updated = updated with
                    {
                        ExceptionApps = ex.Apps
                            .Select(p => p.Trim().Replace(".exe", "", StringComparison.OrdinalIgnoreCase))
                            .Where(p => !string.IsNullOrEmpty(p))
                            .Distinct(StringComparer.OrdinalIgnoreCase)
                            .OrderBy(p => p, StringComparer.OrdinalIgnoreCase)
                            .ToList()
                    };
                }
            }

            result = updated;
            return true;
        }
        catch (Exception ex)
        {
            error = $"Ошибка чтения .ssconfig: {ex.Message}";
            return false;
        }
    }
}
