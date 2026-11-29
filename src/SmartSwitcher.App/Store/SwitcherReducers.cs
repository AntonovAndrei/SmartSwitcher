using SmartSwitcher.Core.Models;
using Fluxor;

namespace SmartSwitcher.App.Store;

public static class SwitcherReducers
{
    [ReducerMethod]
    public static SwitcherState ReduceLoadSettings(SwitcherState state, LoadSettingsAction action) =>
        state with { Settings = action.Settings, IsPaused = action.IsPaused };

    [ReducerMethod]
    public static SwitcherState ReduceUpdateSettings(SwitcherState state, UpdateSettingsAction action) =>
        state with { Settings = action.Settings };

    [ReducerMethod]
    public static SwitcherState ReduceTogglePause(SwitcherState state, TogglePauseAction _) =>
        state with { IsPaused = !state.IsPaused };

    [ReducerMethod]
    public static SwitcherState ReduceSetPaused(SwitcherState state, SetPausedAction action) =>
        state with { IsPaused = action.IsPaused };

    [ReducerMethod]
    public static SwitcherState ReduceUpdateContext(SwitcherState state, UpdateContextAction action) =>
        state with
        {
            CurrentLayout = action.Layout != KeyboardLayout.Unknown ? action.Layout : state.CurrentLayout,
            ActiveProcess = string.IsNullOrEmpty(action.ProcessName) ? state.ActiveProcess : action.ProcessName,
            IsExcludedActiveApp = action.IsExcluded,
            ActiveAppExclusionReason = action.ExclusionReason
        };

    [ReducerMethod]
    public static SwitcherState ReduceRecordEvent(SwitcherState state, RecordSwitchEventAction action)
    {
        var updatedList = new List<SwitchEvent>(Math.Min(state.RecentEvents.Count + 1, 100))
        {
            action.Event
        };
        updatedList.AddRange(state.RecentEvents.Take(99));

        return state with
        {
            RecentEvents = updatedList,
            TotalAutoSwitches = state.TotalAutoSwitches + (action.Event.ActionType == SwitchActionType.AutoSwitch ? 1 : 0),
            TotalManualSwitches = state.TotalManualSwitches + (action.Event.ActionType is SwitchActionType.ManualSwitch or SwitchActionType.SelectionConvert ? 1 : 0),
            TotalTypoFixes = state.TotalTypoFixes + (action.Event.ActionType == SwitchActionType.TypoFix ? 1 : 0),
            TotalTricksFixes = state.TotalTricksFixes + (action.Event.ActionType == SwitchActionType.SmartTrick ? 1 : 0),
            TotalYoFixes = state.TotalYoFixes + (action.Event.ActionType == SwitchActionType.YoFix ? 1 : 0),
            TotalPasswordFixes = state.TotalPasswordFixes + (action.Event.ActionType == SwitchActionType.PasswordEnForce ? 1 : 0),
            TotalUndos = state.TotalUndos + (action.Event.ActionType == SwitchActionType.Undo ? 1 : 0),
            TotalSecondsSaved = Math.Max(0, state.TotalSecondsSaved + action.Event.SecondsSaved)
        };
    }

    [ReducerMethod]
    public static SwitcherState ReduceAddExceptionWord(SwitcherState state, AddExceptionWordAction action)
    {
        var trimmed = action.Word.Trim().ToLowerInvariant();
        if (string.IsNullOrEmpty(trimmed) ||
            state.Settings.ExceptionWords.Any(w => string.Equals(w, trimmed, StringComparison.OrdinalIgnoreCase)))
            return state;

        var list = new List<string>(state.Settings.ExceptionWords) { trimmed };
        list.Sort(StringComparer.OrdinalIgnoreCase);
        return state with { Settings = state.Settings with { ExceptionWords = list } };
    }

    [ReducerMethod]
    public static SwitcherState ReduceRemoveExceptionWord(SwitcherState state, RemoveExceptionWordAction action)
    {
        var list = state.Settings.ExceptionWords
            .Where(w => !string.Equals(w, action.Word, StringComparison.OrdinalIgnoreCase))
            .ToList();
        return state with { Settings = state.Settings with { ExceptionWords = list } };
    }

