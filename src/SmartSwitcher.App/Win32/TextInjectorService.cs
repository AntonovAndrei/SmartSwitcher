using System.Runtime.InteropServices;
using SmartSwitcher.Core.Engine;
using SmartSwitcher.Core.Layout;
using SmartSwitcher.Core.Models;
using Microsoft.Win32;

namespace SmartSwitcher.App.Win32;

public sealed class TextInjectorService
{
    public void ExecuteCommand(EngineCommand cmd, IntPtr targetHwnd)
    {
        if (targetHwnd == IntPtr.Zero)
            targetHwnd = NativeMethods.GetForegroundWindow();

        // 1. Delete original characters with Backspace (using hardware scancodes)
        if (cmd.BackspaceCount > 0)
        {
            SendBackspaces(cmd.BackspaceCount);
            Thread.Sleep(18);
        }

        // 2. Switch system keyboard layout reliably (PostMessage + verify + OS hotkey fallback)
        if (cmd.SwitchSystemLayout && cmd.ToLayout != KeyboardLayout.Unknown)
        {
            SwitchWindowLayout(targetHwnd, cmd.ToLayout);
        }

        // 2.5 Turn off accidental CapsLock if requested
        if (cmd.TurnOffCapsLock && (NativeMethods.GetKeyState(NativeMethods.VK_CAPITAL) & 0x0001) != 0)
        {
            var capsInputs = new[]
            {
                MakeVkInput((ushort)NativeMethods.VK_CAPITAL, keyUp: false),
                MakeVkInput((ushort)NativeMethods.VK_CAPITAL, keyUp: true)
            };
            NativeMethods.SendInput((uint)capsInputs.Length, capsInputs, Marshal.SizeOf<NativeMethods.INPUT>());
            Thread.Sleep(8);
        }

        // 3. Inject replacement text via Unicode SendInput
        if (!string.IsNullOrEmpty(cmd.ReplacementText))
        {
            SendUnicodeString(cmd.ReplacementText);
        }
    }

    public bool SwitchWindowLayout(IntPtr topHwnd, KeyboardLayout targetLayout)
    {
        if (targetLayout == KeyboardLayout.Unknown)
            return false;

        if (topHwnd == IntPtr.Zero)
            topHwnd = NativeMethods.GetForegroundWindow();

        if (topHwnd == IntPtr.Zero)
            return false;

        if (ActiveWindowService.GetWindowLayout(topHwnd) == targetLayout)
            return true;

        var hkl = ActiveWindowService.FindSystemHkl(targetLayout);
        var focusHwnd = ActiveWindowService.GetFocusWindow(topHwnd);

        // Strategy 1: Post WM_INPUTLANGCHANGEREQUEST to focus child AND top-level window
        if (focusHwnd != IntPtr.Zero && focusHwnd != topHwnd)
            NativeMethods.PostMessage(focusHwnd, NativeMethods.WM_INPUTLANGCHANGEREQUEST, IntPtr.Zero, hkl);

        NativeMethods.PostMessage(topHwnd, NativeMethods.WM_INPUTLANGCHANGEREQUEST, IntPtr.Zero, hkl);

        if (WaitForLayout(topHwnd, targetLayout, timeoutMs: 20))
            return true;

        // Strategy 2: Fallback for WinUI 3 / TSF / Chromium / UWP windows that ignore WM_INPUTLANGCHANGEREQUEST
        string toggleMode = ReadOsToggleHotkey();
        DiagnosticLog.Write($"Layout PostMessage fallback triggered (target={targetLayout}, toggleMode={toggleMode})");

        for (int attempt = 0; attempt < 2; attempt++)
        {
            if (toggleMode == "2")
                SendKeyChord(NativeMethods.VK_LCONTROL, NativeMethods.VK_LSHIFT, 10, 18, 10);
            else if (toggleMode == "1")
                SendKeyChord(NativeMethods.VK_LMENU, NativeMethods.VK_LSHIFT, 10, 18, 10);
            else
                SendKeyChord(NativeMethods.VK_LWIN, NativeMethods.VK_SPACE, 10, 18, 10);

            if (WaitForLayout(topHwnd, targetLayout, timeoutMs: 55))
                return true;

            // If Alt+Shift or Ctrl+Shift didn't move it (e.g. disabled or intercepted), try Win+Space
            if (attempt == 0 && toggleMode is "1" or "2")
            {
                SendKeyChord(NativeMethods.VK_LWIN, NativeMethods.VK_SPACE, 10, 18, 10);
                if (WaitForLayout(topHwnd, targetLayout, timeoutMs: 60))
                    return true;
            }
        }

        DiagnosticLog.Write($"Warning: could not verify layout switch to {targetLayout} for hwnd={topHwnd}");
        return false;
    }

