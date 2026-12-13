using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Microsoft.UI.Content;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using Windows.Foundation;
using Windows.Graphics;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.Input.KeyboardAndMouse;
using Windows.Win32.UI.WindowsAndMessaging;
using WinRT.Interop;

namespace PhoenixReadCopilot.Controls.Components;

internal sealed partial class WindowContextMenu : MenuFlyout
{
    private const nuint SubclassId = 0x22001;
    private const int StandardMenuItemCount = 7;
    private const int NonResizableMenuItemCount = 2;
    private const double ForceItemHeight = 32.0;
    private static readonly Thickness ForceItemPadding = new(8, 5, 5, 5);

    private WeakReference<Window>? _windowRef;
    private ContentCoordinateConverter? _coordinateConverter;
    private GCHandle _selfHandle;
    private HWND _hwnd;
    private bool _isSubclassed;
    private bool _isMaximized;
    private bool _isPaddingWorkaroundApplied;

    public WindowContextMenu()
    {
        InitializeComponent();
    }

    public WindowContextMenu(Window window)
        : this()
    {
        Window = window;
    }

    public Window? Window
    {
        get =>
            _windowRef is not null && _windowRef.TryGetTarget(out Window? window) ? window : null;
        set => AttachWindow(value);
    }

    private unsafe void AttachWindow(Window? window)
    {
        if (ReferenceEquals(Window, window))
        {
            return;
        }

        RemoveSubclassIfSet();
        _windowRef = null;
        _hwnd = HWND.Null;
        _coordinateConverter = null;

        if (window is null)
        {
            return;
        }

        _windowRef = new WeakReference<Window>(window);
        _hwnd = new HWND(WindowNative.GetWindowHandle(window));
        _coordinateConverter = ContentCoordinateConverter.CreateForWindowId(window.AppWindow.Id);

        _selfHandle = GCHandle.Alloc(this, GCHandleType.Normal);
        _isSubclassed = PInvoke.SetWindowSubclass(
            _hwnd,
            &WindowSubclassProc,
            SubclassId,
            unchecked((nuint)GCHandle.ToIntPtr(_selfHandle))
        );

        if (!_isSubclassed)
        {
            _selfHandle.Free();
            _selfHandle = default;
            return;
        }

        // 强制刷新一次最大化状态
        bool isZoomed = PInvoke.IsZoomed(_hwnd);
        _isMaximized = !isZoomed;
        UpdateMaximizedState(isZoomed);

        // 窗口样式为 32 位标志，GetWindowLong 在 x86/x64/ARM64 下通用
        int windowStyle = PInvoke.GetWindowLong(_hwnd, WINDOW_LONG_PTR_INDEX.GWL_STYLE);
        UpdateResizableState(((uint)windowStyle & (uint)WINDOW_STYLE.WS_THICKFRAME) != 0);

        InitializeMenuItemTexts();
    }

    private unsafe void RemoveSubclassIfSet()
    {
        if (_isSubclassed && !_hwnd.IsNull)
        {
            _isSubclassed = false;
            PInvoke.RemoveWindowSubclass(_hwnd, &WindowSubclassProc, SubclassId);
        }

        if (_selfHandle.IsAllocated)
        {
            _selfHandle.Free();
            _selfHandle = default;
        }
    }

    [UnmanagedCallersOnly(CallConvs = new[] { typeof(CallConvStdcall) })]
    private static unsafe LRESULT WindowSubclassProc(
        HWND hWnd,
        uint msg,
        WPARAM wParam,
        LPARAM lParam,
        nuint uIdSubclass,
        nuint dwRefData
    )
    {
        if (
            dwRefData != 0
            && GCHandle.FromIntPtr(unchecked((nint)dwRefData)).Target is WindowContextMenu self
        )
        {
            switch (msg)
            {
                case PInvoke.WM_CONTEXTMENU:
                    // 忽略来自子窗口的右键菜单消息
                    if (unchecked((void*)wParam.Value) != hWnd.Value)
                    {
                        break;
                    }
                    goto case PInvoke.WM_NCRBUTTONUP;

                case PInvoke.WM_NCRBUTTONDOWN:
                case PInvoke.WM_NCRBUTTONUP:
                    if (self.TryShowAtPointer(lParam))
                    {
                        return new LRESULT(0);
                    }
                    break;

                case PInvoke.WM_SYSCOMMAND:
                    if (self.TryShowOnAltSpace(wParam, lParam))
                    {
                        return new LRESULT(0);
                    }
                    break;

                case PInvoke.WM_SIZE:
                    self.UpdateMaximizedState(wParam.Value == PInvoke.SIZE_MAXIMIZED);
                    break;

                case PInvoke.WM_STYLECHANGED:
                    if (
                        unchecked((int)wParam.Value) == (int)WINDOW_LONG_PTR_INDEX.GWL_STYLE
                        && lParam.Value != 0
                    )
                    {
                        STYLESTRUCT* styleStruct = (STYLESTRUCT*)lParam.Value;
                        self.UpdateResizableState(
                            (styleStruct->styleNew & (uint)WINDOW_STYLE.WS_THICKFRAME) != 0
                        );
                    }
                    break;

                case PInvoke.WM_NCDESTROY:
                    self.RemoveSubclassIfSet();
                    break;
            }
        }

        return PInvoke.DefSubclassProc(hWnd, msg, wParam, lParam);
    }

