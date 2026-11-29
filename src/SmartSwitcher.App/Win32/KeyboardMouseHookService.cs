using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using System.Text;
using SmartSwitcher.Core.Engine;
using SmartSwitcher.Core.Models;

namespace SmartSwitcher.App.Win32;

/// <summary>
/// Hosts WH_KEYBOARD_LL and WH_MOUSE_LL on a dedicated message-loop thread,
/// plus a single-consumer worker queue for atomic text replacement & layout switching.
/// Implements exact SmartSwitcher Shift semantics:
/// - Single short Shift tap: switches system layout immediately (does NOT corrupt words)
/// - DoubleShift: converts selection (clipboard-safe) OR undoes/converts last word
/// - Left Shift + Right Shift: pauses/resumes auto-switching
/// - Pause / Break: undoes/converts last word
/// </summary>
public sealed class KeyboardMouseHookService : IDisposable
{
    private readonly record struct DeferredKey(uint VkCode, uint ScanCode, bool ShiftDown);
    private readonly record struct QueuedWork(Action Work);

    private readonly SwitcherEngine _engine;
    private readonly ActiveWindowService _windowService;
    private readonly TextInjectorService _injector;
    private readonly SoundService _soundService;

    private readonly BlockingCollection<QueuedWork> _workQueue = new(64);
    private readonly ConcurrentQueue<DeferredKey> _deferredKeys = new();
    private readonly ConcurrentDictionary<uint, byte> _suppressedDeferredUps = new();

    private Thread? _hookThread;
    private Thread? _workerThread;
    private System.Threading.Timer? _contextWatcherTimer;
    private uint _hookThreadId;
    private IntPtr _kbHook = IntPtr.Zero;
    private IntPtr _mouseHook = IntPtr.Zero;
    private NativeMethods.LowLevelHookProc? _kbProc;
    private NativeMethods.LowLevelHookProc? _mouseProc;

    private volatile bool _isInjecting;
    private volatile bool _isReplaying;
    private volatile bool _disposed;
    private DateTime _lastInjectionEndUtc = DateTime.MinValue;
    private IntPtr _lastForegroundHwnd = IntPtr.Zero;
    private IntPtr _lastPollHwnd = IntPtr.Zero;
    private KeyboardLayout _lastNotifiedLayout = KeyboardLayout.Unknown;
    private string _lastNotifiedProc = string.Empty;
    private bool _lastNotifiedExcluded;
    private string _lastExclusionReason = string.Empty;

    // SmartSwitcher Shift hotkey & modifier chord state
    private bool _lShiftDown;
    private bool _rShiftDown;
    private bool _lCtrlDown;
    private bool _rCtrlDown;
    private bool _lAltDown;
    private bool _rAltDown;
    private bool _lWinDown;
    private bool _rWinDown;
    private bool _bothShiftsTriggered;
    private bool _otherKeyPressedDuringShift;
    private DateTime _shiftDownTime = DateTime.MinValue;
    private DateTime _lastShiftTapTime = DateTime.MinValue;
    private DateTime _lastNonShiftModifierUtc = DateTime.MinValue;
    private KeyboardLayout _layoutBeforeFirstTap = KeyboardLayout.Unknown;

    public event Action<SwitchEvent>? OnSwitchEvent;
    public event Action<KeyboardLayout, string, bool, string>? OnContextChanged;
    public event Action<IntPtr, KeyboardLayout, bool, CaretActivityKind>? OnCaretActivity;
    public event Action<bool>? OnPauseChanged;
    public event Action<string>? OnWordLearned;

    public KeyboardMouseHookService(
        SwitcherEngine engine,
        ActiveWindowService windowService,
        TextInjectorService injector,
        SoundService soundService)
    {
        _engine = engine;
        _windowService = windowService;
        _injector = injector;
        _soundService = soundService;

        _engine.OnWordLearned += word => OnWordLearned?.Invoke(word);
    }

