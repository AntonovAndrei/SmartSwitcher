using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace SmartSwitcher.App.Win32;

/// <summary>
/// Helpers for 32-bit premultiplied per-pixel alpha Win32 layered windows (WS_EX_LAYERED + UpdateLayeredWindow),
/// avoiding TransparencyKey magenta edge fringes and enabling smooth anti-aliased shadows.
/// </summary>
internal static class LayeredWindowHelper
{
    public static bool ApplyPremultipliedBitmap(IntPtr hwnd, Bitmap bitmap, int x, int y, byte opacity = 255)
    {
        if (hwnd == IntPtr.Zero)
            return false;

        if (bitmap.PixelFormat != PixelFormat.Format32bppPArgb)
            throw new ArgumentException("Bitmap must use PixelFormat.Format32bppPArgb.", nameof(bitmap));

        IntPtr screenDc = IntPtr.Zero;
        IntPtr memDc = IntPtr.Zero;
        IntPtr hBitmap = IntPtr.Zero;
        IntPtr oldBitmap = IntPtr.Zero;

        try
        {
            screenDc = NativeMethods.GetDC(IntPtr.Zero);
            memDc = NativeMethods.CreateCompatibleDC(screenDc);
            hBitmap = bitmap.GetHbitmap(Color.FromArgb(0));
            oldBitmap = NativeMethods.SelectObject(memDc, hBitmap);

            var topPos = new NativeMethods.POINT { X = x, Y = y };
            var size = new NativeMethods.SIZE { cx = bitmap.Width, cy = bitmap.Height };
            var srcPos = new NativeMethods.POINT { X = 0, Y = 0 };
            var blend = new NativeMethods.BLENDFUNCTION
            {
                BlendOp = NativeMethods.AC_SRC_OVER,
                BlendFlags = 0,
                SourceConstantAlpha = opacity,
                AlphaFormat = NativeMethods.AC_SRC_ALPHA
            };

            bool ok = NativeMethods.UpdateLayeredWindow(
                hwnd,
                screenDc,
                ref topPos,
                ref size,
                memDc,
                ref srcPos,
                0,
                ref blend,
                NativeMethods.ULW_ALPHA);

            if (!ok)
                DiagnosticLog.Write($"UpdateLayeredWindow failed (err={Marshal.GetLastWin32Error()})");

            return ok;
        }
        finally
        {
            if (oldBitmap != IntPtr.Zero && memDc != IntPtr.Zero)
                NativeMethods.SelectObject(memDc, oldBitmap);
            if (hBitmap != IntPtr.Zero)
                NativeMethods.DeleteObject(hBitmap);
            if (memDc != IntPtr.Zero)
                NativeMethods.DeleteDC(memDc);
            if (screenDc != IntPtr.Zero)
                NativeMethods.ReleaseDC(IntPtr.Zero, screenDc);
        }
    }

    public static GraphicsPath CreateRoundedRectPath(RectangleF bounds, float radius)
    {
        float d = Math.Min(radius * 2f, Math.Min(bounds.Width, bounds.Height));
        var path = new GraphicsPath();
        if (d <= 0.1f)
        {
            path.AddRectangle(bounds);
            return path;
        }

        path.AddArc(bounds.X, bounds.Y, d, d, 180f, 90f);
        path.AddArc(bounds.Right - d, bounds.Y, d, d, 270f, 90f);
        path.AddArc(bounds.Right - d, bounds.Bottom - d, d, d, 0f, 90f);
        path.AddArc(bounds.X, bounds.Bottom - d, d, d, 90f, 90f);
        path.CloseFigure();
        return path;
    }
}

/// <summary>
/// Non-activating click-through topmost Form configured for UpdateLayeredWindow rendering.
/// </summary>
internal sealed class LayeredOverlayForm : Form
{
    public LayeredOverlayForm(Size size)
    {
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        TopMost = true;
        StartPosition = FormStartPosition.Manual;
        Size = size;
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
