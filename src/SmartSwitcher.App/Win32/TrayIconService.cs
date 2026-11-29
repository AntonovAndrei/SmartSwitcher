using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;
using SmartSwitcher.App.Theme;
using SmartSwitcher.Core.Models;

namespace SmartSwitcher.App.Win32;

/// <summary>
/// Native Windows system tray icon running on a dedicated STA WinForms thread.
/// Dynamically renders palette-synced SmartSwitcher РУ / EN / || icons and wires quick toggles.
/// </summary>
public sealed class TrayIconService : IDisposable
{
    private readonly AtelierToastService _toastService;
    private Thread? _trayThread;
    private NotifyIcon? _notifyIcon;
    private ToolStripMenuItem? _autoSwitchItem;
    private ToolStripMenuItem? _tricksItem;
    private ToolStripMenuItem? _yoItem;
    private ToolStripMenuItem? _caretItem;
    private ToolStripMenuItem? _soundItem;
    private ToolStripMenuItem? _pauseItem;
    private SynchronizationContext? _uiSyncContext;
    private readonly ManualResetEventSlim _ready = new(false);

    private Icon? _ruIcon;
    private Icon? _enIcon;
    private Icon? _pausedIcon;
    private string _activePaletteId = string.Empty;
    private bool _activeDarkMode;
    private KeyboardLayout _currentLayout = KeyboardLayout.English;
    private bool _isPaused;
    private bool _disposed;

    public event Action? OnOpenRequested;
    public event Action? OnTogglePauseRequested;
    public event Action<string, bool>? OnQuickToggleRequested;
    public event Action? OnExitRequested;

    public TrayIconService(AtelierToastService toastService)
    {
        _toastService = toastService;
    }

    public void Start(AppSettings initialSettings)
    {
        if (_trayThread is not null) return;

        _trayThread = new Thread(() =>
        {
            try
            {
                Application.EnableVisualStyles();

                RebuildIconsForTheme(initialSettings.PaletteId, initialSettings.DarkMode);

                var menu = new ContextMenuStrip();

                var openItem = new ToolStripMenuItem("Открыть SmartSwitcher");
                openItem.Font = new Font(openItem.Font, FontStyle.Bold);
                openItem.Click += (_, _) => OnOpenRequested?.Invoke();

                _pauseItem = new ToolStripMenuItem("Приостановить (LShift + RShift)");
                _pauseItem.Click += (_, _) => OnTogglePauseRequested?.Invoke();

                _autoSwitchItem = new ToolStripMenuItem("Автопереключение")
                {
                    Checked = initialSettings.AutoSwitchEnabled,
                    CheckOnClick = true
                };
                _autoSwitchItem.Click += (_, _) => OnQuickToggleRequested?.Invoke("AutoSwitch", _autoSwitchItem.Checked);

                _tricksItem = new ToolStripMenuItem("Опечатки и CapsLock")
                {
                    Checked = initialSettings.SmartTricksEnabled || initialSettings.TypoCorrectionEnabled || initialSettings.AutoFixCapsLockEnabled,
                    CheckOnClick = true
                };
                _tricksItem.Click += (_, _) => OnQuickToggleRequested?.Invoke("TricksAndTypos", _tricksItem.Checked);

                _yoItem = new ToolStripMenuItem("Ёфикатор (е → ё)")
                {
                    Checked = initialSettings.YoFicatorEnabled,
                    CheckOnClick = true
                };
                _yoItem.Click += (_, _) => OnQuickToggleRequested?.Invoke("YoFicator", _yoItem.Checked);

                _caretItem = new ToolStripMenuItem("Флажок у курсора")
                {
                    Checked = initialSettings.CaretBadgeEnabled,
                    CheckOnClick = true
                };
                _caretItem.Click += (_, _) => OnQuickToggleRequested?.Invoke("CaretBadge", _caretItem.Checked);

                _soundItem = new ToolStripMenuItem("Звуковые эффекты")
                {
                    Checked = initialSettings.SoundEnabled,
                    CheckOnClick = true
                };
                _soundItem.Click += (_, _) => OnQuickToggleRequested?.Invoke("Sound", _soundItem.Checked);

                var exitItem = new ToolStripMenuItem("Выход");
                exitItem.Click += (_, _) => OnExitRequested?.Invoke();

                menu.Items.Add(openItem);
                menu.Items.Add(_pauseItem);
                menu.Items.Add(new ToolStripSeparator());
                menu.Items.Add(_autoSwitchItem);
                menu.Items.Add(_tricksItem);
                menu.Items.Add(_yoItem);
                menu.Items.Add(_caretItem);
                menu.Items.Add(_soundItem);
                menu.Items.Add(new ToolStripSeparator());
                menu.Items.Add(exitItem);

                _notifyIcon = new NotifyIcon
                {
                    Icon = _enIcon,
                    Text = "SmartSwitcher — Активен (EN)",
                    ContextMenuStrip = menu,
                    Visible = true
                };

                _notifyIcon.DoubleClick += (_, _) => OnOpenRequested?.Invoke();
                _notifyIcon.MouseClick += (_, e) =>
                {
                    if (e.Button == MouseButtons.Left)
                        OnOpenRequested?.Invoke();
                };

                _uiSyncContext = new WindowsFormsSynchronizationContext();
                DiagnosticLog.Write("TrayIconService initialized and NotifyIcon visible.");
                _ready.Set();
                Application.Run();

                _notifyIcon.Visible = false;
                _notifyIcon.Dispose();
            }
            catch (Exception ex)
            {
                DiagnosticLog.Write($"TrayIconService error: {ex}");
                _ready.Set();
            }
        });

        _trayThread.SetApartmentState(ApartmentState.STA);
        _trayThread.IsBackground = true;
        _trayThread.Name = "SmartSwitcher.TrayThread";
        _trayThread.Start();
        _ready.Wait(3000);
    }

