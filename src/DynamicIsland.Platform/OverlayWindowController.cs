using System.Runtime.InteropServices;
using DynamicIsland.Core.Design;
using DynamicIsland.Core.Models;
using DynamicIsland.Platform.Interop;

namespace DynamicIsland.Platform.Services;

/// <summary>
/// Controls native Win32 borderless overlay attributes, passive/interactive focus behavior,
/// rounded hit-test region clipping, and display/DPI window message notifications.
/// </summary>
public sealed class OverlayWindowController : IDisposable
{
    private nint _hwnd;
    private nint _oldWndProc;
    private NativeMethods.WndProcDelegate? _wndProcDelegate;
    private bool _disposed;

    public event EventHandler? DisplayOrDpiChanged;

    public void Attach(nint hwnd)
    {
        if (hwnd == nint.Zero)
        {
            throw new ArgumentException("Invalid window handle.", nameof(hwnd));
        }

        _hwnd = hwnd;

        // Remove standard frame styles for clean floating overlay on both Windows 10 and Windows 11.
        var exStyle = (uint)NativeMethods.GetWindowLongPtr(_hwnd, NativeMethods.GWL_EXSTYLE);
        exStyle |= NativeMethods.WS_EX_TOOLWINDOW | NativeMethods.WS_EX_NOACTIVATE | NativeMethods.WS_EX_TOPMOST | NativeMethods.WS_EX_LAYERED;
        exStyle &= ~NativeMethods.WS_EX_APPWINDOW;
        NativeMethods.SetWindowLongPtr(_hwnd, NativeMethods.GWL_EXSTYLE, (nint)exStyle);
        NativeMethods.SetLayeredWindowAttributes(_hwnd, 0, 245, NativeMethods.LWA_ALPHA);

        var style = (uint)NativeMethods.GetWindowLongPtr(_hwnd, NativeMethods.GWL_STYLE);
        style = (style & 0x0000FFFF) | NativeMethods.WS_POPUP | NativeMethods.WS_CLIPCHILDREN;
        NativeMethods.SetWindowLongPtr(_hwnd, NativeMethods.GWL_STYLE, (nint)style);

        // Extend DWM glass frame across the entire window client area to support transparent composition visuals.
        var margins = new NativeMethods.MARGINS
        {
            cxLeftWidth = -1,
            cxRightWidth = -1,
            cyTopHeight = -1,
            cyBottomHeight = -1
        };
        NativeMethods.DwmExtendFrameIntoClientArea(_hwnd, ref margins);

        if (WindowsVersionInfo.SupportsDwmRoundedCorners)
        {
            int noRound = NativeMethods.DWMWCP_DONOTROUND;
            NativeMethods.DwmSetWindowAttribute(_hwnd, NativeMethods.DWMWA_WINDOW_CORNER_PREFERENCE, ref noRound, sizeof(int));
        }

        NativeMethods.SetWindowPos(
            _hwnd,
            NativeMethods.HWND_TOPMOST,
            0, 0, 0, 0,
            NativeMethods.SWP_NOMOVE | NativeMethods.SWP_NOSIZE | NativeMethods.SWP_NOACTIVATE | NativeMethods.SWP_FRAMECHANGED);

        _wndProcDelegate = WndProc;
        _oldWndProc = NativeMethods.SetWindowLongPtr(
            _hwnd,
            NativeMethods.GWLP_WNDPROC,
            Marshal.GetFunctionPointerForDelegate(_wndProcDelegate));
    }

    public void SetTopMost(bool alwaysOnTop)
    {
        if (_hwnd == nint.Zero) return;
        NativeMethods.SetWindowPos(
            _hwnd,
            alwaysOnTop ? NativeMethods.HWND_TOPMOST : NativeMethods.HWND_NOTOPMOST,
            0, 0, 0, 0,
            NativeMethods.SWP_NOMOVE | NativeMethods.SWP_NOSIZE | NativeMethods.SWP_NOACTIVATE);
    }

    public void SetPassiveMode(bool passive)
    {
        if (_hwnd == nint.Zero) return;
        var exStyle = (uint)NativeMethods.GetWindowLongPtr(_hwnd, NativeMethods.GWL_EXSTYLE);
        if (passive)
        {
            exStyle |= NativeMethods.WS_EX_NOACTIVATE;
        }
        else
        {
            exStyle &= ~NativeMethods.WS_EX_NOACTIVATE;
        }
        NativeMethods.SetWindowLongPtr(_hwnd, NativeMethods.GWL_EXSTYLE, (nint)exStyle);
    }

