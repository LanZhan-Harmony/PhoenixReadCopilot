using System.Runtime.InteropServices;
using Microsoft.Extensions.Logging;
using Microsoft.Win32;
using Windows.UI;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.System.Com;
using Windows.Win32.UI.Shell;
using ZLogger;

namespace PhoenixReadCopilot.Helpers.Backdrops;

internal readonly record struct TenMicaWallpaperInfo(string Path, Color SolidColor, RECT Rect);

internal readonly record struct TenMicaRegistryWatchOptions(
    bool Wallpaper,
    bool Background,
    bool TranscodedImageCache
);

internal static class TenMicaRegistry
{
    internal static string GetWallpaperPath()
    {
        using RegistryKey? key = Registry.CurrentUser.OpenSubKey(@"Control Panel\Desktop");
        return key?.GetValue("Wallpaper") as string ?? string.Empty;
    }

    internal static string GetBackgroundValue()
    {
        using RegistryKey? key = Registry.CurrentUser.OpenSubKey(@"Control Panel\Colors");
        return key?.GetValue("Background") as string ?? string.Empty;
    }

    internal static Color GetBackgroundColor()
    {
        string raw = GetBackgroundValue();
        string[] parts = raw.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (
            parts.Length >= 3
            && uint.TryParse(parts[0], out uint r)
            && uint.TryParse(parts[1], out uint g)
            && uint.TryParse(parts[2], out uint b)
        )
        {
            return Color.FromArgb(
                255,
                (byte)Math.Min(r, 255u),
                (byte)Math.Min(g, 255u),
                (byte)Math.Min(b, 255u)
            );
        }

        return Color.FromArgb(255, 0, 0, 0);
    }

    internal static List<byte[]> GetTranscodedImageCaches()
    {
        List<byte[]> result = [];
        using RegistryKey? key = Registry.CurrentUser.OpenSubKey(@"Control Panel\Desktop");
        if (key is null)
        {
            return result;
        }

        if (key.GetValue("TranscodedImageCache") is not byte[] first)
        {
            return result;
        }

        result.Add(first);
        for (int i = 0; ; i++)
        {
            if (key.GetValue($"TranscodedImageCache_{i:D3}") is not byte[] next)
            {
                return result;
            }

            result.Add(next);
        }
    }
}

internal sealed class TenMicaRegistryWatcher : IDisposable
{
    private readonly Action _onChanged;
    private readonly Action _onError;
    private readonly TenMicaRegistryWatchOptions _options;
    private readonly CancellationTokenSource _cts = new();
    private readonly ILogger<TenMicaRegistryWatcher>? _logger =
        TenMicaLogHelper.TryGetLogger<TenMicaRegistryWatcher>();

    private string _wallpaperValue;
    private string _backgroundValue;
    private List<byte[]> _transcodedImagesValue;

    internal TenMicaRegistryWatcher(
        Action onChanged,
        Action onError,
        TenMicaRegistryWatchOptions options
    )
    {
        _onChanged = onChanged;
        _onError = onError;
        _options = options;

        _wallpaperValue = TenMicaRegistry.GetWallpaperPath();
        _backgroundValue = TenMicaRegistry.GetBackgroundValue();
        _transcodedImagesValue = TenMicaRegistry.GetTranscodedImageCaches();

        _ = Task.Run(() => PollLoopAsync(_cts.Token));
    }

    public void Dispose()
    {
        _cts.Cancel();
        _cts.Dispose();
    }

    private async Task PollLoopAsync(CancellationToken ct)
    {
        try
        {
            while (!ct.IsCancellationRequested)
            {
                if (HasWallpaperChanged() || HasTranscodedImageChanged() || HasBackgroundChanged())
                {
                    _onChanged();
                }

                await Task.Delay(TimeSpan.FromSeconds(1), ct).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException)
        {
            // 正常停止
        }
        catch (Exception ex)
        {
            _logger?.ZLogError(ex, $"[TenMicaRegistryWatcher] Registry polling loop failed.");
            _onError();
        }
    }

    private bool HasWallpaperChanged()
    {
        if (!_options.Wallpaper)
        {
            return false;
        }

        string current = TenMicaRegistry.GetWallpaperPath();
        if (string.Equals(_wallpaperValue, current, StringComparison.Ordinal))
        {
            return false;
        }

        _wallpaperValue = current;
        return true;
    }

    private bool HasBackgroundChanged()
    {
        if (!_options.Background)
        {
            return false;
        }

        string current = TenMicaRegistry.GetBackgroundValue();
        if (string.Equals(_backgroundValue, current, StringComparison.Ordinal))
        {
            return false;
        }

        _backgroundValue = current;
        return true;
    }

    private bool HasTranscodedImageChanged()
    {
        if (!_options.TranscodedImageCache)
        {
            return false;
        }

        List<byte[]> current = TenMicaRegistry.GetTranscodedImageCaches();
        if (AreByteListEqual(_transcodedImagesValue, current))
        {
            return false;
        }

        _transcodedImagesValue = current;
        return true;
    }

    private static bool AreByteListEqual(List<byte[]> a, List<byte[]> b)
    {
        if (a.Count != b.Count)
        {
            return false;
        }

        for (int i = 0; i < a.Count; i++)
        {
            if (!a[i].AsSpan().SequenceEqual(b[i]))
            {
                return false;
            }
        }

        return true;
    }
}

internal sealed unsafe class TenMicaWallpaperManager : IDisposable
{
    private static readonly Guid ClsidDesktopWallpaper = new(
        "C2CF3110-460E-4FC1-B9D0-8A1C0C9CC4BD"
    );
    private static readonly Guid IidDesktopWallpaper = new("B92B56A9-8B55-4E14-9A89-0199BBB6F93B");

