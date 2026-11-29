using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Windows.Forms;
using SmartSwitcher.App.Theme;
using SmartSwitcher.Core.Models;

namespace SmartSwitcher.App.Win32;

public enum CaretActivityKind
{
    LayoutChanged,
    FocusChanged,
    Typing
}

/// <summary>
/// Non-activating 32-bit per-pixel alpha РУ / EN indicator anchored near the active text caret.
/// Shows briefly on layout switch or editor focus change, never hovers permanently while typing,
/// and eliminates TransparencyKey magenta halos completely via UpdateLayeredWindow.
/// </summary>
public sealed class CaretBadgeService : IDisposable
{
    private const int CanvasWidth = 42;
    private const int CanvasHeight = 28;
    private const int PillWidth = 32;
    private const int PillHeight = 19;
    private const int PillOffsetX = 5;
    private const int PillOffsetY = 3;

    private const int HoldLayoutMs = 1100;
    private const int HoldFocusMs = 900;
    private const int FadeIntervalMs = 20;
    private const int FadeSteps = 8;

    private Thread? _uiThread;
    private SynchronizationContext? _syncContext;
    private readonly ManualResetEventSlim _ready = new(false);
    private CaretBadgeForm? _form;

    private System.Windows.Forms.Timer? _holdTimer;
    private System.Windows.Forms.Timer? _fadeTimer;

    private AppSettings _settings = new();
    private volatile bool _disposed;

    // UI-thread-only state
    private IntPtr _lastShownHwnd = IntPtr.Zero;
    private KeyboardLayout _lastShownLayout = KeyboardLayout.Unknown;
    private int _charsTypedSinceShow;
    private bool _visible;
    private bool _isFadingOut;
    private int _fadeStep;
    private int _currentX;
    private int _currentY;
    private Bitmap? _cachedBitmap;
    private string _cachedVisualKey = string.Empty;

    public void Start(AppSettings initialSettings)
    {
        _settings = initialSettings;
        if (_uiThread is not null) return;

        _uiThread = new Thread(() =>
        {
            try
            {
                Application.EnableVisualStyles();
                _form = new CaretBadgeForm();
                _form.Size = new Size(CanvasWidth, CanvasHeight);
                var _ = _form.Handle;
                _syncContext = new WindowsFormsSynchronizationContext();

                _holdTimer = new System.Windows.Forms.Timer { Interval = HoldLayoutMs };
                _holdTimer.Tick += (_, _) =>
                {
                    _holdTimer?.Stop();
                    StartFadeOutOnUi();
                };

                _fadeTimer = new System.Windows.Forms.Timer { Interval = FadeIntervalMs };
                _fadeTimer.Tick += (_, _) => StepFadeOutOnUi();

                _ready.Set();
                Application.Run();

                _holdTimer.Dispose();
                _fadeTimer.Dispose();
                _cachedBitmap?.Dispose();
                _form.Dispose();
            }
            catch (Exception ex)
            {
                DiagnosticLog.Write($"CaretBadgeService error: {ex.Message}");
                _ready.Set();
            }
        })
        {
            IsBackground = true,
            Name = "SmartSwitcher.CaretBadgeThread"
        };
        _uiThread.SetApartmentState(ApartmentState.STA);
        _uiThread.Start();
        _ready.Wait(2000);
    }

    public void UpdateSettings(AppSettings settings)
    {
        _settings = settings;
        if (!settings.CaretBadgeEnabled)
            Hide();
        else
        {
            _syncContext?.Post(_ =>
            {
                if (_disposed || !_visible || _lastShownLayout == KeyboardLayout.Unknown) return;
                EnsureBitmapFor(settings, _lastShownLayout);
                if (_cachedBitmap is not null && _form is not null)
                {
                    byte opacity = _isFadingOut
                        ? (byte)Math.Max(0, 255 - (_fadeStep * 255 / FadeSteps))
                        : (byte)255;
                    LayeredWindowHelper.ApplyPremultipliedBitmap(_form.Handle, _cachedBitmap, _currentX, _currentY, opacity);
                }
            }, null);
        }
    }

