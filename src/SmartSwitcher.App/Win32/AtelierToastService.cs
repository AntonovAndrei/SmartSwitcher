using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Windows.Forms;
using SmartSwitcher.App.Theme;
using SmartSwitcher.Core.Models;

namespace SmartSwitcher.App.Win32;

/// <summary>
/// Custom palette-synced Claude Atelier notification toast rendered via 32-bit per-pixel alpha layered window.
/// Replaces stock Windows balloon tips with soft warm card aesthetics, zero focus steal, and smooth fade animations.
/// </summary>
public sealed class AtelierToastService : IDisposable
{
    private const int CanvasWidth = 476;
    private const int CanvasHeight = 118;
    private const int CardOffsetX = 14;
    private const int CardOffsetY = 10;
    private const int CardWidth = 448;
    private const int CardHeight = 92;

    private const int HoldMs = 2400;
    private const int AnimIntervalMs = 16;
    private const int FadeInSteps = 9;    // ~144ms
    private const int FadeOutSteps = 12;  // ~192ms

    private enum AnimPhase
    {
        Hidden,
        FadingIn,
        Holding,
        FadingOut
    }

    private sealed record ToastRequest(string Title, string Message, bool IsWarning, string? BadgeText);

    private Thread? _uiThread;
    private SynchronizationContext? _syncContext;
    private readonly ManualResetEventSlim _ready = new(false);
    private AtelierToastForm? _form;
    private System.Windows.Forms.Timer? _animTimer;
    private System.Windows.Forms.Timer? _holdTimer;

    private AppSettings _settings = new();
    private volatile bool _disposed;

    // UI-thread-only state
    private ToastRequest? _currentRequest;
    private Bitmap? _cachedBitmap;
    private AnimPhase _phase = AnimPhase.Hidden;
    private int _animStep;
    private int _targetX;
    private int _targetY;

    public void Start(AppSettings initialSettings)
    {
        _settings = initialSettings;
        if (_uiThread is not null) return;

        _uiThread = new Thread(() =>
        {
            try
            {
                Application.EnableVisualStyles();
                _form = new AtelierToastForm();
                _form.Size = new Size(CanvasWidth, CanvasHeight);
                var _ = _form.Handle;
                _syncContext = new WindowsFormsSynchronizationContext();

                _animTimer = new System.Windows.Forms.Timer { Interval = AnimIntervalMs };
                _animTimer.Tick += (_, _) => OnAnimTickOnUi();

                _holdTimer = new System.Windows.Forms.Timer { Interval = HoldMs };
                _holdTimer.Tick += (_, _) =>
                {
                    _holdTimer?.Stop();
                    StartFadeOutOnUi();
                };

                _ready.Set();
                Application.Run();

                _animTimer.Dispose();
                _holdTimer.Dispose();
                _cachedBitmap?.Dispose();
                _form.Dispose();
            }
            catch (Exception ex)
            {
                DiagnosticLog.Write($"AtelierToastService error: {ex.Message}");
                _ready.Set();
            }
        })
        {
            IsBackground = true,
            Name = "SmartSwitcher.ToastThread"
        };
        _uiThread.SetApartmentState(ApartmentState.STA);
        _uiThread.Start();
        _ready.Wait(2500);
    }

    public void UpdateSettings(AppSettings settings)
    {
        _settings = settings;
        _syncContext?.Post(_ =>
        {
            if (_disposed || _phase == AnimPhase.Hidden || _currentRequest is null) return;
            RebuildBitmapOnUi(_currentRequest, settings);
            ApplyCurrentFrameOnUi();
        }, null);
    }

    public void Show(string title, string message, bool isWarning = false, string? badgeText = null)
    {
        if (_disposed) return;

        var request = new ToastRequest(title, message, isWarning, badgeText);
        var snapshot = _settings;
        _syncContext?.Post(_ => ShowOnUi(request, snapshot), null);
    }

    private void ShowOnUi(ToastRequest request, AppSettings settings)
    {
        if (_disposed || _form is null) return;

        bool wasVisible = _phase is AnimPhase.Holding or AnimPhase.FadingIn or AnimPhase.FadingOut;
        _currentRequest = request;
        RebuildBitmapOnUi(request, settings);

        var area = (Screen.PrimaryScreen ?? Screen.AllScreens[0]).WorkingArea;
        _targetX = area.Right - CanvasWidth - 14;
        _targetY = area.Bottom - CanvasHeight - 12;

        _holdTimer?.Stop();
        _animTimer?.Stop();

        if (wasVisible && _phase != AnimPhase.FadingOut)
        {
            _phase = AnimPhase.Holding;
            ApplyCurrentFrameOnUi();
            _holdTimer?.Start();
            return;
        }

        _phase = AnimPhase.FadingIn;
        _animStep = 0;
        ApplyCurrentFrameOnUi();

        NativeMethods.SetWindowPos(
            _form.Handle,
            NativeMethods.HWND_TOPMOST,
            0, 0, 0, 0,
            NativeMethods.SWP_NOMOVE | NativeMethods.SWP_NOSIZE | NativeMethods.SWP_NOACTIVATE | NativeMethods.SWP_SHOWWINDOW);

        _animTimer?.Start();
    }