    private sealed class DesktopWallpaperUnavailableException : Exception;

    private readonly List<TenMicaWallpaperInfo> _wallpapers = [];
    private readonly ILogger<TenMicaWallpaperManager>? _logger =
        TenMicaLogHelper.TryGetLogger<TenMicaWallpaperManager>();
    private IDesktopWallpaper* _desktopWallpaper;
    private DESKTOP_WALLPAPER_POSITION _position = DESKTOP_WALLPAPER_POSITION.DWPOS_FILL;
    private bool _forceUpdate;

    internal IReadOnlyList<TenMicaWallpaperInfo> Wallpapers => _wallpapers;

    internal TenMicaWallpaperManager()
    {
        TryCreateDesktopWallpaper();
    }

    ~TenMicaWallpaperManager()
    {
        ReleaseDesktopWallpaper();
    }

    public void Dispose()
    {
        ReleaseDesktopWallpaper();
        GC.SuppressFinalize(this);
    }

    internal bool CheckUpdateNeeded()
    {
        bool updateNeeded = _forceUpdate;
        _forceUpdate = false;

        try
        {
            uint count = GetMonitorCount();
            List<TenMicaWallpaperInfo> updated = new((int)count);
            Color backgroundColor = TenMicaRegistry.GetBackgroundColor();

            for (uint i = 0; i < count; i++)
            {
                string monitorId = GetMonitorDevicePathAt(i);
                if (!TryGetMonitorRect(monitorId, out RECT rect))
                {
                    continue;
                }

                string path = GetWallpaperPath(monitorId);
                updated.Add(new TenMicaWallpaperInfo(path, backgroundColor, rect));
            }

            if (!AreWallpapersEqual(_wallpapers, updated))
            {
                _wallpapers.Clear();
                _wallpapers.AddRange(updated);
                updateNeeded = true;
                _logger?.ZLogInformation(
                    $"[TenMicaWallpaperManager] Wallpapers updated: Count={updated.Count}, BackgroundColor={backgroundColor}."
                );
            }

            return updateNeeded;
        }
        catch (DesktopWallpaperUnavailableException ex)
        {
            _logger?.ZLogWarning(
                ex,
                $"[TenMicaWallpaperManager] IDesktopWallpaper unavailable in CheckUpdateNeeded."
            );
            if (updateNeeded)
            {
                _forceUpdate = true;
            }

            return false;
        }
    }

    internal DESKTOP_WALLPAPER_POSITION GetPosition()
    {
        try
        {
            _position = CallWithRetry(dw =>
            {
                DESKTOP_WALLPAPER_POSITION position;
                dw->GetPosition(&position);
                return position;
            });
        }
        catch (DesktopWallpaperUnavailableException ex)
        {
            _logger?.ZLogWarning(
                ex,
                $"[TenMicaWallpaperManager] IDesktopWallpaper unavailable in GetPosition."
            );
        }
        catch (COMException ex)
        {
            _logger?.ZLogWarning(
                ex,
                $"[TenMicaWallpaperManager] GetPosition failed (HR=0x{ex.HResult:X8})."
            );
        }

        return _position;
    }

    private uint GetMonitorCount()
    {
        return CallWithRetry(dw =>
        {
            uint count;
            dw->GetMonitorDevicePathCount(&count);
            return count;
        });
    }

    private string GetMonitorDevicePathAt(uint index)
    {
        return CallWithRetry(dw =>
        {
            PWSTR monitorId = default;
            try
            {
                dw->GetMonitorDevicePathAt(index, &monitorId);
                return monitorId.Value != null ? new string(monitorId.Value) : string.Empty;
            }
            finally
            {
                if (monitorId.Value != null)
                {
                    PInvoke.CoTaskMemFree(monitorId.Value);
                }
            }
        });
    }