    private bool TryShowAtPointer(LPARAM lParam)
    {
        if (PrepareMenu() is null || _coordinateConverter is null)
        {
            return false;
        }

        int screenX = unchecked((short)(lParam.Value & 0xFFFF));
        int screenY = unchecked((short)((lParam.Value >> 16) & 0xFFFF));
        Point localPoint = _coordinateConverter.ConvertScreenToLocal(
            new PointInt32(screenX, screenY)
        );
        uint dpi = PInvoke.GetDpiForWindow(_hwnd);

        FlyoutShowOptions options = new()
        {
            ShowMode = FlyoutShowMode.Standard,
            Position = new Point(
                UnscaleForDpi(localPoint.X, dpi),
                UnscaleForDpi(localPoint.Y, dpi)
            ),
        };

        ShowWithPaddingWorkaround(options);
        return true;
    }

    private bool TryShowOnAltSpace(WPARAM wParam, LPARAM lParam)
    {
        // wParam 低 4 位为系统内部保留位；窗口最小化时交给系统原生菜单处理
        if (
            (wParam.Value & 0xFFF0) != PInvoke.SC_KEYMENU
            || lParam.Value != (nint)VIRTUAL_KEY.VK_SPACE
            || PInvoke.IsIconic(_hwnd)
        )
        {
            return false;
        }

        Window? window = PrepareMenu();
        if (window is null)
        {
            return false;
        }

        DowngradeNextKeyboardFocus();

        AppWindowTitleBar titleBar = window.AppWindow.TitleBar;
        int titleBarHeight = titleBar.ExtendsContentIntoTitleBar ? titleBar.Height : 0;
        uint dpi = PInvoke.GetDpiForWindow(_hwnd);

        FlyoutShowOptions options = new()
        {
            ShowMode = FlyoutShowMode.Standard,
            Position = new Point(0, UnscaleForDpi(titleBarHeight, dpi)),
        };

        ShowWithPaddingWorkaround(options);
        return true;
    }

    private Window? PrepareMenu()
    {
        Window? window = Window;
        if (window is null)
        {
            return null;
        }

        XamlRoot? xamlRoot = window.Content?.XamlRoot;
        if (xamlRoot is null)
        {
            return null;
        }

        if (!ReferenceEquals(XamlRoot, xamlRoot))
        {
            XamlRoot = xamlRoot;
        }

        return window;
    }

    private void ShowWithPaddingWorkaround(FlyoutShowOptions options)
    {
        // 修复 WinUI 3 Issue #7374：首次弹出 MenuFlyout 时误用触控模式宽边距的问题
        if (!_isPaddingWorkaroundApplied)
        {
            ApplyItemPaddingWorkaround(Items);
            _isPaddingWorkaroundApplied = true;
        }

        ShowAt(null, options);
    }

    private void DowngradeNextKeyboardFocus()
    {
        Opened -= OnOpenedDowngradeKeyboardFocus;
        Opened += OnOpenedDowngradeKeyboardFocus;
    }

    private void OnOpenedDowngradeKeyboardFocus(object? sender, object e)
    {
        Opened -= OnOpenedDowngradeKeyboardFocus;

        if (
            XamlRoot is not null
            && FocusManager.GetFocusedElement(XamlRoot) is UIElement focusedElement
            && focusedElement.FocusState == FocusState.Keyboard
        )
        {
            focusedElement.Focus(FocusState.Pointer);
        }
    }

    private void InitializeMenuItemTexts()
    {
        HMENU systemMenu = PInvoke.GetSystemMenu(_hwnd, false);
        int systemMenuItemCount = PInvoke.GetMenuItemCount(systemMenu);

        if (systemMenuItemCount < NonResizableMenuItemCount)
        {
            throw new InvalidOperationException(
                $"Invalid system menu item count: {systemMenuItemCount}. Expected at least {NonResizableMenuItemCount} items."
            );
        }

        RestoreItem.Text = GetSystemMenuItemText(systemMenu, 0);

        string closeText = GetSystemMenuItemText(systemMenu, (uint)(systemMenuItemCount - 1));
        int tabIndex = closeText.IndexOf('\t');
        CloseItem.Text = tabIndex >= 0 ? closeText[..tabIndex] : closeText;

        if (systemMenuItemCount >= StandardMenuItemCount)
        {
            MoveItem.Text = GetSystemMenuItemText(systemMenu, 1);
            SizeItem.Text = GetSystemMenuItemText(systemMenu, 2);
            MinimizeItem.Text = GetSystemMenuItemText(systemMenu, 3);
            MaximizeItem.Text = GetSystemMenuItemText(systemMenu, 4);
        }

        if (systemMenuItemCount > StandardMenuItemCount)
        {
            AddAdditionalItems(systemMenu, systemMenuItemCount);
        }
    }