    private static bool WaitForLayout(IntPtr topHwnd, KeyboardLayout targetLayout, int timeoutMs)
    {
        int elapsed = 0;
        while (elapsed <= timeoutMs)
        {
            if (ActiveWindowService.GetWindowLayout(topHwnd) == targetLayout)
                return true;

            Thread.Sleep(5);
            elapsed += 5;
        }
        return false;
    }

    private static string ReadOsToggleHotkey()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Keyboard Layout\Toggle", writable: false);
            var val = key?.GetValue("Hotkey")?.ToString();
            if (!string.IsNullOrEmpty(val))
                return val;
        }
        catch { }

        // Default Windows setting when value is omitted: 1 (Alt+Shift) + Win+Space always available
        return "1";
    }

    /// <summary>
    /// Attempts to convert currently selected text in the active window using the clipboard,
    /// preserving whatever was previously in the user's clipboard.
    /// Returns null if no text was selected.
    /// </summary>
    public (string Original, string Converted, KeyboardLayout From, KeyboardLayout To)? TryConvertSelection(IntPtr targetHwnd)
    {
        string? resultOriginal = null;
        string? resultConverted = null;
        KeyboardLayout from = KeyboardLayout.Unknown;
        KeyboardLayout to = KeyboardLayout.Unknown;

        var done = new ManualResetEventSlim(false);

        var staThread = new Thread(() =>
        {
            try
            {
                string? savedText = null;
                bool hadText = false;
                try
                {
                    if (System.Windows.Forms.Clipboard.ContainsText())
                    {
                        savedText = System.Windows.Forms.Clipboard.GetText();
                        hadText = true;
                    }
                }
                catch { }

                var sentinel = $"__SMARTSWITCHER_SENTINEL_{Guid.NewGuid():N}__";
                try { System.Windows.Forms.Clipboard.SetText(sentinel); } catch { }

                ReleaseModifiers();
                Thread.Sleep(25);
                SendCtrlKey((ushort)'C');
                Thread.Sleep(120);

                string? copied = null;
                try
                {
                    if (System.Windows.Forms.Clipboard.ContainsText())
                        copied = System.Windows.Forms.Clipboard.GetText();
                }
                catch { }

                if (!string.IsNullOrEmpty(copied) && copied != sentinel)
                {
                    var (converted, f, t) = LayoutMapper.AutoConvertSelection(copied);
                    if (!string.Equals(converted, copied, StringComparison.Ordinal))
                    {
                        resultOriginal = copied;
                        resultConverted = converted;
                        from = f;
                        to = t;

                        try { System.Windows.Forms.Clipboard.SetText(converted); } catch { }
                        Thread.Sleep(35);

                        SwitchWindowLayout(targetHwnd, t);
                        SendCtrlKey((ushort)'V');
                        Thread.Sleep(160);
                    }
                }

                try
                {
                    if (hadText && savedText is not null)
                        System.Windows.Forms.Clipboard.SetText(savedText);
                    else
                        System.Windows.Forms.Clipboard.Clear();
                }
                catch { }
            }
            catch
            {
                // Ignore clipboard contention
            }
            finally
            {
                done.Set();
            }
        });

        staThread.SetApartmentState(ApartmentState.STA);
        staThread.IsBackground = true;
        staThread.Start();
        done.Wait(900);

        if (resultOriginal is not null && resultConverted is not null)
            return (resultOriginal, resultConverted, from, to);

        return null;
    }

    /// <summary>
    /// Cycles letter casing (lower -> Sentence -> UPPER) on currently selected text while preserving clipboard.
    /// </summary>
    public (string Original, string Converted)? TryCycleSelectionCase(IntPtr targetHwnd)
    {
        string? resultOriginal = null;
        string? resultConverted = null;

        var done = new ManualResetEventSlim(false);
        var staThread = new Thread(() =>
        {
            try
            {
                string? savedText = null;
                bool hadText = false;
                try
                {
                    if (System.Windows.Forms.Clipboard.ContainsText())
                    {
                        savedText = System.Windows.Forms.Clipboard.GetText();
                        hadText = true;
                    }
                }
                catch { }

                var sentinel = $"__SMARTSWITCHER_CASE_{Guid.NewGuid():N}__";
                try { System.Windows.Forms.Clipboard.SetText(sentinel); } catch { }

                ReleaseModifiers(includeNonShift: true);
                Thread.Sleep(30);
                SendCtrlKey((ushort)'C');
                Thread.Sleep(125);

                string? copied = null;
                try
                {
                    if (System.Windows.Forms.Clipboard.ContainsText())
                        copied = System.Windows.Forms.Clipboard.GetText();
                }
                catch { }

                if (!string.IsNullOrEmpty(copied) && copied != sentinel)
                {
                    var converted = CaseAndCapsEngine.CycleCase(copied);
                    if (!string.Equals(converted, copied, StringComparison.Ordinal))
                    {
                        resultOriginal = copied;
                        resultConverted = converted;

                        try { System.Windows.Forms.Clipboard.SetText(converted); } catch { }
                        Thread.Sleep(35);
                        SendCtrlKey((ushort)'V');
                        Thread.Sleep(160);
                    }
                }

                try
                {
                    if (hadText && savedText is not null)
                        System.Windows.Forms.Clipboard.SetText(savedText);
                    else
                        System.Windows.Forms.Clipboard.Clear();
                }
                catch { }
            }
            catch { }
            finally
            {
                done.Set();
            }
        });

        staThread.SetApartmentState(ApartmentState.STA);
        staThread.IsBackground = true;
        staThread.Start();
        done.Wait(950);

        if (resultOriginal is not null && resultConverted is not null)
            return (resultOriginal, resultConverted);

        return null;
    }

    public static void ReplayHardwareKey(uint vkCode, uint scanCode, bool shiftDown)
    {
        var inputs = new List<NativeMethods.INPUT>(4);
        if (shiftDown)
            inputs.Add(MakeVkInput(NativeMethods.VK_LSHIFT, keyUp: false, extraInfo: IntPtr.Zero));

        inputs.Add(new NativeMethods.INPUT
        {
            type = NativeMethods.INPUT_KEYBOARD,
            u = new NativeMethods.INPUTUNION
            {
                ki = new NativeMethods.KEYBDINPUT
                {
                    wVk = (ushort)vkCode,
                    wScan = (ushort)(scanCode != 0 ? scanCode : NativeMethods.MapVirtualKey(vkCode, NativeMethods.MAPVK_VK_TO_VSC)),
                    dwFlags = 0,
                    dwExtraInfo = IntPtr.Zero
                }
            }
        });

        inputs.Add(new NativeMethods.INPUT
        {
            type = NativeMethods.INPUT_KEYBOARD,
            u = new NativeMethods.INPUTUNION
            {
                ki = new NativeMethods.KEYBDINPUT
                {
                    wVk = (ushort)vkCode,
                    wScan = (ushort)(scanCode != 0 ? scanCode : NativeMethods.MapVirtualKey(vkCode, NativeMethods.MAPVK_VK_TO_VSC)),
                    dwFlags = NativeMethods.KEYEVENTF_KEYUP,
                    dwExtraInfo = IntPtr.Zero
                }
            }
        });

        if (shiftDown)
            inputs.Add(MakeVkInput(NativeMethods.VK_LSHIFT, keyUp: true, extraInfo: IntPtr.Zero));

        var arr = inputs.ToArray();
        NativeMethods.SendInput((uint)arr.Length, arr, Marshal.SizeOf<NativeMethods.INPUT>());
    }

    private static void SendBackspaces(int count)
    {
        ushort scan = (ushort)NativeMethods.MapVirtualKey(NativeMethods.VK_BACK, NativeMethods.MAPVK_VK_TO_VSC);
        var inputs = new NativeMethods.INPUT[count * 2];
        for (int i = 0; i < count; i++)
        {
            inputs[i * 2] = MakeVkInput(NativeMethods.VK_BACK, keyUp: false, scan: scan);
            inputs[i * 2 + 1] = MakeVkInput(NativeMethods.VK_BACK, keyUp: true, scan: scan);
        }

        NativeMethods.SendInput((uint)inputs.Length, inputs, Marshal.SizeOf<NativeMethods.INPUT>());
    }

    private static void SendUnicodeString(string text)
    {
        var inputs = new List<NativeMethods.INPUT>(text.Length * 2);
        foreach (char ch in text)
        {
            if (ch == '\r' || ch == '\n')
            {
                ushort scan = (ushort)NativeMethods.MapVirtualKey(NativeMethods.VK_RETURN, NativeMethods.MAPVK_VK_TO_VSC);
                inputs.Add(MakeVkInput(NativeMethods.VK_RETURN, keyUp: false, scan: scan));
                inputs.Add(MakeVkInput(NativeMethods.VK_RETURN, keyUp: true, scan: scan));
                continue;
            }

            if (ch == '\t')
            {
                ushort scan = (ushort)NativeMethods.MapVirtualKey(NativeMethods.VK_TAB, NativeMethods.MAPVK_VK_TO_VSC);
                inputs.Add(MakeVkInput(NativeMethods.VK_TAB, keyUp: false, scan: scan));
                inputs.Add(MakeVkInput(NativeMethods.VK_TAB, keyUp: true, scan: scan));
                continue;
            }

            inputs.Add(new NativeMethods.INPUT
            {
                type = NativeMethods.INPUT_KEYBOARD,
                u = new NativeMethods.INPUTUNION
                {
                    ki = new NativeMethods.KEYBDINPUT
                    {
                        wVk = 0,
                        wScan = ch,
                        dwFlags = NativeMethods.KEYEVENTF_UNICODE,
                        dwExtraInfo = NativeMethods.INJECTED_EXTRA_INFO
                    }
                }
            });

            inputs.Add(new NativeMethods.INPUT
            {
                type = NativeMethods.INPUT_KEYBOARD,
                u = new NativeMethods.INPUTUNION
                {
                    ki = new NativeMethods.KEYBDINPUT
                    {
                        wVk = 0,
                        wScan = ch,
                        dwFlags = NativeMethods.KEYEVENTF_UNICODE | NativeMethods.KEYEVENTF_KEYUP,
                        dwExtraInfo = NativeMethods.INJECTED_EXTRA_INFO
                    }
                }
            });
        }

        if (inputs.Count > 0)
        {
            var arr = inputs.ToArray();
            NativeMethods.SendInput((uint)arr.Length, arr, Marshal.SizeOf<NativeMethods.INPUT>());
        }
    }

    private static void SendKeyChord(ushort modVk, ushort keyVk, int preMs = 15, int holdMs = 25, int postMs = 15)
    {
        var modDown = new[] { MakeVkInput(modVk, keyUp: false) };
        var keyDown = new[] { MakeVkInput(keyVk, keyUp: false) };
        var keyUp = new[] { MakeVkInput(keyVk, keyUp: true) };
        var modUp = new[] { MakeVkInput(modVk, keyUp: true) };
        int sz = Marshal.SizeOf<NativeMethods.INPUT>();

        NativeMethods.SendInput(1, modDown, sz);
        Thread.Sleep(preMs);
        NativeMethods.SendInput(1, keyDown, sz);
        Thread.Sleep(holdMs);
        NativeMethods.SendInput(1, keyUp, sz);
        Thread.Sleep(postMs);
        NativeMethods.SendInput(1, modUp, sz);
    }

    private static void SendCtrlKey(ushort vk) => SendKeyChord(NativeMethods.VK_LCONTROL, vk);

    private static void ReleaseModifiers(bool includeNonShift = false)
    {
        var inputs = new List<NativeMethods.INPUT>(10)
        {
            MakeVkInput(NativeMethods.VK_LSHIFT, keyUp: true),
            MakeVkInput(NativeMethods.VK_RSHIFT, keyUp: true),
            MakeVkInput(NativeMethods.VK_SHIFT, keyUp: true)
        };

        if (includeNonShift)
        {
            foreach (ushort modVk in new ushort[]
            {
                NativeMethods.VK_LMENU, NativeMethods.VK_RMENU, NativeMethods.VK_MENU,
                NativeMethods.VK_LCONTROL, NativeMethods.VK_RCONTROL, NativeMethods.VK_CONTROL,
                NativeMethods.VK_LWIN, NativeMethods.VK_RWIN
            })
            {
                if ((NativeMethods.GetAsyncKeyState(modVk) & 0x8000) != 0)
                    inputs.Add(MakeVkInput(modVk, keyUp: true));
            }
        }

        var arr = inputs.ToArray();
        NativeMethods.SendInput((uint)arr.Length, arr, Marshal.SizeOf<NativeMethods.INPUT>());
    }

    private static NativeMethods.INPUT MakeVkInput(ushort vk, bool keyUp, ushort? scan = null, IntPtr? extraInfo = null) =>
        new()
        {
            type = NativeMethods.INPUT_KEYBOARD,
            u = new NativeMethods.INPUTUNION
            {
                ki = new NativeMethods.KEYBDINPUT
                {
                    wVk = vk,
                    wScan = scan ?? (ushort)NativeMethods.MapVirtualKey(vk, NativeMethods.MAPVK_VK_TO_VSC),
                    dwFlags = keyUp ? NativeMethods.KEYEVENTF_KEYUP : 0,
                    dwExtraInfo = extraInfo ?? NativeMethods.INJECTED_EXTRA_INFO
                }
            }
        };
}
