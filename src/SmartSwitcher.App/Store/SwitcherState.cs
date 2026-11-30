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
}