    private void AddAdditionalItems(HMENU systemMenu, int itemCount)
    {
        for (int i = StandardMenuItemCount - 1; i < itemCount - 1; i++)
        {
            MenuFlyoutItem item = new() { Text = GetSystemMenuItemText(systemMenu, (uint)i) };
            Items.Insert(Items.Count - 1, item);
        }
    }

    private static unsafe string GetSystemMenuItemText(HMENU hMenu, uint position)
    {
        char* buffer = stackalloc char[64];
        int length = PInvoke.GetMenuString(
            hMenu,
            position,
            new PWSTR(buffer),
            64,
            MENU_ITEM_FLAGS.MF_BYPOSITION
        );
        if (length <= 0)
        {
            return string.Empty;
        }

        Span<char> cleaned = stackalloc char[64];
        int written = 0;
        for (int i = 0; i < length; i++)
        {
            char ch = buffer[i];
            if (ch != '&')
            {
                cleaned[written++] = ch;
            }
        }

        return new string(cleaned[..written]);
    }

    private void UpdateMaximizedState(bool isMaximized)
    {
        if (_isMaximized == isMaximized)
        {
            return;
        }

        _isMaximized = isMaximized;
        RestoreItem.IsEnabled = isMaximized;
        SizeItem.IsEnabled = !isMaximized;
        MaximizeItem.IsEnabled = !isMaximized;
    }

    private void UpdateResizableState(bool isResizable)
    {
        Visibility visibility = isResizable ? Visibility.Visible : Visibility.Collapsed;
        RestoreItem.Visibility = visibility;
        SizeItem.Visibility = visibility;
        MaximizeItem.Visibility = visibility;
        MinimizeItem.Visibility = visibility;
        Separator.Visibility = visibility;
    }

    private static double UnscaleForDpi(double physicalPixels, uint dpi)
    {
        return dpi == 0 ? physicalPixels : physicalPixels * 96.0 / dpi;
    }

    private static void ApplyItemPaddingWorkaround(IList<MenuFlyoutItemBase> items)
    {
        foreach (MenuFlyoutItemBase item in items)
        {
            if (item is MenuFlyoutSeparator)
            {
                continue;
            }

            if (!HasCustomTemplate(item))
            {
                item.Height = ForceItemHeight;
                item.Padding = ForceItemPadding;
            }

            if (item is MenuFlyoutSubItem subItem)
            {
                ApplyItemPaddingWorkaround(subItem.Items);
            }
        }
    }

    private static bool HasCustomTemplate(Control control)
    {
        if (control.ReadLocalValue(Control.TemplateProperty) != DependencyProperty.UnsetValue)
        {
            return true;
        }

        Style? style = control.Style;
        while (style is not null)
        {
            foreach (SetterBase setterBase in style.Setters)
            {
                if (setterBase is Setter setter && setter.Property == Control.TemplateProperty)
                {
                    return true;
                }
            }

            style = style.BasedOn;
        }

        return false;
    }

    private void RestoreItem_Click(object sender, RoutedEventArgs e)
    {
        PInvoke.SendMessage(
            _hwnd,
            PInvoke.WM_SYSCOMMAND,
            new WPARAM(PInvoke.SC_RESTORE),
            new LPARAM(0)
        );
    }

    private void MoveItem_Click(object sender, RoutedEventArgs e)
    {
        Hide();
        PInvoke.SendMessage(
            _hwnd,
            PInvoke.WM_SYSCOMMAND,
            new WPARAM(PInvoke.SC_MOVE),
            new LPARAM(0)
        );
    }

    private void SizeItem_Click(object sender, RoutedEventArgs e)
    {
        Hide();
        PInvoke.SendMessage(
            _hwnd,
            PInvoke.WM_SYSCOMMAND,
            new WPARAM(PInvoke.SC_SIZE),
            new LPARAM(0)
        );
    }

    private void MinimizeItem_Click(object sender, RoutedEventArgs e)
    {
        // 修复 WinUI 3 Issue #11068
        Hide();
        PInvoke.SendMessage(
            _hwnd,
            PInvoke.WM_SYSCOMMAND,
            new WPARAM(PInvoke.SC_MINIMIZE),
            new LPARAM(0)
        );
    }

    private void MaximizeItem_Click(object sender, RoutedEventArgs e)
    {
        PInvoke.SendMessage(
            _hwnd,
            PInvoke.WM_SYSCOMMAND,
            new WPARAM(PInvoke.SC_MAXIMIZE),
            new LPARAM(0)
        );
    }

    private void CloseItem_Click(object sender, RoutedEventArgs e)
    {
        PInvoke.SendMessage(
            _hwnd,
            PInvoke.WM_SYSCOMMAND,
            new WPARAM(PInvoke.SC_CLOSE),
            new LPARAM(0)
        );
    }
}