    public void NotifyActivity(
        IntPtr topHwnd,
        KeyboardLayout layout,
        bool isPaused,
        bool isExcluded,
        CaretActivityKind kind = CaretActivityKind.LayoutChanged)
    {
        if (_disposed) return;

        if (!_settings.CaretBadgeEnabled || isPaused || isExcluded || layout == KeyboardLayout.Unknown)
        {
            Hide();
            return;
        }

        var snapshot = _settings;
        _syncContext?.Post(_ => HandleActivityOnUi(topHwnd, layout, snapshot, kind), null);
    }

    public void Hide()
    {
        if (_disposed) return;
        _syncContext?.Post(_ => HideImmediateOnUi(), null);
    }

    private void HandleActivityOnUi(IntPtr topHwnd, KeyboardLayout layout, AppSettings settings, CaretActivityKind kind)
    {
        if (_disposed || _form is null || !settings.CaretBadgeEnabled)
        {
            HideImmediateOnUi();
            return;
        }

        if (kind == CaretActivityKind.Typing)
        {
            if (topHwnd == _lastShownHwnd && layout == _lastShownLayout)
            {
                _charsTypedSinceShow++;
                if (_charsTypedSinceShow >= 2 && _visible && !_isFadingOut)
                    StartFadeOutOnUi();
                return;
            }

            // Layout/window changed before poll caught it: briefly announce once then step aside on next keystroke.
            _charsTypedSinceShow = 1;
            ShowAtCaretOnUi(topHwnd, layout, settings, HoldFocusMs);
            return;
        }

        if (kind == CaretActivityKind.FocusChanged && topHwnd == _lastShownHwnd && layout == _lastShownLayout && _visible)
            return;

        _charsTypedSinceShow = 0;
        int holdMs = kind == CaretActivityKind.LayoutChanged ? HoldLayoutMs : HoldFocusMs;
        ShowAtCaretOnUi(topHwnd, layout, settings, holdMs);
    }

    private void ShowAtCaretOnUi(IntPtr topHwnd, KeyboardLayout layout, AppSettings settings, int holdMs)
    {
        if (_form is null) return;
        if (!ActiveWindowService.TryGetCaretScreenPoint(topHwnd, out int cx, out int cy))
            return;

        _lastShownHwnd = topHwnd;
        _lastShownLayout = layout;

        EnsureBitmapFor(settings, layout);
        if (_cachedBitmap is null) return;

        var area = Screen.FromPoint(new Point(cx, cy)).WorkingArea;
        int pillX = Math.Clamp(cx + 8, area.Left + 4, area.Right - PillWidth - 4);
        int pillY = cy - 26;
        if (pillY < area.Top + 4)
            pillY = Math.Min(area.Bottom - PillHeight - 4, cy + 18);

        _currentX = pillX - PillOffsetX;
        _currentY = pillY - PillOffsetY;

        _fadeTimer?.Stop();
        _holdTimer?.Stop();
        _isFadingOut = false;
        _fadeStep = 0;

        LayeredWindowHelper.ApplyPremultipliedBitmap(_form.Handle, _cachedBitmap, _currentX, _currentY, 255);
        NativeMethods.SetWindowPos(
            _form.Handle,
            NativeMethods.HWND_TOPMOST,
            0, 0, 0, 0,
            NativeMethods.SWP_NOMOVE | NativeMethods.SWP_NOSIZE | NativeMethods.SWP_NOACTIVATE | NativeMethods.SWP_SHOWWINDOW);

        _visible = true;
        if (_holdTimer is not null)
        {
            _holdTimer.Interval = holdMs;
            _holdTimer.Start();
        }
    }

