using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Microsoft.Extensions.Logging;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using PhoenixReadCopilot.Contracts.Services;
using PhoenixReadCopilot.Controls.Components;
using PhoenixReadCopilot.Core.Contracts.Services;
using PhoenixReadCopilot.Core.Enums;
using PhoenixReadCopilot.Core.Models.Settings;
using PhoenixReadCopilot.Strings;
using PhoenixReadCopilot.Windows;
using Windows.System;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.Input.KeyboardAndMouse;
using Windows.Win32.UI.Shell;
using WinRT.Interop;
using WinUIEx;
using ZLogger;
using DispatcherQueue = Microsoft.UI.Dispatching.DispatcherQueue;

namespace PhoenixReadCopilot.Services;

/// <summary>
/// 基于 Win32 RegisterHotKey 的全局老板键服务.
/// </summary>
internal sealed class BossKeyService : IBossKeyService, IDisposable
{
    private const int HotKeyId = 0xB055;
    private const nuint SubclassId = 0xB055;

    private static readonly unsafe SUBCLASSPROC _subclassProc = new(&WindowSubclassProc);
    private static BossKeyService? _instance;

    private readonly ISettingsService _settingsService;
    private readonly IWindowService _windowService;
    private readonly INotificationService _notificationService;
    private readonly DispatcherQueue _dispatcherQueue;
    private readonly ILogger<BossKeyService> _logger;

    private HWND _hwnd;
    private bool _isSubclassed;
    private bool _isRegistered;
    private bool _isSuspended;
    private bool _isDisposed;

    private AppSettings _settings => _settingsService.Settings;

    public BossKeyService(
        ISettingsService settingsService,
        IWindowService windowService,
        INotificationService notificationService,
        DispatcherQueue dispatcherQueue,
        ILogger<BossKeyService> logger
    )
    {
        _settingsService = settingsService;
        _windowService = windowService;
        _notificationService = notificationService;
        _dispatcherQueue = dispatcherQueue;
        _logger = logger;
        _instance = this;
    }

    /// <inheritdoc/>
    public void Initialize(MainWindow mainWindow)
    {
        if (_isDisposed)
        {
            return;
        }

        HWND hwnd = new(WindowNative.GetWindowHandle(mainWindow));
        if (hwnd.IsNull)
        {
            return;
        }

        if (_hwnd != hwnd)
        {
            DetachSubclass();
            _hwnd = hwnd;
            AttachSubclass();
            _settings.PropertyChanged -= OnSettingsPropertyChanged;
            _settings.PropertyChanged += OnSettingsPropertyChanged;
        }

        RefreshHotKeyRegistration(showFailureNotification: false);
    }

    /// <inheritdoc/>
    public void Suspend()
    {
        _isSuspended = true;
        UnregisterCurrentHotKey();
    }

    /// <inheritdoc/>
    public void Resume()
    {
        _isSuspended = false;
        RefreshHotKeyRegistration(showFailureNotification: true);
    }

    /// <inheritdoc/>
    public List<object> ParseShortcutKeys(string? hotKey)
    {
        if (string.IsNullOrWhiteSpace(hotKey))
        {
            hotKey = AppSettings.DefaultBossKey;
        }

        List<object> result = [];
        string[] parts = hotKey.Split(
            '+',
            StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries
        );
        foreach (string part in parts)
        {
            VirtualKey? vk = ParseVirtualKey(part);
            result.Add(new KeyVisualInfo { Key = vk, KeyName = NormalizeKeyDisplayName(part) });
        }

        return result;
    }

    /// <inheritdoc/>
    public string FormatShortcutKeys(IEnumerable<KeyVisualInfo> keys)
    {
        List<string> modifiers = [];
        string? primary = null;

        foreach (KeyVisualInfo info in keys)
        {
            if (info.Key is not VirtualKey vk)
            {
                continue;
            }

            if (IsModifierKey(vk))
            {
                string modName = vk switch
                {
                    VirtualKey.Control or VirtualKey.LeftControl or VirtualKey.RightControl =>
                        "Ctrl",
                    VirtualKey.Menu or VirtualKey.LeftMenu or VirtualKey.RightMenu => "Alt",
                    VirtualKey.Shift or VirtualKey.LeftShift or VirtualKey.RightShift => "Shift",
                    VirtualKey.LeftWindows or VirtualKey.RightWindows => "Win",
                    _ => info.KeyName,
                };
                if (!modifiers.Contains(modName))
                {
                    modifiers.Add(modName);
                }
            }
            else
            {
                primary = info.KeyName;
            }
        }

        if (primary is not null)
        {
            modifiers.Add(primary);
        }

        return string.Join('+', modifiers);
    }

