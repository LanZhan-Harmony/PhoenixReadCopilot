using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Microsoft.Extensions.Logging;
using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Hosting;
using Windows.Graphics;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Graphics.Gdi;
using Windows.Win32.UI.WindowsAndMessaging;
using ZLogger;

namespace Mpv.Core.WinUI;

/// <summary>
/// MPV 子窗口与透明 XAML Island 叠加宿主.
/// </summary>
public sealed partial class MpvIslandHost : IDisposable
{
    private const string WindowClassName = "MpvCoreIslandHostWindow";
    private static bool _isClassRegistered;
    private static readonly Lock _classLock = new();
    private static ILogger? _logger;

    /// <summary>
    /// 设置宿主层日志记录器.
    /// </summary>
    public static void SetLogger(ILogger? logger) => _logger = logger;

    internal static ILogger? Logger => _logger;

    private HWND _playerHwnd;
    private DesktopWindowXamlSource? _xamlSource;
    private RectInt32 _lastBounds;
    private bool _isVisible = true;
    private bool _isDisposed;

    /// <summary>
    /// 供 MPV 使用的底层子窗口句柄.
    /// </summary>
    public nint WindowHandle => _playerHwnd;

    /// <summary>
    /// 宿主是否已创建.
    /// </summary>
    public bool IsCreated => !_playerHwnd.IsNull && !_isDisposed;

    /// <summary>
    /// 创建 Win32 子窗口与透明 XAML 叠加岛.
    /// </summary>
    public unsafe void Create(nint parentHwnd, int x, int y, int width, int height)
    {
        if (IsCreated || parentHwnd == 0)
        {
            return;
        }

        _isDisposed = false;
        EnsureWindowClassRegistered();

        int safeWidth = Math.Max(1, width);
        int safeHeight = Math.Max(1, height);
        HWND parent = new(parentHwnd);

        fixed (char* classNamePtr = WindowClassName)
        fixed (char* windowNamePtr = "MpvIslandHost")
        {
            _playerHwnd = PInvoke.CreateWindowEx(
                WINDOW_EX_STYLE.WS_EX_NOACTIVATE,
                classNamePtr,
                windowNamePtr,
                WINDOW_STYLE.WS_CHILDWINDOW
                    | WINDOW_STYLE.WS_CLIPSIBLINGS
                    | WINDOW_STYLE.WS_CLIPCHILDREN,
                x,
                y,
                safeWidth,
                safeHeight,
                parent,
                HMENU.Null,
                PInvoke.GetModuleHandle((PCWSTR)null),
                null
            );
        }

        if (_playerHwnd.IsNull)
        {
            throw new InvalidOperationException(
                $"CreateWindowEx failed with error {Marshal.GetLastWin32Error()}."
            );
        }

        PInvoke.SetParent(_playerHwnd, parent);
        PInvoke.ShowWindow(
            _playerHwnd,
            _isVisible ? SHOW_WINDOW_CMD.SW_SHOWNOACTIVATE : SHOW_WINDOW_CMD.SW_HIDE
        );

        _xamlSource = new DesktopWindowXamlSource();
        _xamlSource.Initialize(Win32Interop.GetWindowIdFromWindow(_playerHwnd));
        _xamlSource.SiteBridge?.MoveAndResize(new RectInt32(0, 0, safeWidth, safeHeight));
        _xamlSource.SiteBridge?.MoveInZOrderAtTop();

        _lastBounds = new RectInt32(x, y, safeWidth, safeHeight);
    }

    /// <summary>
    /// 设置叠加在视频画面上的透明 XAML 内容.
    /// </summary>
    public void SetOverlayContent(UIElement? content)
    {
        if (_xamlSource is not null && !_isDisposed)
        {
            _xamlSource.Content = content;
        }
    }

    /// <summary>
    /// 更新子窗口及叠加岛位置和大小（物理像素）.
    /// </summary>
    public void UpdateBounds(int x, int y, int width, int height)
    {
        if (!IsCreated)
        {
            return;
        }

        int safeWidth = Math.Max(1, width);
        int safeHeight = Math.Max(1, height);
        RectInt32 nextBounds = new(x, y, safeWidth, safeHeight);
        if (nextBounds.Equals(_lastBounds))
        {
            return;
        }

        _lastBounds = nextBounds;
        PInvoke.SetWindowPos(
            _playerHwnd,
            HWND.Null,
            x,
            y,
            safeWidth,
            safeHeight,
            SET_WINDOW_POS_FLAGS.SWP_NOZORDER | SET_WINDOW_POS_FLAGS.SWP_NOACTIVATE
        );

        if (_xamlSource?.SiteBridge is { IsClosed: false } bridge)
        {
            bridge.MoveAndResize(new RectInt32(0, 0, safeWidth, safeHeight));
        }
    }