    public void Start()
    {
        if (_hookThread is not null) return;

        _workerThread = new Thread(WorkerLoop)
        {
            IsBackground = true,
            Name = "SmartSwitcher.InjectorWorker"
        };
        _workerThread.Start();

        _hookThread = new Thread(HookThreadMain)
        {
            IsBackground = true,
            Name = "SmartSwitcher.HookThread",
            Priority = ThreadPriority.Highest
        };
        _hookThread.Start();

        // Keep UI & tray layout badge synced even when layout is changed via Alt+Shift / Win+Space
        _contextWatcherTimer = new System.Threading.Timer(_ => PollActiveContext(), null, 300, 180);
    }

    private void PollActiveContext()
    {
        if (_disposed || _isInjecting) return;
        try
        {
            var (hwnd, procName, layout) = _windowService.GetForegroundContext();
            bool excluded = _windowService.IsExcludedContext(_engine.Settings, out var exclReason);

            bool layoutChanged = layout != _lastNotifiedLayout;
            bool focusChanged = hwnd != _lastPollHwnd;

            if (layoutChanged ||
                !string.Equals(procName, _lastNotifiedProc, StringComparison.Ordinal) ||
                excluded != _lastNotifiedExcluded ||
                !string.Equals(exclReason, _lastExclusionReason, StringComparison.Ordinal))
            {
                _lastNotifiedLayout = layout;
                _lastNotifiedProc = procName;
                _lastNotifiedExcluded = excluded;
                _lastExclusionReason = exclReason;
                OnContextChanged?.Invoke(layout, procName, excluded, exclReason);
            }

            if (layoutChanged && layout != KeyboardLayout.Unknown)
            {
                OnCaretActivity?.Invoke(hwnd, layout, excluded, CaretActivityKind.LayoutChanged);
            }
            else if (focusChanged && hwnd != IntPtr.Zero && layout != KeyboardLayout.Unknown)
            {
                OnCaretActivity?.Invoke(hwnd, layout, excluded, CaretActivityKind.FocusChanged);
            }

            _lastPollHwnd = hwnd;
        }
        catch { }
    }

    private void HookThreadMain()
    {
        try
        {
            _hookThreadId = NativeMethods.GetCurrentThreadId();
            _kbProc = KeyboardHookCallback;
            _mouseProc = MouseHookCallback;

            _kbHook = NativeMethods.SetWindowsHookEx(NativeMethods.WH_KEYBOARD_LL, _kbProc, IntPtr.Zero, 0);
            int kbErr = Marshal.GetLastWin32Error();
            _mouseHook = NativeMethods.SetWindowsHookEx(NativeMethods.WH_MOUSE_LL, _mouseProc, IntPtr.Zero, 0);
            int mouseErr = Marshal.GetLastWin32Error();

            DiagnosticLog.Write($"Hooks installed: kb={_kbHook} (err={kbErr}), mouse={_mouseHook} (err={mouseErr})");

            while (NativeMethods.GetMessage(out var msg, IntPtr.Zero, 0, 0) > 0)
            {
                NativeMethods.TranslateMessage(ref msg);
                NativeMethods.DispatchMessage(ref msg);
            }

            if (_kbHook != IntPtr.Zero) NativeMethods.UnhookWindowsHookEx(_kbHook);
            if (_mouseHook != IntPtr.Zero) NativeMethods.UnhookWindowsHookEx(_mouseHook);
        }
        catch (Exception ex)
        {
            DiagnosticLog.Write($"HookThreadMain fatal error: {ex}");
        }
    }

    private void WorkerLoop()
    {
        foreach (var item in _workQueue.GetConsumingEnumerable())
        {
            try
            {
                item.Work();
            }
            catch (Exception ex)
            {
                DiagnosticLog.Write($"Injector worker error: {ex}");
            }
        }
    }

    private IntPtr MouseHookCallback(int nCode, IntPtr wParam, IntPtr lParam)
    {
        if (nCode >= 0)
        {
            int msg = wParam.ToInt32();
            if (msg is NativeMethods.WM_LBUTTONDOWN or NativeMethods.WM_RBUTTONDOWN or NativeMethods.WM_MBUTTONDOWN)
            {
                _engine.ResetBuffer();
                _otherKeyPressedDuringShift = true;
            }
        }
        return NativeMethods.CallNextHookEx(_mouseHook, nCode, wParam, lParam);
    }