    public void UpdateState(KeyboardLayout layout, bool isPaused, AppSettings? settings = null)
    {
        if (_disposed) return;

        var effectiveLayout = layout != KeyboardLayout.Unknown ? layout : _currentLayout;
        _currentLayout = effectiveLayout;
        _isPaused = isPaused;

        _uiSyncContext?.Post(_ =>
        {
            if (_notifyIcon is null) return;

            if (settings is not null &&
                (!string.Equals(_activePaletteId, settings.PaletteId, StringComparison.OrdinalIgnoreCase) ||
                 _activeDarkMode != settings.DarkMode))
            {
                RebuildIconsForTheme(settings.PaletteId, settings.DarkMode);
            }

            if (_isPaused)
            {
                _notifyIcon.Icon = _pausedIcon;
                _notifyIcon.Text = "SmartSwitcher — На паузе";
            }
            else
            {
                _notifyIcon.Icon = _currentLayout == KeyboardLayout.Russian ? _ruIcon : _enIcon;
                var langLabel = _currentLayout == KeyboardLayout.Russian ? "РУ" : "EN";
                _notifyIcon.Text = $"SmartSwitcher — Активен ({langLabel})";
            }

            if (_pauseItem is not null)
            {
                _pauseItem.Text = _isPaused
                    ? "Возобновить (LShift + RShift)"
                    : "Приостановить (LShift + RShift)";
            }

            if (settings is not null)
            {
                if (_autoSwitchItem is not null) _autoSwitchItem.Checked = settings.AutoSwitchEnabled;
                if (_tricksItem is not null) _tricksItem.Checked = settings.SmartTricksEnabled || settings.TypoCorrectionEnabled || settings.AutoFixCapsLockEnabled;
                if (_yoItem is not null) _yoItem.Checked = settings.YoFicatorEnabled;
                if (_caretItem is not null) _caretItem.Checked = settings.CaretBadgeEnabled;
                if (_soundItem is not null) _soundItem.Checked = settings.SoundEnabled;
            }
        }, null);
    }

    public void ShowNotification(string title, string message, ToolTipIcon icon = ToolTipIcon.Info)
    {
        if (_disposed) return;

        DiagnosticLog.Write($"Tray notification requested: {title} — {message}");
        bool isWarning = icon == ToolTipIcon.Warning;
        _toastService.Show(title, message, isWarning: isWarning, badgeText: isWarning ? "Пауза" : "Активен");
    }

    private void RebuildIconsForTheme(string? paletteId, bool darkMode)
    {
        _activePaletteId = paletteId ?? "marigold";
        _activeDarkMode = darkMode;

        var tokens = PaletteCatalog.GetTokens(_activePaletteId, _activeDarkMode);
        var ruBg = PaletteCatalog.ParseHex(tokens.RuColor);
        var ruFg = PaletteCatalog.ParseHex(tokens.PrimaryText);
        var enBg = PaletteCatalog.ParseHex(tokens.EnColor);
        var enFg = PaletteCatalog.ParseHex(tokens.SecondaryText);
        var pauseBg = Color.FromArgb(113, 113, 122);

        var oldRu = _ruIcon;
        var oldEn = _enIcon;
        var oldPaused = _pausedIcon;

        _ruIcon = CreateBadgeIcon("РУ", ruBg, ruFg);
        _enIcon = CreateBadgeIcon("EN", enBg, enFg);
        _pausedIcon = CreateBadgeIcon("||", pauseBg, Color.White);

        if (_notifyIcon is not null)
        {
            _notifyIcon.Icon = _isPaused
                ? _pausedIcon
                : (_currentLayout == KeyboardLayout.Russian ? _ruIcon : _enIcon);
        }

        oldRu?.Dispose();
        oldEn?.Dispose();
        oldPaused?.Dispose();
    }

    private static Icon CreateBadgeIcon(string label, Color bgColor, Color fgColor)
    {
        using var bmp = new Bitmap(32, 32);
        using var g = Graphics.FromImage(bmp);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
        g.Clear(Color.Transparent);

        using var brush = new SolidBrush(bgColor);
        using var path = RoundedRect(new Rectangle(1, 1, 30, 30), 8);
        g.FillPath(brush, path);

        using var font = new Font("Segoe UI", 11f, FontStyle.Bold, GraphicsUnit.Point);
        using var textBrush = new SolidBrush(fgColor);
        using var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
        g.DrawString(label, font, textBrush, new RectangleF(0, 1, 32, 31), sf);

        IntPtr hIcon = bmp.GetHicon();
        try
        {
            using var tmp = Icon.FromHandle(hIcon);
            return (Icon)tmp.Clone();
        }
        finally
        {
            NativeMethods.DestroyIcon(hIcon);
        }
    }

    private static GraphicsPath RoundedRect(Rectangle bounds, int radius)
    {
        int d = radius * 2;
        var path = new GraphicsPath();
        path.AddArc(bounds.X, bounds.Y, d, d, 180, 90);
        path.AddArc(bounds.Right - d, bounds.Y, d, d, 270, 90);
        path.AddArc(bounds.Right - d, bounds.Bottom - d, d, d, 0, 90);
        path.AddArc(bounds.X, bounds.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _uiSyncContext?.Post(_ => Application.ExitThread(), null);
        _ruIcon?.Dispose();
        _enIcon?.Dispose();
        _pausedIcon?.Dispose();
    }
}
