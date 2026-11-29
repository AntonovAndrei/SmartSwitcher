using SmartSwitcher.App.Win32;
using SmartSwitcher.Core.Engine;
using SmartSwitcher.Core.Models;
using SmartSwitcher.Core.Services;
using Fluxor;

namespace SmartSwitcher.App.Store;

public sealed class SwitcherEffects
{
    private readonly IState<SwitcherState> _state;
    private readonly SwitcherEngine _engine;
    private readonly SettingsStore _settingsStore;
    private readonly TrayIconService _trayService;
    private readonly CaretBadgeService _caretBadge;
    private readonly AtelierToastService _toastService;
    private readonly SoundService _soundService;
    private readonly TextInjectorService _injector;

    public SwitcherEffects(
        IState<SwitcherState> state,
        SwitcherEngine engine,
        SettingsStore settingsStore,
        TrayIconService trayService,
        CaretBadgeService caretBadge,
        AtelierToastService toastService,
        SoundService soundService,
        TextInjectorService injector)
    {
        _state = state;
        _engine = engine;
        _settingsStore = settingsStore;
        _trayService = trayService;
        _caretBadge = caretBadge;
        _toastService = toastService;
        _soundService = soundService;
        _injector = injector;
    }

    [EffectMethod]
    public Task HandleSettingsChanged(UpdateSettingsAction action, IDispatcher _)
    {
        PersistAndApply(action.Settings);
        return Task.CompletedTask;
    }

    [EffectMethod]
    public Task HandleAddWord(AddExceptionWordAction _, IDispatcher __)
    {
        PersistAndApply(_state.Value.Settings);
        return Task.CompletedTask;
    }

    [EffectMethod]
    public Task HandleRemoveWord(RemoveExceptionWordAction _, IDispatcher __)
    {
        PersistAndApply(_state.Value.Settings);
        return Task.CompletedTask;
    }

    [EffectMethod]
    public Task HandleAddLearnedWord(AddLearnedWordAction _, IDispatcher __)
    {
        PersistAndApply(_state.Value.Settings);
        return Task.CompletedTask;
    }

    [EffectMethod]
    public Task HandleRemoveLearnedWord(RemoveLearnedWordAction _, IDispatcher __)
    {
        PersistAndApply(_state.Value.Settings);
        return Task.CompletedTask;
    }

    [EffectMethod]
    public Task HandleClearLearnedWords(ClearLearnedWordsAction _, IDispatcher __)
    {
        PersistAndApply(_state.Value.Settings);
        return Task.CompletedTask;
    }

    [EffectMethod]
    public Task HandleAddApp(AddExceptionAppAction _, IDispatcher __)
    {
        PersistAndApply(_state.Value.Settings);
        return Task.CompletedTask;
    }

    [EffectMethod]
    public Task HandleRemoveApp(RemoveExceptionAppAction _, IDispatcher __)
    {
        PersistAndApply(_state.Value.Settings);
        return Task.CompletedTask;
    }

    [EffectMethod]
    public Task HandleToggleAllowedOverride(ToggleAllowedOverrideAppAction _, IDispatcher __)
    {
        PersistAndApply(_state.Value.Settings);
        return Task.CompletedTask;
    }

    [EffectMethod]
    public Task HandleTogglePause(TogglePauseAction _, IDispatcher __)
    {
        bool paused = _state.Value.IsPaused;
        _engine.SetPaused(paused);
        _trayService.UpdateState(_state.Value.CurrentLayout, paused, _state.Value.Settings);
        if (paused)
            _caretBadge.Hide();
        _toastService.Show(
            "SmartSwitcher",
            paused ? "Автопереключение приостановлено" : "Автопереключение возобновлено",
            isWarning: paused,
            badgeText: paused ? "Пауза" : "Активен");
        return Task.CompletedTask;
    }

    [EffectMethod]
    public Task HandleSetPaused(SetPausedAction action, IDispatcher _)
    {
        _engine.SetPaused(action.IsPaused);
        _trayService.UpdateState(_state.Value.CurrentLayout, action.IsPaused, _state.Value.Settings);
        if (action.IsPaused)
            _caretBadge.Hide();
        return Task.CompletedTask;
    }

    [EffectMethod]
    public Task HandleContextUpdate(UpdateContextAction action, IDispatcher _)
    {
        _trayService.UpdateState(_state.Value.CurrentLayout, _state.Value.IsPaused, _state.Value.Settings);
        return Task.CompletedTask;
    }

    [EffectMethod]
    public Task HandleTestSound(PlayTestSoundAction action, IDispatcher _)
    {
        _soundService.Play(action.ActionType, enabled: true, preset: _state.Value.Settings.SoundPreset);
        return Task.CompletedTask;
    }

    [EffectMethod]
    public Task HandleManualLayoutSwitch(SwitchLayoutManualAction _, IDispatcher dispatcher)
    {
        var target = _state.Value.CurrentLayout == KeyboardLayout.Russian
            ? KeyboardLayout.English
            : KeyboardLayout.Russian;

        SwitchToLayout(target, dispatcher);
        return Task.CompletedTask;
    }

    [EffectMethod]
    public Task HandleSetLayoutDirect(SetLayoutDirectAction action, IDispatcher dispatcher)
    {
        if (action.TargetLayout != KeyboardLayout.Unknown)
            SwitchToLayout(action.TargetLayout, dispatcher);
        return Task.CompletedTask;
    }

    private void SwitchToLayout(KeyboardLayout target, IDispatcher dispatcher)
    {
        Task.Run(() =>
        {
            _injector.SwitchWindowLayout(IntPtr.Zero, target);
            var actual = ActiveWindowService.GetWindowLayout(IntPtr.Zero);
            var effective = actual != KeyboardLayout.Unknown ? actual : target;
            _trayService.UpdateState(effective, _state.Value.IsPaused, _state.Value.Settings);
            dispatcher.Dispatch(new UpdateContextAction(
                effective,
                _state.Value.ActiveProcess,
                _state.Value.IsExcludedActiveApp,
                _state.Value.ActiveAppExclusionReason));
        });
    }

    private void PersistAndApply(AppSettings settings)
    {
        _engine.UpdateSettings(settings);
        _settingsStore.Save(settings);
        _trayService.UpdateState(_state.Value.CurrentLayout, _state.Value.IsPaused, settings);
        _caretBadge.UpdateSettings(settings);
        _toastService.UpdateSettings(settings);
        WindowThemeHelper.Apply(settings);
        AutostartService.SetAutostart(settings.AutoStartWithWindows);
    }
}