    private IntPtr KeyboardHookCallback(int nCode, IntPtr wParam, IntPtr lParam)
    {
        if (nCode < 0)
            return NativeMethods.CallNextHookEx(_kbHook, nCode, wParam, lParam);

        var info = Marshal.PtrToStructure<NativeMethods.KBDLLHOOKSTRUCT>(lParam);

        // Ignore ONLY SmartSwitcher's own injected events (not external hardware/automation virtual keys)
        if (info.dwExtraInfo == NativeMethods.INJECTED_EXTRA_INFO)
            return NativeMethods.CallNextHookEx(_kbHook, nCode, wParam, lParam);

        int msg = wParam.ToInt32();
        bool isKeyDown = msg is NativeMethods.WM_KEYDOWN or NativeMethods.WM_SYSKEYDOWN;
        bool isKeyUp = msg is NativeMethods.WM_KEYUP or NativeMethods.WM_SYSKEYUP;
        int vk = (int)info.vkCode;

        // Always keep Ctrl / Alt / Win modifier state accurate (even during injection),
        // so chords like Alt+Shift, Ctrl+Shift, Win+Shift NEVER trigger SingleShift bounce-back,
        // while ignoring orphan OS-synthesized modifier KEYUP events (when the modifier was never down).
        if (TrackNonShiftModifier(vk, isKeyDown, isKeyUp, out bool wasTrackedDown))
        {
            if (isKeyDown || wasTrackedDown)
            {
                _lastNonShiftModifierUtc = DateTime.UtcNow;
                if (_lShiftDown || _rShiftDown)
                    _otherKeyPressedDuringShift = true;
                _lastShiftTapTime = DateTime.MinValue;
            }
        }

        // Handle real user Shift keys even during _isInjecting so rapid DoubleShift Tap #2 is never dropped
        if (vk is NativeMethods.VK_LSHIFT or NativeMethods.VK_RSHIFT)
        {
            HandleShiftKey(vk, isKeyDown, isKeyUp);
            return NativeMethods.CallNextHookEx(_kbHook, nCode, wParam, lParam);
        }

        // If actively injecting replacement text, defer printable keystrokes and replay after layout finishes switching
        if (_isInjecting)
        {
            if (isKeyUp && _suppressedDeferredUps.TryRemove(info.vkCode, out _))
                return (IntPtr)1;

            if (isKeyDown && !_isReplaying && _deferredKeys.Count < 16 && !IsModifierVk(vk))
            {
                _deferredKeys.Enqueue(new DeferredKey(info.vkCode, info.scanCode, _lShiftDown || _rShiftDown));
                _suppressedDeferredUps[info.vkCode] = 1;
                return (IntPtr)1;
            }

            return NativeMethods.CallNextHookEx(_kbHook, nCode, wParam, lParam);
        }

        if ((isKeyDown || isKeyUp) && (_lShiftDown || _rShiftDown))
            _otherKeyPressedDuringShift = true;

        if (!isKeyDown)
            return NativeMethods.CallNextHookEx(_kbHook, nCode, wParam, lParam);

        // Read modifier states cleanly from async hardware + tracked state
        bool ctrlDown = _lCtrlDown || _rCtrlDown || (NativeMethods.GetAsyncKeyState(NativeMethods.VK_CONTROL) & 0x8000) != 0;
        bool altDown = _lAltDown || _rAltDown || (NativeMethods.GetAsyncKeyState(NativeMethods.VK_MENU) & 0x8000) != 0;
        bool winDown = _lWinDown || _rWinDown ||
                       (NativeMethods.GetAsyncKeyState(NativeMethods.VK_LWIN) & 0x8000) != 0 ||
                       (NativeMethods.GetAsyncKeyState(NativeMethods.VK_RWIN) & 0x8000) != 0;
        bool shiftDownNow = _lShiftDown || _rShiftDown;

        // 1. Selection Case Cycling hotkey (checked before generic VK_PAUSE and modifier reset!)
        if (IsSelectionCaseHotkeyPressed(vk, ctrlDown, altDown, winDown, shiftDownNow))
        {
            TriggerSelectionCaseCycle();
            return (IntPtr)1;
        }

        // 2. Pause / Break key -> Manual convert or Undo
        if (vk == NativeMethods.VK_PAUSE && !ctrlDown && !altDown && !winDown && _engine.Settings.PauseBreakEnabled)
        {
            TriggerManualOrUndo(preferUndo: true);
            return (IntPtr)1;
        }

        // 3. Foreground window & layout
        var (hwnd, procName, layout) = _windowService.GetForegroundContext();
        if (hwnd != _lastForegroundHwnd)
        {
            _lastForegroundHwnd = hwnd;
            _engine.OnContextReset();
        }

        // 4. Modifier shortcuts (Ctrl/Alt/Win) reset word buffer
        if (ctrlDown || altDown || winDown)
        {
            _engine.ResetBuffer();
            return NativeMethods.CallNextHookEx(_kbHook, nCode, wParam, lParam);
        }

        // 5. Navigation & editing keys
        if (vk == NativeMethods.VK_BACK)
        {
            _engine.OnBackspace();
            return NativeMethods.CallNextHookEx(_kbHook, nCode, wParam, lParam);
        }

        if (vk is NativeMethods.VK_LEFT or NativeMethods.VK_RIGHT or NativeMethods.VK_UP or NativeMethods.VK_DOWN
            or NativeMethods.VK_HOME or NativeMethods.VK_END or NativeMethods.VK_DELETE or NativeMethods.VK_ESCAPE)
        {
            _engine.OnContextReset();
            return NativeMethods.CallNextHookEx(_kbHook, nCode, wParam, lParam);
        }

        // 6. Translate VK -> char using active window's HKL and synchronous Shift state
        char? ch = vk == NativeMethods.VK_PACKET
            ? DecodePacketChar(info.scanCode)
            : TranslateKeyToChar(info.vkCode, info.scanCode, hwnd, shiftDownNow);

        if (ch is null)
            return NativeMethods.CallNextHookEx(_kbHook, nCode, wParam, lParam);

        bool excluded = _windowService.IsExcludedContext(_engine.Settings, out var exclReason);
        OnContextChanged?.Invoke(layout, procName, excluded, exclReason);

        bool capsLockOn = (NativeMethods.GetKeyState(NativeMethods.VK_CAPITAL) & 0x0001) != 0;
        var cmd = _engine.OnCharacterTyped(ch.Value, layout, excluded, capsLockOn);

        if (cmd is null || !cmd.SwitchSystemLayout)
            OnCaretActivity?.Invoke(hwnd, layout, excluded, CaretActivityKind.Typing);

        if (cmd is not null)
        {
            _isInjecting = true;
            EnqueueCommand(cmd, hwnd, procName, skipInitialDelay: cmd.SuppressTriggerKey);
            if (cmd.SuppressTriggerKey)
                return (IntPtr)1;
        }

        return NativeMethods.CallNextHookEx(_kbHook, nCode, wParam, lParam);
    }

