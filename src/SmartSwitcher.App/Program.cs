using System.IO;
using SmartSwitcher.App.Components;
using SmartSwitcher.App.Store;
using SmartSwitcher.App.Win32;
using SmartSwitcher.Core.Engine;
using SmartSwitcher.Core.Services;
using Fluxor;
using Microsoft.Extensions.DependencyInjection;
using Photino.Blazor;

namespace SmartSwitcher.App;

public static class Program
{
    private const string MutexName = "Global\\SmartSwitcher_SingleInstance";
    private const string WakeEventName = "Global\\SmartSwitcher_ShowWindowEvent";
    private static bool _allowClose;
    private static volatile bool _userRequestedShow;
    private static volatile bool _hiddenAfterBoot;

    [STAThread]
    public static void Main(string[] args)
    {
        Directory.SetCurrentDirectory(AppContext.BaseDirectory);
        System.Windows.Forms.Application.SetHighDpiMode(System.Windows.Forms.HighDpiMode.PerMonitorV2);

        using var mutex = new Mutex(true, MutexName, out bool createdNew);
        using var wakeEvent = new EventWaitHandle(false, EventResetMode.AutoReset, WakeEventName);

        if (!createdNew)
        {
            // Bring already-running SmartSwitcher window to front
            try { wakeEvent.Set(); } catch { }
            return;
        }

        var settingsStore = new SettingsStore();
        var initialSettings = settingsStore.Load();
        var dictionaries = new DictionaryProvider();
        var engine = new SwitcherEngine(initialSettings, dictionaries);
        var windowService = new ActiveWindowService();
        var injector = new TextInjectorService();
        var soundService = new SoundService();
        var hookService = new KeyboardMouseHookService(engine, windowService, injector, soundService);
        var toastService = new AtelierToastService();
        var trayService = new TrayIconService(toastService);
        var caretBadgeService = new CaretBadgeService();
        var fileDialogService = new ConfigFileDialogService();
        var runtimeBridge = new SwitcherRuntimeBridge(hookService, trayService, caretBadgeService, toastService, engine, settingsStore);

        var builder = PhotinoBlazorAppBuilder.CreateDefault(args);

        builder.Services.AddFluxor(o => o.ScanAssemblies(typeof(Program).Assembly));

        builder.Services.AddSingleton(settingsStore);
        builder.Services.AddSingleton(dictionaries);
        builder.Services.AddSingleton(engine);
        builder.Services.AddSingleton(windowService);
        builder.Services.AddSingleton(injector);
        builder.Services.AddSingleton(soundService);
        builder.Services.AddSingleton(hookService);
        builder.Services.AddSingleton(toastService);
        builder.Services.AddSingleton(trayService);
        builder.Services.AddSingleton(caretBadgeService);
        builder.Services.AddSingleton(fileDialogService);
        builder.Services.AddSingleton(runtimeBridge);

        builder.RootComponents.Add<Components.App>("app");

        var app = builder.Build();

        // Compact tray-utility window tailored to Claude Atelier popover proportions & system DPI
        double dpiScale = NativeMethods.GetSystemDpiScale();
        int initW = (int)Math.Round(424 * dpiScale);
        int initH = (int)Math.Round(592 * dpiScale);
        int minW = (int)Math.Round(404 * dpiScale);
        int minH = (int)Math.Round(556 * dpiScale);
        DiagnosticLog.Write($"Window DPI scale={dpiScale:0.00}, size={initW}x{initH}");

        app.MainWindow
            .SetTitle("SmartSwitcher")
            .SetSize(initW, initH)
            .SetMinSize(minW, minH)
            .Center();

        var iconPath = Path.Combine(AppContext.BaseDirectory, "Resources", "app.ico");
        if (File.Exists(iconPath))
            app.MainWindow.SetIconFile(iconPath);

        static void MakeOpaqueNormalWindow(IntPtr hwnd)
        {
            if (hwnd == IntPtr.Zero) return;
            int ex = NativeMethods.GetWindowLong(hwnd, NativeMethods.GWL_EXSTYLE);
            if ((ex & NativeMethods.WS_EX_LAYERED) != 0)
                NativeMethods.SetLayeredWindowAttributes(hwnd, 0, 255, NativeMethods.LWA_ALPHA);

            int cleaned = ex & ~(NativeMethods.WS_EX_TOOLWINDOW | NativeMethods.WS_EX_LAYERED);
            if (cleaned != ex)
                NativeMethods.SetWindowLong(hwnd, NativeMethods.GWL_EXSTYLE, cleaned);
        }

        void ShowMainWindow()
        {
            _userRequestedShow = true;

            void RestoreUi()
            {
                var hwnd = app.MainWindow.WindowHandle;
                if (hwnd == IntPtr.Zero) return;

                MakeOpaqueNormalWindow(hwnd);
                WindowThemeHelper.AttachWindow(hwnd, engine.Settings);
                NativeMethods.ShowWindow(hwnd, NativeMethods.SW_RESTORE);
                NativeMethods.ShowWindow(hwnd, NativeMethods.SW_SHOW);
                NativeMethods.EnumChildWindows(hwnd, (child, _) =>
                {
                    if (!NativeMethods.IsWindowVisible(child))
                        NativeMethods.ShowWindow(child, NativeMethods.SW_SHOW);
                    return true;
                }, IntPtr.Zero);

                NativeMethods.PostMessage(hwnd, NativeMethods.WM_SHOWWINDOW, new IntPtr(1), IntPtr.Zero);

                var sz = app.MainWindow.Size;
                if (sz.Width > 0 && sz.Height > 0)
                {
                    app.MainWindow.SetSize(sz.Width + 1, sz.Height);
                    app.MainWindow.SetSize(sz.Width, sz.Height);
                }

                NativeMethods.InvalidateRect(hwnd, IntPtr.Zero, true);
                NativeMethods.UpdateWindow(hwnd);
                NativeMethods.SetForegroundWindow(hwnd);
            }

            try
            {
                app.MainWindow.Invoke(RestoreUi);
            }
            catch
            {
                RestoreUi();
            }
        }

        using var wakeCts = new CancellationTokenSource();
        var wakeThread = new Thread(() =>
        {
            var handles = new WaitHandle[] { wakeEvent, wakeCts.Token.WaitHandle };
            while (WaitHandle.WaitAny(handles) == 0)
            {
                ShowMainWindow();
            }
        })
        { IsBackground = true, Name = "SmartSwitcher.WakeListener" };
        wakeThread.Start();

        app.MainWindow.RegisterWindowClosingHandler((_, _) =>
        {
            if (_allowClose) return false;
            var hwnd = app.MainWindow.WindowHandle;
            if (hwnd != IntPtr.Zero)
            {
                NativeMethods.ShowWindow(hwnd, NativeMethods.SW_HIDE);
            }
            return true;
        });

        trayService.OnOpenRequested += ShowMainWindow;

        trayService.OnExitRequested += () =>
        {
            _allowClose = true;
            wakeCts.Cancel();
            hookService.Dispose();
            caretBadgeService.Dispose();
            trayService.Dispose();
            toastService.Dispose();
            runtimeBridge.Dispose();
            app.MainWindow.Close();
        };

        hookService.Start();
        toastService.Start(initialSettings);
        trayService.Start(initialSettings);
        caretBadgeService.Start(initialSettings);
        runtimeBridge.InitializeBackground();

        bool startMinimized = args.Contains("--minimized", StringComparer.OrdinalIgnoreCase)
                              || initialSettings.StartMinimizedToTray;
        System.Threading.Timer? bootHideFallbackTimer = null;
        if (startMinimized)
        {
            void HideAfterUiReady()
            {
                if (_hiddenAfterBoot || _userRequestedShow) return;
                _hiddenAfterBoot = true;
                try
                {
                    app.MainWindow.Invoke(() =>
                    {
                        if (_userRequestedShow) return;
                        var hwnd = app.MainWindow.WindowHandle;
                        if (hwnd == IntPtr.Zero) return;
                        NativeMethods.ShowWindow(hwnd, NativeMethods.SW_HIDE);
                        MakeOpaqueNormalWindow(hwnd);
                    });
                }
                catch { }
            }

            app.MainWindow.RegisterWindowCreatedHandler((_, _) =>
            {
                var hwnd = app.MainWindow.WindowHandle;
                if (hwnd != IntPtr.Zero)
                {
                    WindowThemeHelper.AttachWindow(hwnd, engine.Settings);
                    if (!_userRequestedShow)
                    {
                        int ex = NativeMethods.GetWindowLong(hwnd, NativeMethods.GWL_EXSTYLE);
                        NativeMethods.SetWindowLong(hwnd, NativeMethods.GWL_EXSTYLE, ex | NativeMethods.WS_EX_TOOLWINDOW | NativeMethods.WS_EX_LAYERED);
                        NativeMethods.SetLayeredWindowAttributes(hwnd, 0, 0, NativeMethods.LWA_ALPHA);
                    }
                }
            });

            runtimeBridge.OnUiReady += () =>
            {
                _ = Task.Delay(120).ContinueWith(_ => HideAfterUiReady());
            };

            bootHideFallbackTimer = new System.Threading.Timer(_ => HideAfterUiReady(), null, 2500, Timeout.Infinite);
        }

        else
        {
            app.MainWindow.RegisterWindowCreatedHandler((_, _) =>
            {
                WindowThemeHelper.AttachWindow(app.MainWindow.WindowHandle, engine.Settings);
            });
        }

        AppDomain.CurrentDomain.UnhandledException += (_, error) =>
        {
            DiagnosticLog.Write($"UnhandledException: {error.ExceptionObject}");
        };

        try
        {
            app.Run();
        }
        finally
        {
            bootHideFallbackTimer?.Dispose();
            wakeCts.Cancel();
            hookService.Dispose();
            caretBadgeService.Dispose();
            trayService.Dispose();
            toastService.Dispose();
            runtimeBridge.Dispose();
        }
    }
}