    private void OnAnimTickOnUi()
    {
        if (_disposed || _form is null || _cachedBitmap is null)
        {
            HideImmediateOnUi();
            return;
        }

        _animStep++;
        if (_phase == AnimPhase.FadingIn)
        {
            if (_animStep >= FadeInSteps)
            {
                _animTimer?.Stop();
                _phase = AnimPhase.Holding;
                ApplyCurrentFrameOnUi();
                _holdTimer?.Start();
                return;
            }
            ApplyCurrentFrameOnUi();
        }
        else if (_phase == AnimPhase.FadingOut)
        {
            if (_animStep >= FadeOutSteps)
            {
                HideImmediateOnUi();
                return;
            }
            ApplyCurrentFrameOnUi();
        }
    }

    private void StartFadeOutOnUi()
    {
        if (_phase == AnimPhase.Hidden || _form is null) return;
        _phase = AnimPhase.FadingOut;
        _animStep = 0;
        _animTimer?.Start();
    }

    private void ApplyCurrentFrameOnUi()
    {
        if (_form is null || _cachedBitmap is null) return;

        int yOffset = 0;
        byte opacity = 255;

        if (_phase == AnimPhase.FadingIn)
        {
            double t = Math.Clamp((double)_animStep / FadeInSteps, 0.0, 1.0);
            double ease = 1.0 - Math.Pow(1.0 - t, 3.0);
            yOffset = (int)Math.Round(6.0 * (1.0 - ease));
            opacity = (byte)Math.Clamp((int)Math.Round(255.0 * ease), 1, 255);
        }
        else if (_phase == AnimPhase.FadingOut)
        {
            double t = Math.Clamp((double)_animStep / FadeOutSteps, 0.0, 1.0);
            yOffset = (int)Math.Round(4.0 * t);
            opacity = (byte)Math.Clamp((int)Math.Round(255.0 * (1.0 - t)), 1, 255);
        }

        LayeredWindowHelper.ApplyPremultipliedBitmap(_form.Handle, _cachedBitmap, _targetX, _targetY + yOffset, opacity);
    }

