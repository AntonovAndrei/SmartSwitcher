using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Automation;
using SmartSwitcher.Core.Models;

namespace SmartSwitcher.App.Win32;

public sealed record RunningAppInfo(string ProcessName, string Title);

public sealed class ActiveWindowService
{
    private IntPtr _lastHwnd = IntPtr.Zero;
    private string _cachedProcessName = string.Empty;
    private string _cachedProcessPath = string.Empty;
    private bool _cachedIsFullscreen;
    private volatile bool _cachedIsPassword;
    private DateTime _lastCacheTime = DateTime.MinValue;
    private DateTime _lastPasswordCheckTime = DateTime.MinValue;
    private int _passwordCheckRunning;

    public (IntPtr Hwnd, IntPtr FocusHwnd, string ProcessName, KeyboardLayout Layout) GetForegroundContextDetailed()
    {
        var hwnd = NativeMethods.GetForegroundWindow();
        if (hwnd == IntPtr.Zero)
            return (IntPtr.Zero, IntPtr.Zero, string.Empty, KeyboardLayout.Unknown);

        var threadId = NativeMethods.GetWindowThreadProcessId(hwnd, out uint pid);
        IntPtr focusHwnd = hwnd;
        uint layoutThreadId = threadId;

        var guiInfo = new NativeMethods.GUITHREADINFO { cbSize = Marshal.SizeOf<NativeMethods.GUITHREADINFO>() };
        if (NativeMethods.GetGUIThreadInfo(threadId, ref guiInfo) && guiInfo.hwndFocus != IntPtr.Zero)
        {
            focusHwnd = guiInfo.hwndFocus;
            var focusThreadId = NativeMethods.GetWindowThreadProcessId(focusHwnd, out _);
            if (focusThreadId != 0)
                layoutThreadId = focusThreadId;
        }

        var hkl = NativeMethods.GetKeyboardLayout(layoutThreadId);
        if (hkl == IntPtr.Zero)
            hkl = NativeMethods.GetKeyboardLayout(threadId);

        var layout = HklToLayout(hkl);

        if (hwnd != _lastHwnd || (DateTime.UtcNow - _lastCacheTime).TotalMilliseconds > 400)
        {
            _lastHwnd = hwnd;
            _lastCacheTime = DateTime.UtcNow;
            (_cachedProcessName, _cachedProcessPath) = GetProcessInfoSafe(pid);
            _cachedIsFullscreen = IsWindowFullscreen(hwnd, _cachedProcessName);
            _cachedIsPassword = false;
            SchedulePasswordCheck();
        }

        return (hwnd, focusHwnd, _cachedProcessName, layout);
    }

    public (IntPtr Hwnd, string ProcessName, KeyboardLayout Layout) GetForegroundContext()
    {
        var (hwnd, _, procName, layout) = GetForegroundContextDetailed();
        return (hwnd, procName, layout);
    }

    public static KeyboardLayout GetWindowLayout(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero)
            hwnd = NativeMethods.GetForegroundWindow();
        if (hwnd == IntPtr.Zero)
            return KeyboardLayout.Unknown;

        var threadId = NativeMethods.GetWindowThreadProcessId(hwnd, out _);
        uint layoutThreadId = threadId;

        var guiInfo = new NativeMethods.GUITHREADINFO { cbSize = Marshal.SizeOf<NativeMethods.GUITHREADINFO>() };
        if (NativeMethods.GetGUIThreadInfo(threadId, ref guiInfo) && guiInfo.hwndFocus != IntPtr.Zero)
        {
            var focusThreadId = NativeMethods.GetWindowThreadProcessId(guiInfo.hwndFocus, out _);
            if (focusThreadId != 0)
                layoutThreadId = focusThreadId;
        }

        var hkl = NativeMethods.GetKeyboardLayout(layoutThreadId);
        if (hkl == IntPtr.Zero)
            hkl = NativeMethods.GetKeyboardLayout(threadId);

