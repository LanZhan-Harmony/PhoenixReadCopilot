using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using PhoenixReadCopilot.Contracts.Services;
using Windows.System;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.WindowsAndMessaging;

namespace PhoenixReadCopilot.Services;

/// <summary>
/// 基于 Win32 全局低级键盘钩子的键盘监听服务.
/// </summary>
internal sealed class GlobalKeyboardHookService : IGlobalKeyboardHookService, IDisposable
{
    private const int WM_KEYDOWN = 0x0100;
    private const int WM_KEYUP = 0x0101;

    private static readonly unsafe HOOKPROC _procKeyboard = new(&HookKeyboardCallback);
    private static GlobalKeyboardHookService? _instance;
    private UnhookWindowsHookExSafeHandle? _keyboardHookId;

    /// <inheritdoc/>
    public event EventHandler<PlayerKeyboardEventArgs>? KeyDown;

    /// <inheritdoc/>
    public event EventHandler<PlayerKeyboardEventArgs>? KeyUp;

    public GlobalKeyboardHookService()
    {
        _instance = this;
    }

    /// <inheritdoc/>
    public void Start()
    {
        if (_keyboardHookId is { IsInvalid: false, IsClosed: false })
        {
            return;
        }

        _keyboardHookId = SetHook(_procKeyboard, WINDOWS_HOOK_ID.WH_KEYBOARD_LL);
    }

    /// <inheritdoc/>
    public void Stop()
    {
        if (_keyboardHookId is not { IsInvalid: false, IsClosed: false })
        {
            return;
        }

        PInvoke.UnhookWindowsHookEx(new HHOOK(_keyboardHookId.DangerousGetHandle()));
        _keyboardHookId.Dispose();
        _keyboardHookId = null;
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        Stop();
        if (ReferenceEquals(_instance, this))
        {
            _instance = null;
        }
    }

    private static unsafe UnhookWindowsHookExSafeHandle SetHook(
        HOOKPROC proc,
        WINDOWS_HOOK_ID hookId
    )
    {
        using Process curProcess = Process.GetCurrentProcess();
        using ProcessModule? curModule = curProcess.MainModule;
        return PInvoke.SetWindowsHookEx(
            hookId,
            proc,
            PInvoke.GetModuleHandle(curModule?.ModuleName),
            0
        );
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static LRESULT HookKeyboardCallback(int nCode, WPARAM wParam, LPARAM lParam)
    {
        if (nCode >= 0 && wParam.Value is WM_KEYDOWN or WM_KEYUP)
        {
            int vkCode = Marshal.ReadInt32(lParam);
            bool isCtrlPressed = (PInvoke.GetKeyState((int)VirtualKey.Control) & 0x8000) != 0;
            PlayerKeyboardEventArgs args = new(vkCode, isCtrlPressed);

            if (wParam.Value == WM_KEYDOWN)
            {
                _instance?.KeyDown?.Invoke(_instance, args);
            }
            else
            {
                _instance?.KeyUp?.Invoke(_instance, args);
            }

            if (args.Handled)
            {
                return new LRESULT(1);
            }
        }

        return PInvoke.CallNextHookEx(HHOOK.Null, nCode, wParam, lParam);
    }
}
