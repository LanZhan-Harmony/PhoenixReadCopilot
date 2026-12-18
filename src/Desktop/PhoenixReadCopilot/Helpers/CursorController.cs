using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.Accessibility;
using Windows.Win32.UI.WindowsAndMessaging;

namespace PhoenixReadCopilot.Helpers;

public static partial class CursorController
{
    private const string PopupBridgeClassName = "Microsoft.UI.Content.PopupWindowSiteBridge";

    private static bool _isWorkaroundApplied;
    private static HWINEVENTHOOK _winEventHook;

    public static readonly DependencyProperty TypeProperty = DependencyProperty.RegisterAttached(
        "Type",
        typeof(InputSystemCursorShape),
        typeof(CursorController),
        new PropertyMetadata(InputSystemCursorShape.Arrow, OnCursorTypeChanged)
    );

    public static InputSystemCursorShape GetType(UIElement element)
    {
        return (InputSystemCursorShape)element.GetValue(TypeProperty);
    }

    public static void SetType(UIElement element, InputSystemCursorShape value)
    {
        element.SetValue(TypeProperty, value);
    }

    /// <summary>
    /// 修复 WinUI 3 Popup/MenuFlyout/ToolTip 宿主窗口类缺少默认光标导致的鼠标指针卡住问题。
    /// 请在 UI 线程调用（如 App.OnLaunched）。
    /// </summary>
    public static unsafe void ApplyCursorWorkaround()
    {
        if (_isWorkaroundApplied || !_winEventHook.IsNull)
        {
            return;
        }

        uint threadId = PInvoke.GetCurrentThreadId();

        // 1. 先尝试修补当前线程已经存在的 PopupWindowSiteBridge
        PInvoke.EnumThreadWindows(threadId, &EnumThreadWindowProc, new LPARAM(0));
        if (_isWorkaroundApplied)
        {
            return;
        }

        // 2. 尚未创建时，挂一次性窗口创建钩子，首个弹窗宿主创建后自动修补并卸载
        _winEventHook = PInvoke.SetWinEventHook(
            PInvoke.EVENT_OBJECT_CREATE,
            PInvoke.EVENT_OBJECT_CREATE,
            HMODULE.Null,
            &OnWinEvent,
            0,
            threadId,
            PInvoke.WINEVENT_OUTOFCONTEXT
        );
    }

    private static void OnCursorTypeChanged(
        DependencyObject d,
        DependencyPropertyChangedEventArgs e
    )
    {
        if (d is UIElement element && e.NewValue is InputSystemCursorShape shape)
        {
            SetProtectedCursor(element, InputSystemCursor.Create(shape));
        }
    }

    [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "set_ProtectedCursor")]
    private static extern void SetProtectedCursor(UIElement element, InputCursor? value);

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static BOOL EnumThreadWindowProc(HWND hwnd, LPARAM lParam)
    {
        if (TryPatchPopupWindowClass(hwnd))
        {
            _isWorkaroundApplied = true;
            return false;
        }

        return true;
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static void OnWinEvent(
        HWINEVENTHOOK hWinEventHook,
        uint eventType,
        HWND hwnd,
        int idObject,
        int idChild,
        uint idEventThread,
        uint dwmsEventTime
    )
    {
        if (idObject != (int)OBJECT_IDENTIFIER.OBJID_WINDOW || idChild != 0 || hwnd.IsNull)
        {
            return;
        }

        if (TryPatchPopupWindowClass(hwnd))
        {
            _isWorkaroundApplied = true;
            if (!_winEventHook.IsNull)
            {
                PInvoke.UnhookWinEvent(_winEventHook);
                _winEventHook = HWINEVENTHOOK.Null;
            }
        }
    }

    private static unsafe bool TryPatchPopupWindowClass(HWND hwnd)
    {
        char* buffer = stackalloc char[64];
        int length = PInvoke.GetClassName(hwnd, new PWSTR(buffer), 64);
        if (length <= 0)
        {
            return false;
        }

        if (!new ReadOnlySpan<char>(buffer, length).SequenceEqual(PopupBridgeClassName))
        {
            return false;
        }

        bool hasCursor = Environment.Is64BitProcess
            ? GetClassLongPtr((nint)hwnd.Value, (int)GET_CLASS_LONG_INDEX.GCLP_HCURSOR) != 0
            : PInvoke.GetClassLong(hwnd, GET_CLASS_LONG_INDEX.GCLP_HCURSOR) != 0;

        if (!hasCursor)
        {
            HCURSOR arrowCursor = PInvoke.LoadCursor(HINSTANCE.Null, PInvoke.IDC_ARROW);
            if (!arrowCursor.IsNull)
            {
                if (Environment.Is64BitProcess)
                {
                    SetClassLongPtr(
                        (nint)hwnd.Value,
                        (int)GET_CLASS_LONG_INDEX.GCLP_HCURSOR,
                        (nint)arrowCursor.Value
                    );
                }
                else
                {
                    PInvoke.SetClassLong(
                        hwnd,
                        GET_CLASS_LONG_INDEX.GCLP_HCURSOR,
                        unchecked((int)(nint)arrowCursor.Value)
                    );
                }
            }
        }

        return true;
    }

    [LibraryImport("user32.dll", EntryPoint = "GetClassLongPtrW", SetLastError = true)]
    private static partial nint GetClassLongPtr(nint hWnd, int nIndex);

    [LibraryImport("user32.dll", EntryPoint = "SetClassLongPtrW", SetLastError = true)]
    private static partial nint SetClassLongPtr(nint hWnd, int nIndex, nint dwNewLong);
}