    private void EnsureBitmapFor(AppSettings settings, KeyboardLayout layout)
    {
        string key = $"{settings.PaletteId}|{settings.DarkMode}|{(int)layout}";
        if (_cachedBitmap is not null && string.Equals(_cachedVisualKey, key, StringComparison.Ordinal))
            return;

        var tokens = PaletteCatalog.GetTokens(settings.PaletteId, settings.DarkMode);
        Color fillColor = layout == KeyboardLayout.Russian
            ? PaletteCatalog.ParseHex(tokens.RuColor)
            : PaletteCatalog.ParseHex(tokens.EnColor);
        Color textColor = layout == KeyboardLayout.Russian
            ? PaletteCatalog.ParseHex(tokens.PrimaryText)
            : PaletteCatalog.ParseHex(tokens.SecondaryText);
        string label = layout == KeyboardLayout.Russian ? "РУ" : "EN";

        var bmp = new Bitmap(CanvasWidth, CanvasHeight, PixelFormat.Format32bppPArgb);
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            g.Clear(Color.Transparent);

            // Soft 2-pass drop shadow (zero magenta TransparencyKey halo)
            using (var shOuter = LayeredWindowHelper.CreateRoundedRectPath(
                new RectangleF(PillOffsetX - 1f, PillOffsetY + 1.5f, PillWidth + 2f, PillHeight + 1.5f), 7f))
            using (var shOuterBrush = new SolidBrush(Color.FromArgb(16, 0, 0, 0)))
            {
                g.FillPath(shOuterBrush, shOuter);
            }

            using (var shInner = LayeredWindowHelper.CreateRoundedRectPath(
                new RectangleF(PillOffsetX, PillOffsetY + 1f, PillWidth, PillHeight + 0.5f), 6.5f))
            using (var shInnerBrush = new SolidBrush(Color.FromArgb(26, 0, 0, 0)))
            {
                g.FillPath(shInnerBrush, shInner);
            }

            var pillRect = new RectangleF(PillOffsetX, PillOffsetY, PillWidth, PillHeight);
            using (var path = LayeredWindowHelper.CreateRoundedRectPath(pillRect, 6f))
            using (var fillBrush = new SolidBrush(fillColor))
            {
                g.FillPath(fillBrush, path);
            }

            var borderRect = new RectangleF(PillOffsetX + 0.5f, PillOffsetY + 0.5f, PillWidth - 1f, PillHeight - 1f);
            using (var borderPath = LayeredWindowHelper.CreateRoundedRectPath(borderRect, 5.5f))
            using (var borderPen = new Pen(Color.FromArgb(settings.DarkMode ? 56 : 48, 255, 255, 255), 1f))
            {
                g.DrawPath(borderPen, borderPath);
            }

            using var font = new Font("Segoe UI", 8f, FontStyle.Bold, GraphicsUnit.Point);
            using var textBrush = new SolidBrush(textColor);
            using var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
            g.DrawString(label, font, textBrush, new RectangleF(PillOffsetX, PillOffsetY - 0.5f, PillWidth, PillHeight), sf);
        }

        _cachedBitmap?.Dispose();
        _cachedBitmap = bmp;
        _cachedVisualKey = key;
    }

    private void StartFadeOutOnUi()
    {
        if (!_visible || _isFadingOut || _form is null) return;
        _holdTimer?.Stop();
        _isFadingOut = true;
        _fadeStep = 0;
        _fadeTimer?.Start();
    }

    private void StepFadeOutOnUi()
    {
        if (_disposed || _form is null || !_visible)
        {
            _fadeTimer?.Stop();
            return;
        }

        _fadeStep++;
        if (_fadeStep >= FadeSteps || _cachedBitmap is null)
        {
            HideImmediateOnUi();
            return;
        }

        byte opacity = (byte)Math.Clamp(255 - (_fadeStep * 255 / FadeSteps), 1, 255);
        LayeredWindowHelper.ApplyPremultipliedBitmap(_form.Handle, _cachedBitmap, _currentX, _currentY, opacity);
    }

    private void HideImmediateOnUi()
    {
        _holdTimer?.Stop();
        _fadeTimer?.Stop();
        _isFadingOut = false;
        _fadeStep = 0;
        _charsTypedSinceShow = 0;

        if (_form is not null && _visible)
        {
            NativeMethods.ShowWindow(_form.Handle, NativeMethods.SW_HIDE);
            _visible = false;
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _syncContext?.Post(_ =>
        {
            HideImmediateOnUi();
            Application.ExitThread();
        }, null);
    }

    private sealed class CaretBadgeForm : Form
    {
        public CaretBadgeForm()
        {
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            StartPosition = FormStartPosition.Manual;
            Size = new Size(CanvasWidth, CanvasHeight);
        }

        protected override bool ShowWithoutActivation => true;

        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                cp.ExStyle |= NativeMethods.WS_EX_LAYERED
                              | NativeMethods.WS_EX_NOACTIVATE
                              | NativeMethods.WS_EX_TOOLWINDOW
                              | NativeMethods.WS_EX_TRANSPARENT
                              | NativeMethods.WS_EX_TOPMOST;
                return cp;
            }
        }
    }
}