    /// <inheritdoc/>
    public bool IsValidKeys(IReadOnlyList<KeyVisualInfo> keys)
    {
        int modifierCount = 0;
        int nonModifierCount = 0;

        foreach (KeyVisualInfo info in keys)
        {
            if (info.Key is VirtualKey vk && IsModifierKey(vk))
            {
                modifierCount++;
            }
            else
            {
                nonModifierCount++;
            }
        }

        return modifierCount >= 1 && nonModifierCount == 1;
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        if (_isDisposed)
        {
            return;
        }

        _isDisposed = true;
        _settings.PropertyChanged -= OnSettingsPropertyChanged;
        UnregisterCurrentHotKey();
        DetachSubclass();

        if (ReferenceEquals(_instance, this))
        {
            _instance = null;
        }
    }

    private void OnSettingsPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(AppSettings.IsBossKeyEnabled) or nameof(AppSettings.BossKey))
        {
            RefreshHotKeyRegistration(showFailureNotification: true);
        }
    }

    private void RefreshHotKeyRegistration(bool showFailureNotification)
    {
        UnregisterCurrentHotKey();

        if (_isDisposed || _isSuspended || _hwnd.IsNull || !_settings.IsBossKeyEnabled)
        {
            return;
        }

        if (
            !TryParseHotKey(_settings.BossKey, out HOT_KEY_MODIFIERS modifiers, out uint virtualKey)
        )
        {
            _logger.ZLogWarning($"Invalid boss key configuration: {_settings.BossKey}");
            return;
        }

        bool registered = PInvoke.RegisterHotKey(
            _hwnd,
            HotKeyId,
            modifiers | HOT_KEY_MODIFIERS.MOD_NOREPEAT,
            virtualKey
        );

        if (registered)
        {
            _isRegistered = true;
            _logger.ZLogInformation($"Boss key registered: {_settings.BossKey}");
        }
        else
        {
            int error = Marshal.GetLastWin32Error();
            _logger.ZLogWarning(
                $"Failed to register boss key '{_settings.BossKey}', Win32 error: {error}"
            );

            if (showFailureNotification)
            {
                _notificationService.ShowInAppNotification(
                    string.Format(Resources.BossKeyRegisterFailedFormat, _settings.BossKey),
                    NotificationType.Warning
                );
            }
        }
    }

    private void UnregisterCurrentHotKey()
    {
        if (!_isRegistered || _hwnd.IsNull)
        {
            return;
        }

        PInvoke.UnregisterHotKey(_hwnd, HotKeyId);
        _isRegistered = false;
    }

    private unsafe void AttachSubclass()
    {
        if (_isSubclassed || _hwnd.IsNull)
        {
            return;
        }

        if (PInvoke.SetWindowSubclass(_hwnd, _subclassProc, SubclassId, 0))
        {
            _isSubclassed = true;
        }
    }

    private unsafe void DetachSubclass()
    {
        if (!_isSubclassed || _hwnd.IsNull)
        {
            return;
        }

        PInvoke.RemoveWindowSubclass(_hwnd, _subclassProc, SubclassId);
        _isSubclassed = false;
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static LRESULT WindowSubclassProc(
        HWND hWnd,
        uint uMsg,
        WPARAM wParam,
        LPARAM lParam,
        nuint uIdSubclass,
        nuint dwRefData
    )
    {
        if (uMsg == PInvoke.WM_HOTKEY && (int)wParam.Value == HotKeyId)
        {
            _instance?._dispatcherQueue.TryEnqueue(_instance.TriggerBossKey);
            return new LRESULT(0);
        }

        if (uMsg == PInvoke.WM_NCDESTROY && _instance is not null)
        {
            _instance.UnregisterCurrentHotKey();
            _instance.DetachSubclass();
        }

        return PInvoke.DefSubclassProc(hWnd, uMsg, wParam, lParam);
    }

    private void TriggerBossKey()
    {
        if (_isSuspended || _isDisposed)
        {
            return;
        }

        List<Window> windows = [.. _windowService.Windows];

        foreach (Window window in windows)
        {
            try
            {
                if (window is MainWindow mainWindow)
                {
                    mainWindow.PauseIfInPlayer();
                }
                else if (window is PlayerWindow playerWindow)
                {
                    playerWindow.PauseIfInPlayer();
                }
            }
            catch (Exception ex)
            {
                _logger.ZLogError(ex, $"Failed to pause player in window {window.GetType().Name}.");
            }
        }

        foreach (Window window in windows)
        {
            try
            {
                AppWindowPresenterKind presenterKind = window.AppWindow.Presenter.Kind;
                if (
                    presenterKind
                    is AppWindowPresenterKind.FullScreen
                        or AppWindowPresenterKind.CompactOverlay
                )
                {
                    window.SetWindowPresenter(AppWindowPresenterKind.Default);
                    if (window is IPlayerHostWindow hostWindow)
                    {
                        hostWindow.ExitPlayerHostMode();
                    }
                }

                if (window.AppWindow.Presenter is OverlappedPresenter overlapped)
                {
                    overlapped.Minimize();
                }
                else if (window is WindowEx windowEx)
                {
                    windowEx.Minimize();
                }
            }
            catch (Exception ex)
            {
                _logger.ZLogError(ex, $"Failed to minimize window {window.GetType().Name}.");
            }
        }
    }

    private static bool TryParseHotKey(
        string? hotKey,
        out HOT_KEY_MODIFIERS modifiers,
        out uint virtualKey
    )
    {
        modifiers = default;
        virtualKey = 0;

        if (string.IsNullOrWhiteSpace(hotKey))
        {
            return false;
        }

        string[] parts = hotKey.Split(
            '+',
            StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries
        );
        int nonModifierCount = 0;

        foreach (string part in parts)
        {
            switch (part.ToUpperInvariant())
            {
                case "CTRL":
                case "CONTROL":
                    modifiers |= HOT_KEY_MODIFIERS.MOD_CONTROL;
                    break;
                case "ALT":
                case "MENU":
                    modifiers |= HOT_KEY_MODIFIERS.MOD_ALT;
                    break;
                case "SHIFT":
                    modifiers |= HOT_KEY_MODIFIERS.MOD_SHIFT;
                    break;
                case "WIN":
                case "WINDOWS":
                    modifiers |= HOT_KEY_MODIFIERS.MOD_WIN;
                    break;
                default:
                    if (ParseVirtualKey(part) is VirtualKey vk && vk != VirtualKey.None)
                    {
                        virtualKey = (uint)vk;
                        nonModifierCount++;
                    }
                    else
                    {
                        return false;
                    }
                    break;
            }
        }

        return modifiers != default && nonModifierCount == 1 && virtualKey != 0;
    }

    private static bool IsModifierKey(VirtualKey key) =>
        key
            is VirtualKey.Control
                or VirtualKey.LeftControl
                or VirtualKey.RightControl
                or VirtualKey.Shift
                or VirtualKey.LeftShift
                or VirtualKey.RightShift
                or VirtualKey.Menu
                or VirtualKey.LeftMenu
                or VirtualKey.RightMenu
                or VirtualKey.LeftWindows
                or VirtualKey.RightWindows;

    private static string NormalizeKeyDisplayName(string part) =>
        part.ToUpperInvariant() switch
        {
            "CTRL" or "CONTROL" => "Ctrl",
            "ALT" or "MENU" => "Alt",
            "SHIFT" => "Shift",
            "WIN" or "WINDOWS" => "Win",
            _ => part,
        };

    private static VirtualKey? ParseVirtualKey(string part) =>
        part switch
        {
            "Ctrl" or "Control" => VirtualKey.Control,
            "Alt" or "Menu" => VirtualKey.Menu,
            "Shift" => VirtualKey.Shift,
            "Win" or "Windows" => VirtualKey.LeftWindows,
            "CapsLock" => VirtualKey.CapitalLock,
            "NumLock" => VirtualKey.NumberKeyLock,
            "ScrollLock" => VirtualKey.Scroll,
            "Num0" => VirtualKey.NumberPad0,
            "Num1" => VirtualKey.NumberPad1,
            "Num2" => VirtualKey.NumberPad2,
            "Num3" => VirtualKey.NumberPad3,
            "Num4" => VirtualKey.NumberPad4,
            "Num5" => VirtualKey.NumberPad5,
            "Num6" => VirtualKey.NumberPad6,
            "Num7" => VirtualKey.NumberPad7,
            "Num8" => VirtualKey.NumberPad8,
            "Num9" => VirtualKey.NumberPad9,
            "0" => VirtualKey.Number0,
            "1" => VirtualKey.Number1,
            "2" => VirtualKey.Number2,
            "3" => VirtualKey.Number3,
            "4" => VirtualKey.Number4,
            "5" => VirtualKey.Number5,
            "6" => VirtualKey.Number6,
            "7" => VirtualKey.Number7,
            "8" => VirtualKey.Number8,
            "9" => VirtualKey.Number9,
            "/" => (VirtualKey)191,
            "`" => (VirtualKey)192,
            "-" => (VirtualKey)189,
            "=" => (VirtualKey)187,
            "[" => (VirtualKey)219,
            "]" => (VirtualKey)221,
            "\\" => (VirtualKey)220,
            "'" => (VirtualKey)222,
            ";" => (VirtualKey)186,
            "," => (VirtualKey)188,
            "." => (VirtualKey)190,
            "Volume Mute" => (VirtualKey)173,
            "Volume Down" => (VirtualKey)174,
            "Volume Up" => (VirtualKey)175,
            _ => Enum.TryParse(part, ignoreCase: true, out VirtualKey vk) ? vk : null,
        };
}