    private void HandleShiftKey(int vk, bool isKeyDown, bool isKeyUp)
    {
        var settings = _engine.Settings;

        if (isKeyDown)
        {
            bool wasAnyDown = _lShiftDown || _rShiftDown;
            if (vk == NativeMethods.VK_LSHIFT) _lShiftDown = true;
            if (vk == NativeMethods.VK_RSHIFT) _rShiftDown = true;

            bool modActiveNow = IsNonShiftModifierCurrentlyDown();
            if (!wasAnyDown)
            {
                _shiftDownTime = DateTime.UtcNow;
                _otherKeyPressedDuringShift = modActiveNow;
                _bothShiftsTriggered = false;
            }
            else if (modActiveNow)
            {
                _otherKeyPressedDuringShift = true;
            }

            // LShift + RShift simultaneously -> Toggle Pause!
            if (_lShiftDown && _rShiftDown && !modActiveNow && !_bothShiftsTriggered && settings.BothShiftsPauseEnabled)
            {
                _bothShiftsTriggered = true;
                _lastShiftTapTime = DateTime.MinValue;

                bool paused = _engine.TogglePause();
                _soundService.Play(SwitchActionType.PauseToggled, settings.SoundEnabled, settings.SoundPreset);
                OnPauseChanged?.Invoke(paused);

                var (_, procName, layout) = _windowService.GetForegroundContext();
                OnSwitchEvent?.Invoke(new SwitchEvent(
                    DateTime.Now,
                    SwitchActionType.PauseToggled,
                    paused ? "Активен" : "Пауза",
                    paused ? "Пауза" : "Активен",
                    layout,
                    layout,
                    procName));
            }
        }
        else if (isKeyUp)
        {
            if (vk == NativeMethods.VK_LSHIFT) _lShiftDown = false;
            if (vk == NativeMethods.VK_RSHIFT) _rShiftDown = false;

            if (IsNonShiftModifierCurrentlyDown() || _lastNonShiftModifierUtc >= _shiftDownTime)
            {
                _otherKeyPressedDuringShift = true;
                _lastShiftTapTime = DateTime.MinValue;
            }

            if (_lShiftDown || _rShiftDown) return;

            if (_bothShiftsTriggered || _otherKeyPressedDuringShift)
                return;

            var holdMs = (DateTime.UtcNow - _shiftDownTime).TotalMilliseconds;
            if (holdMs > settings.SingleShiftMaxHoldMs)
                return;

            // Do not hijack Shift taps in excluded apps (games, terminals, IDEs, password fields)
            if (_windowService.IsExcludedContext(settings, out _))
                return;

            var now = DateTime.UtcNow;
            var sinceLastTap = (now - _lastShiftTapTime).TotalMilliseconds;

            if (settings.DoubleShiftEnabled && sinceLastTap <= settings.DoubleShiftMaxIntervalMs)
            {
                // DoubleShift detected!
                _lastShiftTapTime = DateTime.MinValue;
                var origLayout = _layoutBeforeFirstTap != KeyboardLayout.Unknown
                    ? _layoutBeforeFirstTap
                    : _windowService.GetForegroundContext().Layout;
                TriggerDoubleShift(origLayout);
            }
            else
            {
                var (hwnd, procName, layout) = _windowService.GetForegroundContext();
                _layoutBeforeFirstTap = layout;
                _lastShiftTapTime = now;

                // Single Shift switches system layout IMMEDIATELY (zero lag before next typed character)
                // and NEVER corrupts already-typed words!
                if (settings.SingleShiftEnabled && layout != KeyboardLayout.Unknown)
                {
                    var target = layout == KeyboardLayout.Russian ? KeyboardLayout.English : KeyboardLayout.Russian;
                    _workQueue.TryAdd(new QueuedWork(() =>
                    {
                        _isInjecting = true;
                        try
                        {
                            _injector.SwitchWindowLayout(hwnd, target);
                            var actual = ActiveWindowService.GetWindowLayout(hwnd);
                            _soundService.Play(SwitchActionType.ManualSwitch, _engine.Settings.SoundEnabled, _engine.Settings.SoundPreset);
                            OnContextChanged?.Invoke(actual, procName, false, string.Empty);
                            OnCaretActivity?.Invoke(hwnd, actual, false, CaretActivityKind.LayoutChanged);
                        }
                        finally
                        {
                            _lastInjectionEndUtc = DateTime.UtcNow;
                            _isInjecting = false;
                            ReplayDeferredKeys();
                        }
                    }));
                }
            }
        }
    }