    [ReducerMethod]
    public static SwitcherState ReduceAddLearnedWord(SwitcherState state, AddLearnedWordAction action)
    {
        var trimmed = action.Word.Trim().ToLowerInvariant();
        if (string.IsNullOrEmpty(trimmed) ||
            state.Settings.LearnedExceptionWords.Any(w => string.Equals(w, trimmed, StringComparison.OrdinalIgnoreCase)) ||
            state.Settings.ExceptionWords.Any(w => string.Equals(w, trimmed, StringComparison.OrdinalIgnoreCase)))
            return state;

        var list = new List<string>(state.Settings.LearnedExceptionWords) { trimmed };
        list.Sort(StringComparer.OrdinalIgnoreCase);
        return state with { Settings = state.Settings with { LearnedExceptionWords = list } };
    }

    [ReducerMethod]
    public static SwitcherState ReduceRemoveLearnedWord(SwitcherState state, RemoveLearnedWordAction action)
    {
        var list = state.Settings.LearnedExceptionWords
            .Where(w => !string.Equals(w, action.Word, StringComparison.OrdinalIgnoreCase))
            .ToList();
        return state with { Settings = state.Settings with { LearnedExceptionWords = list } };
    }

    [ReducerMethod]
    public static SwitcherState ReduceClearLearnedWords(SwitcherState state, ClearLearnedWordsAction _) =>
        state with { Settings = state.Settings with { LearnedExceptionWords = new List<string>() } };

    [ReducerMethod]
    public static SwitcherState ReduceAddExceptionApp(SwitcherState state, AddExceptionAppAction action)
    {
        var trimmed = action.AppName.Trim().Replace(".exe", "", StringComparison.OrdinalIgnoreCase);
        if (string.IsNullOrEmpty(trimmed))
            return state;

        var allowed = state.Settings.AllowedOverrideApps
            .Where(a => !string.Equals(a, trimmed, StringComparison.OrdinalIgnoreCase))
            .ToList();

        if (state.Settings.ExceptionApps.Any(a => string.Equals(a, trimmed, StringComparison.OrdinalIgnoreCase)))
            return state with { Settings = state.Settings with { AllowedOverrideApps = allowed } };

        var list = new List<string>(state.Settings.ExceptionApps) { trimmed };
        list.Sort(StringComparer.OrdinalIgnoreCase);
        return state with { Settings = state.Settings with { ExceptionApps = list, AllowedOverrideApps = allowed } };
    }

    [ReducerMethod]
    public static SwitcherState ReduceRemoveExceptionApp(SwitcherState state, RemoveExceptionAppAction action)
    {
        var list = state.Settings.ExceptionApps
            .Where(a => !string.Equals(a, action.AppName, StringComparison.OrdinalIgnoreCase))
            .ToList();
        return state with { Settings = state.Settings with { ExceptionApps = list } };
    }

    [ReducerMethod]
    public static SwitcherState ReduceToggleAllowedOverride(SwitcherState state, ToggleAllowedOverrideAppAction action)
    {
        var trimmed = action.AppName.Trim().Replace(".exe", "", StringComparison.OrdinalIgnoreCase);
        if (string.IsNullOrEmpty(trimmed)) return state;

        var allowed = new List<string>(state.Settings.AllowedOverrideApps);
        bool exists = allowed.Any(a => string.Equals(a, trimmed, StringComparison.OrdinalIgnoreCase));
        if (exists)
            allowed = allowed.Where(a => !string.Equals(a, trimmed, StringComparison.OrdinalIgnoreCase)).ToList();
        else
            allowed.Add(trimmed);

        var exc = state.Settings.ExceptionApps
            .Where(a => !string.Equals(a, trimmed, StringComparison.OrdinalIgnoreCase))
            .ToList();

        return state with { Settings = state.Settings with { ExceptionApps = exc, AllowedOverrideApps = allowed } };
    }

    [ReducerMethod]
    public static SwitcherState ReduceClearHistory(SwitcherState state, ClearHistoryAction _) =>
        state with { RecentEvents = Array.Empty<SwitchEvent>() };
}
