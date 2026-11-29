using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using SmartSwitcher.App.Theme;
using SmartSwitcher.Core.Models;

namespace SmartSwitcher.App.Win32;

/// <summary>
/// Syncs the native Windows 11 DWM titlebar dark-mode, caption color,
/// and window corner icon seamlessly with the active Claude Atelier palette and theme.
/// </summary>
public static class WindowThemeHelper
{
    private static IntPtr _mainHwnd = IntPtr.Zero;
    private static IntPtr _currentIconHandle = IntPtr.Zero;
    private static string _lastIconKey = string.Empty;

    public static void AttachWindow(IntPtr hwnd, AppSettings settings)
    {
        if (hwnd != IntPtr.Zero)
            _mainHwnd = hwnd;

        Apply(settings);
    }

    public static void Apply(AppSettings settings)
    {
        var hwnd = _mainHwnd;
        if (hwnd == IntPtr.Zero) return;

        try
        {
            int darkVal = settings.DarkMode ? 1 : 0;
            NativeMethods.DwmSetWindowAttribute(
                hwnd,
                NativeMethods.DWMWA_USE_IMMUTABLE_DARK_MODE,
                ref darkVal,
                sizeof(int));

            var tokens = PaletteCatalog.GetTokens(settings.PaletteId, settings.DarkMode);
            var col = PaletteCatalog.ParseHex(tokens.SoftWash);
            // COLORREF is 0x00BBGGRR
            int colorRef = col.R | (col.G << 8) | (col.B << 16);
            NativeMethods.DwmSetWindowAttribute(
                hwnd,
                NativeMethods.DWMWA_CAPTION_COLOR,
                ref colorRef,
                sizeof(int));

            UpdateTitlebarIcon(hwnd, tokens, settings);
        }
        catch
        {
            // Ignore on Windows 10 builds without DWMWA_CAPTION_COLOR
        }
    }

    private static void UpdateTitlebarIcon(IntPtr hwnd, PaletteTokens tokens, AppSettings settings)
    {
        string key = $"{settings.PaletteId}|{settings.DarkMode}";
        if (_currentIconHandle != IntPtr.Zero && string.Equals(_lastIconKey, key, StringComparison.Ordinal))
            return;

        Color bg = PaletteCatalog.ParseHex(tokens.Primary);
        Color fg = PaletteCatalog.ParseHex(tokens.PrimaryText);

        using var bmp = new Bitmap(32, 32, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            g.Clear(Color.Transparent);

            using var brush = new SolidBrush(bg);
            using var path = LayeredWindowHelper.CreateRoundedRectPath(new RectangleF(1f, 1f, 30f, 30f), 8f);
            g.FillPath(brush, path);

            using var font = new Font("Segoe UI", 11.5f, FontStyle.Bold, GraphicsUnit.Point);
            using var textBrush = new SolidBrush(fg);
            using var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
            g.DrawString("Аa", font, textBrush, new RectangleF(0.5f, 0f, 31f, 31.5f), sf);
        }

        IntPtr newIcon = bmp.GetHicon();
        if (newIcon != IntPtr.Zero)
        {
            NativeMethods.SendMessage(hwnd, NativeMethods.WM_SETICON, NativeMethods.ICON_SMALL, newIcon);
            NativeMethods.SendMessage(hwnd, NativeMethods.WM_SETICON, NativeMethods.ICON_BIG, newIcon);

            var oldIcon = _currentIconHandle;
            _currentIconHandle = newIcon;
            _lastIconKey = key;

            if (oldIcon != IntPtr.Zero)
                NativeMethods.DestroyIcon(oldIcon);
        }
    }
}
