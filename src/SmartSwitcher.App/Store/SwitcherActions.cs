using SmartSwitcher.Core.Models;

namespace SmartSwitcher.App.Store;

public sealed record LoadSettingsAction(AppSettings Settings, bool IsPaused);
public sealed record UpdateSettingsAction(AppSettings Settings);
public sealed record TogglePauseAction();
public sealed record SetPausedAction(bool IsPaused);
public sealed record RecordSwitchEventAction(SwitchEvent Event);
public sealed record UpdateContextAction(KeyboardLayout Layout, string ProcessName, bool IsExcluded = false, string ExclusionReason = "");
public sealed record AddExceptionWordAction(string Word);
public sealed record RemoveExceptionWordAction(string Word);
public sealed record AddLearnedWordAction(string Word);
public sealed record RemoveLearnedWordAction(string Word);
public sealed record ClearLearnedWordsAction();
public sealed record AddExceptionAppAction(string AppName);
public sealed record RemoveExceptionAppAction(string AppName);
public sealed record ToggleAllowedOverrideAppAction(string AppName);
public sealed record ClearHistoryAction();
public sealed record PlayTestSoundAction(SwitchActionType ActionType);
public sealed record SwitchLayoutManualAction();
public sealed record SetLayoutDirectAction(KeyboardLayout TargetLayout);
