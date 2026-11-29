namespace SmartSwitcher.Core.Models;

public sealed record AppSettings
{
    public int SchemaVersion { get; init; } = 4;

    public bool AutoSwitchEnabled { get; init; } = true;
    public bool LiveMidWordSwitchEnabled { get; init; } = true;
    public bool TypoCorrectionEnabled { get; init; } = true;
    public bool SmartTricksEnabled { get; init; } = true;
    public bool YoFicatorEnabled { get; init; } = true;
    public bool CaretBadgeEnabled { get; init; } = true;
    public bool AutoFixCapsLockEnabled { get; init; } = true;
    public bool SelectionCaseEnabled { get; init; } = true;
    public string SelectionCaseHotkey { get; init; } = "Alt+Pause";

    public string PaletteId { get; init; } = "marigold";
    public bool SoundEnabled { get; init; } = true;
    public SoundPreset SoundPreset { get; init; } = SoundPreset.SoftClick;

    public bool PasswordProtectionEnabled { get; init; } = true;
    public bool AutoSwitchPasswordsToEn { get; init; } = true;
    public bool AutoExcludeGamesAndIdes { get; init; } = true;
    public bool AutoStartWithWindows { get; init; } = false;
    public bool StartMinimizedToTray { get; init; } = false;
    public bool DarkMode { get; init; } = false;

    // SmartSwitcher Shift hotkeys
    public bool SingleShiftEnabled { get; init; } = true;
    public bool DoubleShiftEnabled { get; init; } = true;
    public bool BothShiftsPauseEnabled { get; init; } = true;
    public bool PauseBreakEnabled { get; init; } = true;

    // Timing thresholds (ms)
    public int DoubleShiftMaxIntervalMs { get; init; } = 360;
    public int SingleShiftMaxHoldMs { get; init; } = 280;

    // 1 allows single-letter Russian words like 'b' -> 'и', 'B' -> 'И'
    public int MinAutoSwitchWordLength { get; init; } = 1;

    // User-defined exception words (never auto-switched)
    public List<string> ExceptionWords { get; init; } = new()
    {
        "ok", "lol", "kek", "omg", "wtf", "afk", "gg", "wp", "ez", "idk",
        "api", "sdk", "cli", "gui", "sql", "xml", "json", "yaml", "html", "css",
        "http", "https", "ssh", "ftp", "vpn", "dns", "tcp", "udp", "git", "npm",
        "dotnet", "nuget", "blazor", "mudblazor", "photino", "fluxor", "docker", "linux", "windows"
    };

    // Words auto-learned via Backspace / DoubleShift Undo
    public List<string> LearnedExceptionWords { get; init; } = new();

    // Processes where auto-switch is disabled
    public List<string> ExceptionApps { get; init; } = new()
    {
        "devenv",
        "code",
        "rider64",
        "idea64",
        "pycharm64",
        "webstorm64",
        "clion64",
        "goland64",
        "windowsterminal",
        "cmd",
        "powershell",
        "pwsh",
        "wt",
        "mintty",
        "bash",
        "wsl",
        "photoshop",
        "illustrator",
        "blender",
        "unity",
        "unrealeditor",
        "cs2",
        "dota2",
        "valorant",
        "minecraft",
        "javaw"
    };

    // Apps explicitly permitted even if detected as fullscreen or in \Games\
    public List<string> AllowedOverrideApps { get; init; } = new();
}
