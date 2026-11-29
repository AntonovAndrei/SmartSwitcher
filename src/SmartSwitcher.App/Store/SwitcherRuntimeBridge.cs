using System.Windows.Forms;
using SmartSwitcher.App.Win32;
using SmartSwitcher.Core.Engine;
using SmartSwitcher.Core.Models;
using SmartSwitcher.Core.Services;
using Fluxor;

namespace SmartSwitcher.App.Store;

/// <summary>
/// Connects low-level Win32 hook, Caret Badge, & tray events to the Fluxor store and system tray notifications.
/// Background subscriptions are wired at app startup so tray badge, caret indicator, toggles, and notifications
/// work even when the main window starts minimized to tray.
/// </summary>
public sealed class SwitcherRuntimeBridge : IDisposable
{
    private readonly KeyboardMouseHookService _hookService;
    private readonly TrayIconService _trayService;
    private readonly CaretBadgeService _caretBadge;
    private readonly AtelierToastService _toastService;
    private readonly SwitcherEngine _engine;
    private readonly SettingsStore _settingsStore;
    private IDispatcher? _dispatcher;
    private Action<Action>? _invokeOnUi;
    private bool _backgroundAttached;

    public event Action? OnUiReady;

    public SwitcherRuntimeBridge(
        KeyboardMouseHookService hookService,
        TrayIconService trayService,
        CaretBadgeService caretBadge,
        AtelierToastService toastService,
        SwitcherEngine engine,
        SettingsStore settingsStore)
    {
        _hookService = hookService;
        _trayService = trayService;
        _caretBadge = caretBadge;
        _toastService = toastService;
        _engine = engine;
        _settingsStore = settingsStore;
    }

    public void InitializeBackground()
    {
        if (_backgroundAttached) return;
        _backgroundAttached = true;

        _hookService.OnSwitchEvent += HandleSwitchEvent;
        _hookService.OnContextChanged += HandleContextChanged;
        _hookService.OnCaretActivity += HandleCaretActivity;
        _hookService.OnPauseChanged += HandlePauseChanged;
        _hookService.OnWordLearned += HandleWordLearned;
        _trayService.OnTogglePauseRequested += HandleTrayTogglePause;
        _trayService.OnQuickToggleRequested += HandleTrayQuickToggle;
    }

    public void Attach(IDispatcher dispatcher, Action<Action> invokeOnUi)
    {
        InitializeBackground();
        _dispatcher = dispatcher;
        _invokeOnUi = invokeOnUi;

        _dispatcher.Dispatch(new LoadSettingsAction(_engine.Settings, _engine.IsPaused));
    }

    public void NotifyUiReady() => OnUiReady?.Invoke();

    private void HandleSwitchEvent(SwitchEvent ev) =>
        DispatchSafe(new RecordSwitchEventAction(ev));

    private void HandleContextChanged(KeyboardLayout layout, string procName, bool excluded, string reason)
    {
        _trayService.UpdateState(layout, _engine.IsPaused, _engine.Settings);
        DispatchSafe(new UpdateContextAction(layout, procName, excluded, reason));
    }

    private void HandleCaretActivity(IntPtr hwnd, KeyboardLayout layout, bool excluded, CaretActivityKind kind) =>
        _caretBadge.NotifyActivity(hwnd, layout, _engine.IsPaused, excluded, kind);

    private void HandlePauseChanged(bool paused)
    {
        _trayService.UpdateState(KeyboardLayout.Unknown, paused, _engine.Settings);
        if (paused) _caretBadge.Hide();

        _trayService.ShowNotification(
            "SmartSwitcher",
            paused ? "Автопереключение приостановлено (LShift + RShift)" : "Автопереключение возобновлено",
            paused ? ToolTipIcon.Warning : ToolTipIcon.Info);
        DispatchSafe(new SetPausedAction(paused));
    }

    private void HandleWordLearned(string word)
    {
        if (_dispatcher is not null)
        {
            DispatchSafe(new AddLearnedWordAction(word));
            return;
        }

        var current = _engine.Settings;
        if (!current.LearnedExceptionWords.Any(w => string.Equals(w, word, StringComparison.OrdinalIgnoreCase)))
        {
            var updatedList = new List<string>(current.LearnedExceptionWords) { word };
            var updated = current with { LearnedExceptionWords = updatedList };
            _engine.UpdateSettings(updated);
            _settingsStore.Save(updated);
        }
    }

    private void HandleTrayTogglePause()
    {
        bool paused = _engine.TogglePause();
        _trayService.UpdateState(KeyboardLayout.Unknown, paused, _engine.Settings);
        if (paused) _caretBadge.Hide();

        _trayService.ShowNotification(
            "SmartSwitcher",
            paused ? "Автопереключение приостановлено" : "Автопереключение возобновлено",
            paused ? ToolTipIcon.Warning : ToolTipIcon.Info);
        DispatchSafe(new SetPausedAction(paused));
    }

    private void HandleTrayQuickToggle(string key, bool value)
    {
        var current = _engine.Settings;
        var updated = key switch
        {
            "AutoSwitch" => current with { AutoSwitchEnabled = value },
            "TricksAndTypos" => current with { SmartTricksEnabled = value, TypoCorrectionEnabled = value, AutoFixCapsLockEnabled = value },
            "YoFicator" => current with { YoFicatorEnabled = value },
            "CaretBadge" => current with { CaretBadgeEnabled = value },
            "Sound" => current with { SoundEnabled = value },
            _ => current
        };

        if (_dispatcher is not null)
        {
            DispatchSafe(new UpdateSettingsAction(updated));
        }
        else
        {
            _engine.UpdateSettings(updated);
            _settingsStore.Save(updated);
            _trayService.UpdateState(KeyboardLayout.Unknown, _engine.IsPaused, updated);
            _caretBadge.UpdateSettings(updated);
            _toastService.UpdateSettings(updated);
        }
    }

    private void DispatchSafe(object action)
    {
        var disp = _dispatcher;
        var invoke = _invokeOnUi;
        if (disp is null || invoke is null) return;

        try
        {
            invoke(() => disp.Dispatch(action));
        }
        catch { }
    }

    public void Dispose()
    {
        if (!_backgroundAttached) return;
        _backgroundAttached = false;
        _hookService.OnSwitchEvent -= HandleSwitchEvent;
        _hookService.OnContextChanged -= HandleContextChanged;
        _hookService.OnCaretActivity -= HandleCaretActivity;
        _hookService.OnPauseChanged -= HandlePauseChanged;
        _hookService.OnWordLearned -= HandleWordLearned;
        _trayService.OnTogglePauseRequested -= HandleTrayTogglePause;
        _trayService.OnQuickToggleRequested -= HandleTrayQuickToggle;
    }
}