        return HklToLayout(hkl);
    }

    public static IntPtr GetFocusWindow(IntPtr topHwnd)
    {
        if (topHwnd == IntPtr.Zero) return IntPtr.Zero;
        var threadId = NativeMethods.GetWindowThreadProcessId(topHwnd, out _);
        var guiInfo = new NativeMethods.GUITHREADINFO { cbSize = Marshal.SizeOf<NativeMethods.GUITHREADINFO>() };
        if (NativeMethods.GetGUIThreadInfo(threadId, ref guiInfo) && guiInfo.hwndFocus != IntPtr.Zero)
            return guiInfo.hwndFocus;
        return topHwnd;
    }

    /// <summary>
    /// O(1) non-blocking check safe to call inside WH_KEYBOARD_LL.
    /// </summary>
    public bool IsExcludedContext(AppSettings settings, out string reason)
    {
        var (hwnd, _, procName, _) = GetForegroundContextDetailed();
        reason = string.Empty;

        if (hwnd == IntPtr.Zero)
            return false;

        // Never exclude SmartSwitcher itself (even if invoked directly)
        if (string.Equals(procName, "SmartSwitcher", StringComparison.OrdinalIgnoreCase))
            return false;

        // If user explicitly overrode / permitted this app, do not exclude by app/game rules
        bool explicitlyAllowed = !string.IsNullOrEmpty(procName) &&
            settings.AllowedOverrideApps.Any(a => string.Equals(a, procName, StringComparison.OrdinalIgnoreCase));

        // 1. User & default app exception list
        if (!explicitlyAllowed && !string.IsNullOrEmpty(procName))
        {
            foreach (var app in settings.ExceptionApps)
            {
                if (string.Equals(app, procName, StringComparison.OrdinalIgnoreCase))
                {
                    reason = $"Исключена программа: {procName}";
                    return true;
                }
            }
        }

        // 2. SmartSwitcher rule: any app launched from a "\Games\" folder or running fullscreen
        if (!explicitlyAllowed && settings.AutoExcludeGamesAndIdes)
        {
            if (!string.IsNullOrEmpty(_cachedProcessPath) &&
                _cachedProcessPath.Contains("\\Games\\", StringComparison.OrdinalIgnoreCase))
            {
                reason = $"Папка Games: {procName}";
                return true;
            }

            if (_cachedIsFullscreen)
            {
                reason = $"Полноэкранный режим: {procName}";
                return true;
            }
        }

        // 3. Cached password field flag (refreshed asynchronously off the hook thread)
        if (settings.PasswordProtectionEnabled)
        {
            if ((DateTime.UtcNow - _lastPasswordCheckTime).TotalMilliseconds > 600)
            {
                SchedulePasswordCheck();
            }

            if (_cachedIsPassword)
            {
                reason = "Поле ввода пароля";
                return true;
            }
        }

        return false;
    }

    private void SchedulePasswordCheck()
    {
        if (Interlocked.CompareExchange(ref _passwordCheckRunning, 1, 0) != 0)
            return;

        _lastPasswordCheckTime = DateTime.UtcNow;
        Task.Run(() =>
        {
            try
            {
                var focused = AutomationElement.FocusedElement;
                _cachedIsPassword = focused is not null && focused.Current.IsPassword;
            }
            catch
            {
                _cachedIsPassword = false;
            }
            finally
            {
                Interlocked.Exchange(ref _passwordCheckRunning, 0);
            }
        });
    }

    public static KeyboardLayout HklToLayout(IntPtr hkl)
    {
        int langId = (int)(hkl.ToInt64() & 0xFFFF);
        int primaryLang = langId & 0x3FF;
        return primaryLang switch
        {
            0x19 => KeyboardLayout.Russian,
            0x09 => KeyboardLayout.English,
            _ => KeyboardLayout.Unknown
        };
    }

    public static IntPtr FindSystemHkl(KeyboardLayout target)
    {
        int count = NativeMethods.GetKeyboardLayoutList(0, Array.Empty<IntPtr>());
        if (count <= 0)
            return target == KeyboardLayout.Russian ? new IntPtr(0x04190419) : new IntPtr(0x04090409);

        var list = new IntPtr[count];
        NativeMethods.GetKeyboardLayoutList(count, list);

        foreach (var hkl in list)
        {
            if (HklToLayout(hkl) == target)
                return hkl;
        }

        return target == KeyboardLayout.Russian ? new IntPtr(0x04190419) : new IntPtr(0x04090409);
    }

    public static List<string> GetRunningUserApps()
    {
        var result = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            foreach (var p in Process.GetProcesses())
            {
                try
                {
                    if (p.MainWindowHandle != IntPtr.Zero && !string.IsNullOrWhiteSpace(p.ProcessName))
                        result.Add(p.ProcessName);
                }
                catch { }
                finally { p.Dispose(); }
            }
        }
        catch { }

        return result.OrderBy(x => x, StringComparer.OrdinalIgnoreCase).ToList();
    }

    private static (string Name, string FullPath) GetProcessInfoSafe(uint pid)
    {
        string name = string.Empty;
        string path = string.Empty;
        try
        {
            using var proc = Process.GetProcessById((int)pid);
            name = proc.ProcessName;
        }
        catch { }

        IntPtr hProc = NativeMethods.OpenProcess(NativeMethods.PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
        if (hProc != IntPtr.Zero)
        {
            try
            {
                var sb = new StringBuilder(512);
                int len = sb.Capacity;
                if (NativeMethods.QueryFullProcessImageName(hProc, 0, sb, ref len))
                    path = sb.ToString();
            }
            finally
            {
                NativeMethods.CloseHandle(hProc);
            }
        }

        return (name, path);
    }

    private static bool IsWindowFullscreen(IntPtr hwnd, string procName)
    {
        if (string.Equals(procName, "explorer", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(procName, "SearchHost", StringComparison.OrdinalIgnoreCase))
            return false;

        if (!NativeMethods.GetWindowRect(hwnd, out var rect))
            return false;

        var monitor = NativeMethods.MonitorFromWindow(hwnd, 2 /* MONITOR_DEFAULTTONEAREST */);
        if (monitor == IntPtr.Zero) return false;

        var info = new NativeMethods.MONITORINFO { cbSize = Marshal.SizeOf<NativeMethods.MONITORINFO>() };
        if (!NativeMethods.GetMonitorInfo(monitor, ref info))
            return false;

        bool coversScreen = rect.Left <= info.rcMonitor.Left &&
                            rect.Top <= info.rcMonitor.Top &&
                            rect.Right >= info.rcMonitor.Right &&
                            rect.Bottom >= info.rcMonitor.Bottom;

        if (coversScreen && IsCommonBrowserOrEditor(procName))
            return false;

        return coversScreen;
    }

    public static List<RunningAppInfo> GetRunningDesktopApps()
    {
        var byProcess = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            NativeMethods.EnumWindows((hwnd, _) =>
            {
                if (!NativeMethods.IsWindowVisible(hwnd))
                    return true;

                int len = NativeMethods.GetWindowTextLength(hwnd);
                if (len <= 0)
                    return true;

                var sb = new StringBuilder(len + 1);
                if (NativeMethods.GetWindowText(hwnd, sb, sb.Capacity) <= 0)
                    return true;

                var title = sb.ToString().Trim();
                if (string.IsNullOrEmpty(title))
                    return true;

                NativeMethods.GetWindowThreadProcessId(hwnd, out uint pid);
                if (pid == 0)
                    return true;

                string procName = string.Empty;
                try
                {
                    using var p = Process.GetProcessById((int)pid);
                    procName = p.ProcessName;
                }
                catch { }

                if (string.IsNullOrWhiteSpace(procName))
                    return true;

                if (procName.ToLowerInvariant() is "smartswitcher" or "textinputhost"
                    or "searchhost" or "shellexperiencehost" or "startmenuexperiencehost" or "applicationframehost")
                    return true;

                if (string.Equals(procName, "explorer", StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(title, "Program Manager", StringComparison.OrdinalIgnoreCase))
                    return true;

                if (!byProcess.ContainsKey(procName))
                {
                    byProcess[procName] = title.Length > 42 ? title[..42] + "…" : title;
                }

                return true;
            }, IntPtr.Zero);
        }
        catch { }

        return byProcess
            .Select(kvp => new RunningAppInfo(kvp.Key, kvp.Value))
            .OrderBy(a => a.Title, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    public static bool TryGetCaretScreenPoint(IntPtr topHwnd, out int screenX, out int screenY)
    {
        screenX = 0;
        screenY = 0;

        try
        {
            if (topHwnd == IntPtr.Zero)
                topHwnd = NativeMethods.GetForegroundWindow();
            if (topHwnd == IntPtr.Zero)
                return false;

            var threadId = NativeMethods.GetWindowThreadProcessId(topHwnd, out _);
            var guiInfo = new NativeMethods.GUITHREADINFO { cbSize = Marshal.SizeOf<NativeMethods.GUITHREADINFO>() };
            if (NativeMethods.GetGUIThreadInfo(threadId, ref guiInfo) && guiInfo.hwndCaret != IntPtr.Zero)
            {
                var r = guiInfo.rcCaret;
                if (r.Right > 0 || r.Bottom > 0 || r.Left > 0 || r.Top > 0)
                {
                    var pt = new NativeMethods.POINT { X = r.Right, Y = r.Top };
                    if (NativeMethods.ClientToScreen(guiInfo.hwndCaret, ref pt))
                    {
                        screenX = pt.X;
                        screenY = pt.Y;
                        return true;
                    }
                }
            }

            // UI Automation TextPattern fallback for modern apps (WinUI 3 Notepad, Chromium, Edge, Electron)
            var focused = AutomationElement.FocusedElement;
            if (focused is not null &&
                focused.TryGetCurrentPattern(TextPattern.Pattern, out var patObj) &&
                patObj is TextPattern tp)
            {
                var selection = tp.GetSelection();
                if (selection is { Length: > 0 })
                {
                    var rects = selection[0].GetBoundingRectangles();
                    if (rects is { Length: > 0 })
                    {
                        var r = rects[0];
                        if (!double.IsNaN(r.Left) && !double.IsInfinity(r.Left) &&
                            !double.IsNaN(r.Top) && !double.IsInfinity(r.Top) &&
                            r.Height > 0)
                        {
                            screenX = (int)Math.Round(double.IsInfinity(r.Right) ? r.Left : r.Right);
                            screenY = (int)Math.Round(r.Top);
                            return true;
                        }
                    }
                }
            }
        }
        catch
        {
            // Ignore cross-process UIA/Win32 query timeouts
        }

        return false;
    }

    private static bool IsCommonBrowserOrEditor(string procName) =>
        procName.ToLowerInvariant() is "chrome" or "msedge" or "firefox" or "opera" or "brave" or "vivaldi"
            or "telegram" or "discord" or "slack" or "notepad" or "winword" or "excel"
            or "smartswitcher" or "dotnet";
}