    private bool TrackNonShiftModifier(int vk, bool isKeyDown, bool isKeyUp, out bool wasTrackedDown)
    {
        wasTrackedDown = false;
        if (!isKeyDown && !isKeyUp) return false;

        switch (vk)
        {
            case NativeMethods.VK_LCONTROL:
                wasTrackedDown = _lCtrlDown;
                _lCtrlDown = isKeyDown;
                return true;
            case NativeMethods.VK_RCONTROL:
                wasTrackedDown = _rCtrlDown;
                _rCtrlDown = isKeyDown;
                return true;
            case NativeMethods.VK_CONTROL:
                wasTrackedDown = _lCtrlDown || _rCtrlDown;
                _lCtrlDown = isKeyDown;
                if (!isKeyDown) _rCtrlDown = false;
                return true;
            case NativeMethods.VK_LMENU:
                wasTrackedDown = _lAltDown;
                _lAltDown = isKeyDown;
                return true;
            case NativeMethods.VK_RMENU:
                wasTrackedDown = _rAltDown;
                _rAltDown = isKeyDown;
                return true;
            case NativeMethods.VK_MENU:
                wasTrackedDown = _lAltDown || _rAltDown;
                _lAltDown = isKeyDown;
                if (!isKeyDown) _rAltDown = false;
                return true;
            case NativeMethods.VK_LWIN:
                wasTrackedDown = _lWinDown;
                _lWinDown = isKeyDown;
                return true;
            case NativeMethods.VK_RWIN:
                wasTrackedDown = _rWinDown;
                _rWinDown = isKeyDown;
                return true;
            default:
                return false;
        }
    }