    private void RebuildBitmapOnUi(ToastRequest req, AppSettings settings)
    {
        var t = PaletteCatalog.GetTokens(settings.PaletteId, settings.DarkMode);
        Color washTop = PaletteCatalog.ParseCssColor(t.SoftWashAlt, Color.FromArgb(250, 242, 223));
        Color cardBottom = PaletteCatalog.ParseCssColor(t.PureCard, Color.FromArgb(252, 251, 248));
        Color borderColor = PaletteCatalog.ParseCssColor(t.TintBorder, Color.FromArgb(64, 180, 140, 72));
        Color primary = PaletteCatalog.ParseHex(t.Primary);
        Color primaryText = PaletteCatalog.ParseHex(t.PrimaryText);
        Color textMain = PaletteCatalog.ParseHex(t.Text);
        Color textMuted = PaletteCatalog.ParseHex(t.Muted);
        Color pillTint = PaletteCatalog.ParseCssColor(t.PillTint, Color.FromArgb(38, primary));
        Color accentBar = req.IsWarning ? Color.FromArgb(113, 113, 122) : primary;

        var bmp = new Bitmap(CanvasWidth, CanvasHeight, PixelFormat.Format32bppPArgb);
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            g.Clear(Color.Transparent);

            // Multi-pass soft drop shadow (alpha-clean)
            var shadowPasses = new (float InflateX, float OffsetY, float Radius, int Alpha)[]
            {
                (6f, 6.5f, 19.5f, settings.DarkMode ? 18 : 10),
                (3f, 3.5f, 17f, settings.DarkMode ? 28 : 14),
                (1.2f, 1.8f, 15.5f, settings.DarkMode ? 36 : 18)
            };

            foreach (var sp in shadowPasses)
            {
                var shRect = new RectangleF(
                    CardOffsetX - sp.InflateX,
                    CardOffsetY + sp.OffsetY,
                    CardWidth + sp.InflateX * 2f,
                    CardHeight + sp.InflateX);
                using var shPath = LayeredWindowHelper.CreateRoundedRectPath(shRect, sp.Radius);
                using var shBrush = new SolidBrush(Color.FromArgb(sp.Alpha, 16, 18, 24));
                g.FillPath(shBrush, shPath);
            }

            // Card body with subtle top wash gradient
            var cardRect = new RectangleF(CardOffsetX, CardOffsetY, CardWidth, CardHeight);
            using (var cardPath = LayeredWindowHelper.CreateRoundedRectPath(cardRect, 15f))
            using (var bgBrush = new LinearGradientBrush(cardRect, washTop, cardBottom, LinearGradientMode.Vertical))
            {
                g.FillPath(bgBrush, cardPath);
            }

            // Soft 1px palette-tinted card border
            var borderRect = new RectangleF(CardOffsetX + 0.5f, CardOffsetY + 0.5f, CardWidth - 1f, CardHeight - 1f);
            using (var borderPath = LayeredWindowHelper.CreateRoundedRectPath(borderRect, 14.5f))
            using (var borderPen = new Pen(borderColor, 1f))
            {
                g.DrawPath(borderPen, borderPath);
            }

            // Left accent rail
            float railY = CardOffsetY + (CardHeight - 44f) / 2f;
            var railRect = new RectangleF(CardOffsetX + 12f, railY, 4f, 44f);
            using (var railPath = LayeredWindowHelper.CreateRoundedRectPath(railRect, 2f))
            using (var railBrush = new SolidBrush(accentBar))
            {
                g.FillPath(railBrush, railPath);
            }

            // Rounded Aa / Pause emblem
            float emblemY = CardOffsetY + (CardHeight - 42f) / 2f;
            var emblemRect = new RectangleF(CardOffsetX + 25f, emblemY, 42f, 42f);
            using (var emblemPath = LayeredWindowHelper.CreateRoundedRectPath(emblemRect, 11f))
            using (var emblemBrush = new SolidBrush(accentBar))
            {
                g.FillPath(emblemBrush, emblemPath);
            }

            if (req.IsWarning)
            {
                using var barBrush = new SolidBrush(Color.White);
                float bx1 = emblemRect.X + 14f;
                float bx2 = emblemRect.X + 23.5f;
                float by = emblemRect.Y + 12.5f;
                using var p1 = LayeredWindowHelper.CreateRoundedRectPath(new RectangleF(bx1, by, 4.5f, 17f), 2f);
                using var p2 = LayeredWindowHelper.CreateRoundedRectPath(new RectangleF(bx2, by, 4.5f, 17f), 2f);
                g.FillPath(barBrush, p1);
                g.FillPath(barBrush, p2);
            }
            else
            {
                using var emblemFont = new Font("Segoe UI", 13.5f, FontStyle.Bold, GraphicsUnit.Point);
                using var emblemTextBrush = new SolidBrush(primaryText);
                using var sfCenter = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
                g.DrawString("Аa", emblemFont, emblemTextBrush, new RectangleF(emblemRect.X, emblemRect.Y - 0.5f, emblemRect.Width, emblemRect.Height), sfCenter);
            }

            // Title + right status badge + message
            float textLeft = CardOffsetX + 80f;
            float textRight = CardOffsetX + CardWidth - 16f;

            using var titleFont = new Font("Segoe UI", 11.5f, FontStyle.Bold, GraphicsUnit.Point);
            using var msgFont = new Font("Segoe UI", 10f, FontStyle.Regular, GraphicsUnit.Point);
            using var badgeFont = new Font("Segoe UI", 8.5f, FontStyle.Bold, GraphicsUnit.Point);

            float titleRightLimit = textRight;
            if (!string.IsNullOrWhiteSpace(req.BadgeText))
            {
                var badgeSize = g.MeasureString(req.BadgeText, badgeFont, 140, StringFormat.GenericTypographic);
                float bw = (float)Math.Ceiling(badgeSize.Width) + 16f;
                float bh = 22f;
                float bx = textRight - bw;
                float by = CardOffsetY + 20f;

                var badgeRect = new RectangleF(bx, by, bw, bh);
                using var badgePath = LayeredWindowHelper.CreateRoundedRectPath(badgeRect, 7f);
                using var badgeBg = new SolidBrush(req.IsWarning ? Color.FromArgb(settings.DarkMode ? 45 : 26, 113, 113, 122) : pillTint);
                g.FillPath(badgeBg, badgePath);

                using var badgePen = new Pen(borderColor, 0.9f);
                g.DrawPath(badgePen, badgePath);

                using var badgeTextBrush = new SolidBrush(req.IsWarning ? textMuted : primary);
                using var sfBadge = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
                g.DrawString(req.BadgeText, badgeFont, badgeTextBrush, new RectangleF(bx, by - 0.5f, bw, bh), sfBadge);

                titleRightLimit = bx - 10f;
            }

            using var titleBrush = new SolidBrush(textMain);
            using var msgBrush = new SolidBrush(textMuted);
            using var sfTrim = new StringFormat(StringFormatFlags.LineLimit)
            {
                Trimming = StringTrimming.EllipsisCharacter,
                LineAlignment = StringAlignment.Center
            };

            var titleRect = new RectangleF(textLeft, CardOffsetY + 19f, Math.Max(40f, titleRightLimit - textLeft), 24f);
            g.DrawString(req.Title, titleFont, titleBrush, titleRect, sfTrim);

            var msgRect = new RectangleF(textLeft, CardOffsetY + 46f, Math.Max(40f, textRight - textLeft), 26f);
            g.DrawString(req.Message, msgFont, msgBrush, msgRect, sfTrim);
        }

        _cachedBitmap?.Dispose();
        _cachedBitmap = bmp;
    }

    private void HideImmediateOnUi()
    {
        _animTimer?.Stop();
        _holdTimer?.Stop();
        _phase = AnimPhase.Hidden;
        _animStep = 0;

        if (_form is not null)
            NativeMethods.ShowWindow(_form.Handle, NativeMethods.SW_HIDE);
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

    private sealed class AtelierToastForm : Form
    {
        public AtelierToastForm()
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