    public void SetVisible(bool visible)
    {
        if (_hwnd == nint.Zero) return;
        NativeMethods.SetWindowPos(
            _hwnd,
            nint.Zero,
            0, 0, 0, 0,
            NativeMethods.SWP_NOMOVE | NativeMethods.SWP_NOSIZE | NativeMethods.SWP_NOZORDER | NativeMethods.SWP_NOACTIVATE |
            (visible ? NativeMethods.SWP_SHOWWINDOW : NativeMethods.SWP_HIDEWINDOW));
    }

    /// <summary>
    /// Positions the host window and updates its rounded Win32 window region so the area outside
    /// the capsule is completely transparent and passes clicks through to underlying windows on both Win10 and Win11.
    /// </summary>
    public void ApplyCapsuleHostBounds(CapsuleGeometry geometry, uint dpi, bool alwaysOnTop, bool isHidden)
    {
        if (_hwnd == nint.Zero) return;

        double scale = dpi / 96.0;
        int padPx = (int)Math.Round(DesignTokens.Dimensions.HostWindowPadding * scale);

        int capW = Math.Max(2, (int)Math.Round(geometry.Width * scale));
        int capH = Math.Max(2, (int)Math.Round(geometry.Height * scale));
        int winX = (int)Math.Round(geometry.PositionX * scale) - padPx;
        int winY = (int)Math.Round(geometry.PositionY * scale) - padPx;
        int winW = capW + padPx * 2;
        int winH = capH + padPx * 2;

        NativeMethods.SetWindowPos(
            _hwnd,
            alwaysOnTop ? NativeMethods.HWND_TOPMOST : NativeMethods.HWND_NOTOPMOST,
            winX,
            winY,
            winW,
            winH,
            NativeMethods.SWP_NOACTIVATE);

        byte alpha = (byte)Math.Clamp((int)Math.Round(geometry.Opacity * 255.0), 0, 255);
        NativeMethods.SetLayeredWindowAttributes(_hwnd, 0, alpha, NativeMethods.LWA_ALPHA);

        if (isHidden || geometry.Opacity <= 0.02)
        {
            var emptyRgn = NativeMethods.CreateRectRgn(0, 0, 0, 0);
            if (NativeMethods.SetWindowRgn(_hwnd, emptyRgn, true) == 0)
            {
                NativeMethods.DeleteObject(emptyRgn);
            }
            return;
        }

        int ellipse = Math.Max(2, (int)Math.Round(geometry.CornerRadius * 2.0 * scale));
        var rgn = NativeMethods.CreateRoundRectRgn(
            padPx,
            padPx,
            padPx + capW + 1,
            padPx + capH + 1,
            ellipse,
            ellipse);

        // SetWindowRgn takes ownership of rgn on success.
        if (NativeMethods.SetWindowRgn(_hwnd, rgn, true) == 0)
        {
            NativeMethods.DeleteObject(rgn);
        }
    }

    public uint GetCurrentDpi()
    {
        if (_hwnd == nint.Zero) return 96;
        uint dpi = NativeMethods.GetDpiForWindow(_hwnd);
        return dpi > 0 ? dpi : 96;
    }

    private nint WndProc(nint hWnd, uint msg, nint wParam, nint lParam)
    {
        if (msg is NativeMethods.WM_DISPLAYCHANGE or NativeMethods.WM_DPICHANGED or NativeMethods.WM_SETTINGCHANGE)
        {
            DisplayOrDpiChanged?.Invoke(this, EventArgs.Empty);
        }

        return _oldWndProc != nint.Zero
            ? NativeMethods.CallWindowProc(_oldWndProc, hWnd, msg, wParam, lParam)
            : nint.Zero;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        if (_hwnd != nint.Zero && _oldWndProc != nint.Zero)
        {
            NativeMethods.SetWindowLongPtr(_hwnd, NativeMethods.GWLP_WNDPROC, _oldWndProc);
            _oldWndProc = nint.Zero;
        }
        _wndProcDelegate = null;
    }
}