    private bool IsNonShiftModifierCurrentlyDown()
    {
        if (_lCtrlDown || _rCtrlDown || _lAltDown || _rAltDown || _lWinDown || _rWinDown)
            return true;

        // Avoid reading SmartSwitcher's own injected Alt/Ctrl chords via OS hardware state
        if (_isInjecting || (DateTime.UtcNow - _lastInjectionEndUtc).TotalMilliseconds < 60)
            return false;

        return (NativeMethods.GetAsyncKeyState(NativeMethods.VK_CONTROL) & 0x8000) != 0 ||
               (NativeMethods.GetAsyncKeyState(NativeMethods.VK_MENU) & 0x8000) != 0 ||
               (NativeMethods.GetAsyncKeyState(NativeMethods.VK_LWIN) & 0x8000) != 0 ||
               (NativeMethods.GetAsyncKeyState(NativeMethods.VK_RWIN) & 0x8000) != 0;
    }

    private void TriggerDoubleShift(KeyboardLayout originalLayout)
    {
        var (hwnd, procName, currentLayout) = _windowService.GetForegroundContext();
        var effectiveLayout = originalLayout != KeyboardLayout.Unknown ? originalLayout : currentLayout;

        _workQueue.TryAdd(new QueuedWork(() =>
        {
            _isInjecting = true;
            try
            {
                // 1. Try converting selected text first (clipboard-preserving)
                var sel = _injector.TryConvertSelection(hwnd);
                if (sel is not null)
                {
                    _soundService.Play(SwitchActionType.SelectionConvert, _engine.Settings.SoundEnabled, _engine.Settings.SoundPreset);
                    OnSwitchEvent?.Invoke(new SwitchEvent(
                        DateTime.Now,
                        SwitchActionType.SelectionConvert,
                        Truncate(sel.Value.Original, 36),
                        Truncate(sel.Value.Converted, 36),
                        sel.Value.From,
                        sel.Value.To,
                        procName,
                        SecondsSaved: 3.5));
                    return;
                }

                // 2. Otherwise undo recent auto-switch OR convert last word
                var cmd = _engine.OnManualConvertOrUndo(effectiveLayout, preferUndo: true);
                if (cmd is not null)
                {
                    _injector.ExecuteCommand(cmd, hwnd);
                    _soundService.Play(cmd.ActionType, _engine.Settings.SoundEnabled, _engine.Settings.SoundPreset);
                    var saved = cmd.ActionType == SwitchActionType.Undo ? 0.0 : 3.5;
                    OnSwitchEvent?.Invoke(new SwitchEvent(
                        DateTime.Now,
                        cmd.ActionType,
                        cmd.OriginalWord,
                        cmd.ReplacementText.TrimEnd(),
                        cmd.FromLayout,
                        cmd.ToLayout,
                        procName,
                        SecondsSaved: saved));

                    if (cmd.SwitchSystemLayout)
                    {
                        var actualLayout = ActiveWindowService.GetWindowLayout(hwnd);
                        OnContextChanged?.Invoke(actualLayout, procName, false, string.Empty);
                        OnCaretActivity?.Invoke(hwnd, actualLayout, false, CaretActivityKind.LayoutChanged);
                    }
                }
                else if (_engine.Settings.SingleShiftEnabled)
                {
                    // Neither selection nor recent word -> restore layout toggled by tap #1
                    _injector.SwitchWindowLayout(hwnd, effectiveLayout);
                    var actualLayout = ActiveWindowService.GetWindowLayout(hwnd);
                    OnContextChanged?.Invoke(actualLayout, procName, false, string.Empty);
                    OnCaretActivity?.Invoke(hwnd, actualLayout, false, CaretActivityKind.LayoutChanged);
                }
            }
            finally
            {
                _lastInjectionEndUtc = DateTime.UtcNow;
                _isInjecting = false;
                ReplayDeferredKeys();
            }
        }));
    }