    /// <summary>
    /// 切换宿主子窗口可见性（用于页面缓存复用隐藏/显示）.
    /// </summary>
    public void SetVisible(bool visible)
    {
        _isVisible = visible;
        if (!IsCreated)
        {
            return;
        }

        PInvoke.ShowWindow(
            _playerHwnd,
            visible ? SHOW_WINDOW_CMD.SW_SHOWNOACTIVATE : SHOW_WINDOW_CMD.SW_HIDE
        );
    }

    /// <summary>
    /// 将输入焦点引导到叠加层 XAML 岛.
    /// </summary>
    public void FocusOverlay()
    {
        if (_xamlSource?.SiteBridge is { IsClosed: false } bridge)
        {
            nint islandHwnd = Win32Interop.GetWindowFromWindowId(bridge.WindowId);
            if (islandHwnd != 0)
            {
                PInvoke.SetFocus(new HWND(islandHwnd));
            }
        }
    }

    /// <summary>
    /// 在视频就绪后刷新宿主子窗口与叠加层 XAML 岛的合成帧，促使 DWM 重新采样下层画面.
    /// </summary>
    public void RefreshOverlayComposition()
    {
        if (!_isVisible || !IsCreated || _xamlSource?.SiteBridge is not { IsClosed: false } bridge)
        {
            return;
        }

        const SET_WINDOW_POS_FLAGS flags =
            SET_WINDOW_POS_FLAGS.SWP_NOMOVE
            | SET_WINDOW_POS_FLAGS.SWP_NOSIZE
            | SET_WINDOW_POS_FLAGS.SWP_NOZORDER
            | SET_WINDOW_POS_FLAGS.SWP_NOACTIVATE
            | SET_WINDOW_POS_FLAGS.SWP_FRAMECHANGED;

        bridge.MoveInZOrderAtTop();
        PInvoke.SetWindowPos(_playerHwnd, HWND.Null, 0, 0, 0, 0, flags);

        nint islandHwnd = Win32Interop.GetWindowFromWindowId(bridge.WindowId);
        if (islandHwnd != 0)
        {
            PInvoke.SetWindowPos(new HWND(islandHwnd), HWND.Null, 0, 0, 0, 0, flags);
        }
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        if (_isDisposed)
        {
            return;
        }

        _isDisposed = true;

        if (_xamlSource is not null)
        {
            try
            {
                _xamlSource.Content = null;
                _xamlSource.Dispose();
            }
            catch (Exception ex)
            {
                _logger?.ZLogWarning(ex, $"Failed to dispose DesktopWindowXamlSource");
            }

            _xamlSource = null;
        }

        if (!_playerHwnd.IsNull)
        {
            PInvoke.DestroyWindow(_playerHwnd);
            _playerHwnd = HWND.Null;
        }
    }

    private static unsafe void EnsureWindowClassRegistered()
    {
        if (_isClassRegistered)
        {
            return;
        }

        lock (_classLock)
        {
            if (_isClassRegistered)
            {
                return;
            }

            fixed (char* classNamePtr = WindowClassName)
            {
                WNDCLASSEXW wndClass = new()
                {
                    cbSize = (uint)Marshal.SizeOf<WNDCLASSEXW>(),
                    lpfnWndProc = &WindowProc,
                    hInstance = PInvoke.GetModuleHandle((PCWSTR)null),
                    hbrBackground = new HBRUSH(
                        PInvoke.GetStockObject(GET_STOCK_OBJECT_FLAGS.BLACK_BRUSH).Value
                    ),
                    lpszClassName = classNamePtr,
                };

                ushort atom = PInvoke.RegisterClassEx(in wndClass);
                if (atom != 0)
                {
                    _isClassRegistered = true;
                }
                else
                {
                    int win32Error = Marshal.GetLastWin32Error();
                    _logger?.ZLogError($"RegisterClassEx failed win32Error={win32Error}");
                }
            }
        }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static LRESULT WindowProc(HWND hWnd, uint msg, WPARAM wParam, LPARAM lParam) =>
        PInvoke.DefWindowProc(hWnd, msg, wParam, lParam);
}
