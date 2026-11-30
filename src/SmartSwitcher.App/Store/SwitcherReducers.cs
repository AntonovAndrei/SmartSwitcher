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
    public static SwitcherState ReduceAddExceptionWord(SwitcherState state, AddExceptionWordAction action)
    {
        var updated = AddUniqueSorted(state.Settings.ExceptionWords, action.Word.Trim().ToLowerInvariant());
        return updated is null ? state : state with { Settings = state.Settings with { ExceptionWords = updated } };
    }

    [ReducerMethod]
    public static SwitcherState ReduceRemoveExceptionWord(SwitcherState state, RemoveExceptionWordAction action) =>
        state with { Settings = state.Settings with { ExceptionWords = RemoveIgnoreCase(state.Settings.ExceptionWords, action.Word) } };

    [ReducerMethod]
    public static SwitcherState ReduceAddLearnedWord(SwitcherState state, AddLearnedWordAction action)
    {
        var trimmed = action.Word.Trim().ToLowerInvariant();
        if (state.Settings.ExceptionWords.Any(w => string.Equals(w, trimmed, StringComparison.OrdinalIgnoreCase)))
            return state;

        var updated = AddUniqueSorted(state.Settings.LearnedExceptionWords, trimmed);
        return updated is null ? state : state with { Settings = state.Settings with { LearnedExceptionWords = updated } };
    }

    [ReducerMethod]
    public static SwitcherState ReduceRemoveLearnedWord(SwitcherState state, RemoveLearnedWordAction action) =>
        state with { Settings = state.Settings with { LearnedExceptionWords = RemoveIgnoreCase(state.Settings.LearnedExceptionWords, action.Word) } };

    [ReducerMethod]
    public static SwitcherState ReduceClearLearnedWords(SwitcherState state, ClearLearnedWordsAction _) =>
        state with { Settings = state.Settings with { LearnedExceptionWords = new List<string>() } };

    [ReducerMethod]
    public static SwitcherState ReduceAddExceptionApp(SwitcherState state, AddExceptionAppAction action)
    {
        var trimmed = action.AppName.Trim().Replace(".exe", "", StringComparison.OrdinalIgnoreCase);
        if (string.IsNullOrEmpty(trimmed))
            return state;

        var allowed = RemoveIgnoreCase(state.Settings.AllowedOverrideApps, trimmed);
        var updatedApps = AddUniqueSorted(state.Settings.ExceptionApps, trimmed);
        return updatedApps is null
            ? state with { Settings = state.Settings with { AllowedOverrideApps = allowed } }
            : state with { Settings = state.Settings with { ExceptionApps = updatedApps, AllowedOverrideApps = allowed } };
    }

    [ReducerMethod]
    public static SwitcherState ReduceRemoveExceptionApp(SwitcherState state, RemoveExceptionAppAction action) =>
        state with { Settings = state.Settings with { ExceptionApps = RemoveIgnoreCase(state.Settings.ExceptionApps, action.AppName) } };

    private static List<string>? AddUniqueSorted(List<string> source, string value)
    {
        if (string.IsNullOrEmpty(value) ||
            source.Any(x => string.Equals(x, value, StringComparison.OrdinalIgnoreCase)))
        {
            return null;
        }

        var list = new List<string>(source) { value };
        list.Sort(StringComparer.OrdinalIgnoreCase);
        return list;
    }

    private static List<string> RemoveIgnoreCase(List<string> source, string value) =>
        source.Where(x => !string.Equals(x, value, StringComparison.OrdinalIgnoreCase)).ToList();
}
