using SmartSwitcher.Core.Models;
using Fluxor;

namespace SmartSwitcher.App.Store;

[FeatureState]
public sealed record SwitcherState
{
    public AppSettings Settings { get; init; } = new();
    public bool IsPaused { get; init; }
    public KeyboardLayout CurrentLayout { get; init; } = KeyboardLayout.English;
    public string ActiveProcess { get; init; } = string.Empty;
    public bool IsExcludedActiveApp { get; init; }
    public string ActiveAppExclusionReason { get; init; } = string.Empty;
    public IReadOnlyList<SwitchEvent> RecentEvents { get; init; } = Array.Empty<SwitchEvent>();

    public int TotalAutoSwitches { get; init; }
    public int TotalManualSwitches { get; init; }
    public int TotalTypoFixes { get; init; }
    public int TotalTricksFixes { get; init; }
    public int TotalYoFixes { get; init; }
    public int TotalPasswordFixes { get; init; }
    public int TotalUndos { get; init; }
    public double TotalSecondsSaved { get; init; }

    public int TotalFixes =>
        TotalAutoSwitches + TotalManualSwitches + TotalTypoFixes +
        TotalTricksFixes + TotalYoFixes + TotalPasswordFixes;
}
