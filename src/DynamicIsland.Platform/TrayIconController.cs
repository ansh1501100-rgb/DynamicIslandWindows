using System.Runtime.InteropServices;
using DynamicIsland.Platform.Interop;

namespace DynamicIsland.Platform.Services;

public enum TrayMenuCommand : uint
{
    ToggleExpand = 1001,
    ToggleVisibility = 1002,
    StartDemoMode = 1003,
    StartQuickTimer = 1004,
    OpenSettings = 1005,
    Exit = 1006
}

/// <summary>
/// Lightweight Win32 notification-area (system tray) icon and context menu with zero third-party dependencies.
/// </summary>
public sealed class TrayIconController : IDisposable
{
    private const uint TrayCallbackMessage = NativeMethods.WM_USER + 0x120;
    private const uint TrayIconId = 1;
    private const uint ImageIcon = 1;
    private const uint LrLoadFromFile = 0x0010;
    private static readonly nint IdiApplication = new(32512);

    private nint _hwnd;
    private nint _oldWndProc;
    private NativeMethods.WndProcDelegate? _wndProcDelegate;
    private nint _hIcon;
    private bool _ownsIcon;
    private bool _added;
    private bool _disposed;

    public event EventHandler<TrayMenuCommand>? CommandInvoked;
    public event EventHandler? PrimaryActionInvoked;

    public void Initialize(nint hwnd, string tooltip, string? iconPath = null)
    {
        _hwnd = hwnd;
        if (!string.IsNullOrWhiteSpace(iconPath) && File.Exists(iconPath))
        {
            _hIcon = NativeMethods.LoadImage(nint.Zero, iconPath, ImageIcon, 32, 32, LrLoadFromFile);
            _ownsIcon = _hIcon != nint.Zero;
        }

        if (_hIcon == nint.Zero)
        {
            _hIcon = NativeMethods.LoadIcon(nint.Zero, IdiApplication);
            _ownsIcon = false;
        }

        _wndProcDelegate = WndProc;
        _oldWndProc = NativeMethods.SetWindowLongPtr(
            _hwnd,
            NativeMethods.GWLP_WNDPROC,
            Marshal.GetFunctionPointerForDelegate(_wndProcDelegate));

        var data = new NativeMethods.NOTIFYICONDATA
        {
            cbSize = Marshal.SizeOf<NativeMethods.NOTIFYICONDATA>(),
            hWnd = _hwnd,
            uID = TrayIconId,
            uFlags = NativeMethods.NIF_MESSAGE | NativeMethods.NIF_ICON | NativeMethods.NIF_TIP,
            uCallbackMessage = TrayCallbackMessage,
            hIcon = _hIcon,
            szTip = tooltip.Length > 127 ? tooltip[..127] : tooltip
        };

        _added = NativeMethods.Shell_NotifyIcon(NativeMethods.NIM_ADD, ref data);
    }

    private nint WndProc(nint hWnd, uint msg, nint wParam, nint lParam)
    {
        if (msg == TrayCallbackMessage)
        {
            uint mouseMsg = (uint)(lParam.ToInt64() & 0xFFFF);
            if (mouseMsg == NativeMethods.WM_LBUTTONDBLCLK)
            {
                PrimaryActionInvoked?.Invoke(this, EventArgs.Empty);
            }
            else if (mouseMsg == NativeMethods.WM_RBUTTONUP)
            {
                ShowContextMenu();
            }
        }

        return _oldWndProc != nint.Zero
            ? NativeMethods.CallWindowProc(_oldWndProc, hWnd, msg, wParam, lParam)
            : nint.Zero;
    }

    private void ShowContextMenu()
    {
        var menu = NativeMethods.CreatePopupMenu();
        if (menu == nint.Zero) return;

        try
        {
            NativeMethods.AppendMenu(menu, NativeMethods.MF_STRING, (nuint)TrayMenuCommand.ToggleExpand, "Expand / Collapse Island");
            NativeMethods.AppendMenu(menu, NativeMethods.MF_STRING, (nuint)TrayMenuCommand.ToggleVisibility, "Show / Hide Overlay");
            NativeMethods.AppendMenu(menu, NativeMethods.MF_SEPARATOR, 0, null);
            NativeMethods.AppendMenu(menu, NativeMethods.MF_STRING, (nuint)TrayMenuCommand.StartQuickTimer, "Start 5m Focus Timer");
            NativeMethods.AppendMenu(menu, NativeMethods.MF_STRING, (nuint)TrayMenuCommand.StartDemoMode, "Toggle Demo Mode");
            NativeMethods.AppendMenu(menu, NativeMethods.MF_SEPARATOR, 0, null);
            NativeMethods.AppendMenu(menu, NativeMethods.MF_STRING, (nuint)TrayMenuCommand.OpenSettings, "Settings...");
            NativeMethods.AppendMenu(menu, NativeMethods.MF_STRING, (nuint)TrayMenuCommand.Exit, "Exit");

            NativeMethods.GetCursorPos(out var pt);
            NativeMethods.SetForegroundWindow(_hwnd);
            uint selected = NativeMethods.TrackPopupMenuEx(
                menu,
                NativeMethods.TPM_RIGHTBUTTON | NativeMethods.TPM_RETURNCMD,
                pt.X,
                pt.Y,
                _hwnd,
                nint.Zero);

            if (selected != 0 && Enum.IsDefined(typeof(TrayMenuCommand), selected))
            {
                CommandInvoked?.Invoke(this, (TrayMenuCommand)selected);
            }
        }
        finally
        {
            NativeMethods.DestroyMenu(menu);
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;

        if (_added && _hwnd != nint.Zero)
        {
            var data = new NativeMethods.NOTIFYICONDATA
            {
                cbSize = Marshal.SizeOf<NativeMethods.NOTIFYICONDATA>(),
                hWnd = _hwnd,
                uID = TrayIconId
            };
            NativeMethods.Shell_NotifyIcon(NativeMethods.NIM_DELETE, ref data);
            _added = false;
        }

        if (_hwnd != nint.Zero && _oldWndProc != nint.Zero)
        {
            NativeMethods.SetWindowLongPtr(_hwnd, NativeMethods.GWLP_WNDPROC, _oldWndProc);
            _oldWndProc = nint.Zero;
        }

        if (_ownsIcon && _hIcon != nint.Zero)
        {
            NativeMethods.DestroyIcon(_hIcon);
            _hIcon = nint.Zero;
        }

        _wndProcDelegate = null;
    }
}