    private bool TryGetMonitorRect(string monitorId, out RECT rect)
    {
        try
        {
            RECT localRect = CallWithRetry(dw =>
            {
                RECT r;
                fixed (char* pId = monitorId)
                {
                    dw->GetMonitorRECT(new PCWSTR(pId), &r);
                }
                return r;
            });

            rect = localRect;
            return localRect.right > localRect.left && localRect.bottom > localRect.top;
        }
        catch (COMException ex)
        {
            _logger?.ZLogWarning(
                ex,
                $"[TenMicaWallpaperManager] TryGetMonitorRect failed (HR=0x{ex.HResult:X8})."
            );
            rect = default;
            return false;
        }
    }

    private string GetWallpaperPath(string monitorId)
    {
        return CallWithRetry(dw =>
        {
            PWSTR path = default;
            try
            {
                fixed (char* pId = monitorId)
                {
                    dw->GetWallpaper(new PCWSTR(pId), &path);
                }
                return path.Value != null ? new string(path.Value) : string.Empty;
            }
            finally
            {
                if (path.Value != null)
                {
                    PInvoke.CoTaskMemFree(path.Value);
                }
            }
        });
    }

    private delegate TResult DesktopWallpaperCall<out TResult>(IDesktopWallpaper* desktopWallpaper);

    private TResult CallWithRetry<TResult>(DesktopWallpaperCall<TResult> call)
    {
        if (_desktopWallpaper == null && !TryCreateDesktopWallpaper())
        {
            throw new DesktopWallpaperUnavailableException();
        }

        try
        {
            return call(_desktopWallpaper);
        }
        catch (COMException ex) when (IsRpcDisconnected(ex.HResult))
        {
            ReleaseDesktopWallpaper();
            if (!TryCreateDesktopWallpaper())
            {
                throw new DesktopWallpaperUnavailableException();
            }

            try
            {
                return call(_desktopWallpaper);
            }
            catch (COMException retryEx) when (IsRpcDisconnected(retryEx.HResult))
            {
                ReleaseDesktopWallpaper();
                throw new DesktopWallpaperUnavailableException();
            }
        }
    }

    private bool TryCreateDesktopWallpaper()
    {
        Guid clsid = ClsidDesktopWallpaper;
        Guid iid = IidDesktopWallpaper;
        IDesktopWallpaper* ptr = null;
        HRESULT hr = PInvoke.CoCreateInstance(&clsid, null, CLSCTX.CLSCTX_ALL, &iid, (void**)&ptr);

        if (hr.Succeeded && ptr != null)
        {
            _desktopWallpaper = ptr;
            return true;
        }

        _logger?.ZLogWarning(
            $"[TenMicaWallpaperManager] CoCreateInstance(IDesktopWallpaper) failed: HR=0x{hr.Value:X8}."
        );
        return false;
    }

    private void ReleaseDesktopWallpaper()
    {
        if (_desktopWallpaper != null)
        {
            _desktopWallpaper->Release();
            _desktopWallpaper = null;
        }
    }

    private static bool IsRpcDisconnected(int hr)
    {
        return hr
            is unchecked((int)0x800706BA) // RPC_S_SERVER_UNAVAILABLE
                or unchecked((int)0x800706BE) // RPC_S_CALL_FAILED
                or unchecked((int)0x800706BF) // RPC_S_CALL_FAILED_DNE
                or unchecked((int)0x800706B5) // RPC_S_UNKNOWN_IF
                or unchecked((int)0x80010108) // RPC_E_DISCONNECTED
                or unchecked((int)0x80010012) // RPC_E_SERVER_DIED
                or unchecked((int)0x80010013) // RPC_E_SERVER_DIED_DNE
                or unchecked((int)0x800401FD); // CO_E_OBJNOTCONNECTED
    }

    private static bool AreWallpapersEqual(
        List<TenMicaWallpaperInfo> previous,
        List<TenMicaWallpaperInfo> current
    )
    {
        if (previous.Count != current.Count)
        {
            return false;
        }

        for (int i = 0; i < previous.Count; i++)
        {
            TenMicaWallpaperInfo a = previous[i];
            TenMicaWallpaperInfo b = current[i];
            if (
                a.Rect.left != b.Rect.left
                || a.Rect.top != b.Rect.top
                || a.Rect.right != b.Rect.right
                || a.Rect.bottom != b.Rect.bottom
            )
            {
                return false;
            }

            bool aHasPath = !string.IsNullOrEmpty(a.Path);
            bool bHasPath = !string.IsNullOrEmpty(b.Path);
            if (aHasPath != bHasPath)
            {
                return false;
            }

            if (aHasPath)
            {
                if (!string.Equals(a.Path, b.Path, StringComparison.Ordinal))
                {
                    return false;
                }
            }
            else if (a.SolidColor != b.SolidColor)
            {
                return false;
            }
        }

        return true;
    }
}