    private bool IsSelectionCaseHotkeyPressed(int vk, bool ctrl, bool alt, bool win, bool shift)
    {
        var settings = _engine.Settings;
        if (!settings.SelectionCaseEnabled || _engine.IsPaused)
            return false;

        return settings.SelectionCaseHotkey switch
        {
            "Ctrl+Shift+U" => vk == NativeMethods.VK_U && ctrl && shift && !alt && !win,
            "Win+Alt+C" => vk == NativeMethods.VK_C && win && alt && !ctrl,
            _ => vk == NativeMethods.VK_PAUSE && alt && !ctrl && !win
        };
    }

    private void TriggerSelectionCaseCycle()
    {
        var (hwnd, procName, layout) = _windowService.GetForegroundContext();
        _engine.ResetBuffer();

        _workQueue.TryAdd(new QueuedWork(() =>
        {
            _isInjecting = true;
            try
            {
                var res = _injector.TryCycleSelectionCase(hwnd);
                if (res is not null)
                {
                    _soundService.Play(SwitchActionType.CaseConvert, _engine.Settings.SoundEnabled, _engine.Settings.SoundPreset);
                    OnSwitchEvent?.Invoke(new SwitchEvent(
                        DateTime.Now,
                        SwitchActionType.CaseConvert,
                        Truncate(res.Value.Original, 36),
                        Truncate(res.Value.Converted, 36),
                        layout,
                        layout,
                        procName,
                        SecondsSaved: 2.5));
                }
            }
            finally
            {
                _lastInjectionEndUtc = DateTime.UtcNow;
                _isInjecting = false;
                ReplayDeferredKeys();
            }
        }));
    }

    private void TriggerManualOrUndo(bool preferUndo)
    {
        var (hwnd, procName, layout) = _windowService.GetForegroundContext();
        var cmd = _engine.OnManualConvertOrUndo(layout, preferUndo);
        if (cmd is not null)
        {
            _isInjecting = true;
            EnqueueCommand(cmd, hwnd, procName, skipInitialDelay: false);
        }
    }

    private void EnqueueCommand(EngineCommand cmd, IntPtr hwnd, string procName, bool skipInitialDelay)
    {
        _workQueue.TryAdd(new QueuedWork(() =>
        {
            _isInjecting = true;
            try
            {
                if (!skipInitialDelay)
                    Thread.Sleep(15);

                _injector.ExecuteCommand(cmd, hwnd);
                _soundService.Play(cmd.ActionType, _engine.Settings.SoundEnabled, _engine.Settings.SoundPreset);

                double saved = cmd.ActionType switch
                {
                    SwitchActionType.AutoSwitch or SwitchActionType.PasswordEnForce or SwitchActionType.ManualSwitch => 3.5,
                    SwitchActionType.SmartTrick or SwitchActionType.TypoFix or SwitchActionType.YoFix
                        or SwitchActionType.CapsLockFix or SwitchActionType.CaseConvert => 2.0,
                    _ => 0.0
                };

                OnSwitchEvent?.Invoke(new SwitchEvent(
                    DateTime.Now,
                    cmd.ActionType,
                    cmd.OriginalWord,
                    cmd.ReplacementText.TrimEnd(),
                    cmd.FromLayout,
                    cmd.ToLayout,
                    procName,
                    SecondsSaved: saved));

                if (cmd.SwitchSystemLayout)
                {
                    var actualLayout = ActiveWindowService.GetWindowLayout(hwnd);
                    OnContextChanged?.Invoke(actualLayout, procName, false, string.Empty);
                    OnCaretActivity?.Invoke(hwnd, actualLayout, false, CaretActivityKind.LayoutChanged);
                }
            }
            finally
            {
                _lastInjectionEndUtc = DateTime.UtcNow;
                _isInjecting = false;
                ReplayDeferredKeys();
            }
        }));
    }

    private void ReplayDeferredKeys()
    {
        if (_deferredKeys.IsEmpty) return;

        _isReplaying = true;
        try
        {
            while (_deferredKeys.TryDequeue(out var key))
            {
                _suppressedDeferredUps.TryRemove(key.VkCode, out _);
                TextInjectorService.ReplayHardwareKey(key.VkCode, key.ScanCode, key.ShiftDown);
                Thread.Sleep(2);
            }
        }
        finally
        {
            _isReplaying = false;
            _suppressedDeferredUps.Clear();
        }
    }

    private static char? DecodePacketChar(uint scanCode)
    {
        char c = (char)scanCode;
        if (char.IsSurrogate(c) || (char.IsControl(c) && c is not ('\r' or '\n' or '\t')))
            return null;
        return c == '\r' ? '\n' : c;
    }

    private static char? TranslateKeyToChar(uint vkCode, uint scanCode, IntPtr hwnd, bool shiftDown)
    {
        if (vkCode == NativeMethods.VK_SPACE) return ' ';
        if (vkCode == NativeMethods.VK_RETURN) return '\n';
        if (vkCode == NativeMethods.VK_TAB) return '\t';

        var keyState = new byte[256];
        bool shift = shiftDown || (NativeMethods.GetAsyncKeyState(NativeMethods.VK_SHIFT) & 0x8000) != 0;
        bool caps = (NativeMethods.GetKeyState(NativeMethods.VK_CAPITAL) & 0x0001) != 0;

        if (shift) keyState[NativeMethods.VK_SHIFT] = 0x80;
        if (caps) keyState[NativeMethods.VK_CAPITAL] = 0x01;

        var threadId = NativeMethods.GetWindowThreadProcessId(hwnd, out _);
        uint layoutThreadId = threadId;
        var guiInfo = new NativeMethods.GUITHREADINFO { cbSize = Marshal.SizeOf<NativeMethods.GUITHREADINFO>() };
        if (NativeMethods.GetGUIThreadInfo(threadId, ref guiInfo) && guiInfo.hwndFocus != IntPtr.Zero)
        {
            var focusThreadId = NativeMethods.GetWindowThreadProcessId(guiInfo.hwndFocus, out _);
            if (focusThreadId != 0) layoutThreadId = focusThreadId;
        }

        var hkl = NativeMethods.GetKeyboardLayout(layoutThreadId);
        if (hkl == IntPtr.Zero) hkl = NativeMethods.GetKeyboardLayout(threadId);

        var sb = new StringBuilder(4);
        int rc = NativeMethods.ToUnicodeEx(vkCode, scanCode, keyState, sb, sb.Capacity, 0x04, hkl);
        if (rc == 1 && sb.Length > 0)
            return sb[0];

        return null;
    }

    private static bool IsModifierVk(int vk) =>
        vk is NativeMethods.VK_SHIFT or NativeMethods.VK_LSHIFT or NativeMethods.VK_RSHIFT
            or NativeMethods.VK_CONTROL or NativeMethods.VK_LCONTROL or NativeMethods.VK_RCONTROL
            or NativeMethods.VK_MENU or NativeMethods.VK_LMENU or NativeMethods.VK_RMENU
            or NativeMethods.VK_LWIN or NativeMethods.VK_RWIN or NativeMethods.VK_CAPITAL;

    private static string Truncate(string s, int maxLen) =>
        s.Length <= maxLen ? s : s[..maxLen] + "…";

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _contextWatcherTimer?.Dispose();
        _workQueue.CompleteAdding();
        if (_hookThreadId != 0)
            NativeMethods.PostThreadMessage(_hookThreadId, 0x0012 /* WM_QUIT */, IntPtr.Zero, IntPtr.Zero);
    }
}
