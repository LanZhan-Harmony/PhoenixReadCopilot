using System.Runtime.InteropServices;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Mpv.Core.Enums;
using Mpv.Core.Interop;
using Mpv.Core.Models;
using ZLogger;
using static Mpv.Core.Enums.MpvClientProperties;

namespace Mpv.Core;

/// <summary>
/// MPV 客户端.
/// </summary>
public sealed partial class MpvClient : IAsyncDisposable
{
    private readonly ILogger _logger;
    private readonly MpvInteropHandle _handle;
    private Task? _eventLoopTask;
    private CancellationTokenSource? _eventCts;
    private double? _cachedDuration;
    private MpvPlayerSnapshot? _cachedSnapshot;
    private long _currentPlaylistEntryId;
    private long _stateQuerySeq;
    private nint _lastWindowHandle;

    /// <summary>
    /// Initialize a new instance of the <see cref="MpvClient"/> class.
    /// </summary>
    internal MpvClient(MpvInteropHandle handle, ILogger? logger = null)
    {
        _handle = handle;
        _logger = logger ?? new NullLogger<MpvClient>();
    }

    /// <summary>
    /// 数据通知事件.
    /// </summary>
    public event EventHandler<MpvClientNotifyEventArgs>? DataNotify;

    /// <summary>
    /// 是否已初始化.
    /// </summary>
    public bool IsInitialized { get; private set; }

    /// <summary>
    /// 是否已经被释放.
    /// </summary>
    public bool IsDisposed { get; private set; }

    /// <summary>
    /// MPV 句柄.
    /// </summary>
    internal MpvInteropHandle Handle => _handle;

    /// <summary>
    /// 指定自定义 libmpv 动态库路径并初始化导入解析器.
    /// </summary>
    /// <param name="mpvDllPath">libmpv 动态库完整路径.</param>
    public static void InitializeLibrary(string mpvDllPath) =>
        MpvImportResolver.Initialize(mpvDllPath);

    /// <summary>
    /// 创建一个新的 MPV 实例.
    /// </summary>
    /// <param name="options">初始化选项.</param>
    /// <param name="logger">日志记录.</param>
    /// <returns><see cref="MpvClient"/>.</returns>
    public static async Task<MpvClient> CreateAsync(
        MpvInitializeOptions? options = null,
        ILogger? logger = null
    )
    {
        MpvInteropHandle instanceHandle = MpvNative.Create();
        MpvClient instance = new(instanceHandle, logger);
        await instance.InitializeAsync(options).ConfigureAwait(false);
        await ObservePropertyAsync(Duration, MpvFormat.Double);
        await ObservePropertyAsync(TimePosition, MpvFormat.Double);
        await ObservePropertyAsync(Volume, MpvFormat.Double);
        await ObservePropertyAsync(Speed, MpvFormat.Double);
        await ObservePropertyAsync(Pause, MpvFormat.Flag);
        await ObservePropertyAsync(CoreIdle, MpvFormat.Flag);
        await ObservePropertyAsync(PausedForCache, MpvFormat.Flag);
        await ObservePropertyAsync(Seeking, MpvFormat.Flag);
        await ObservePropertyAsync(EofReached, MpvFormat.Flag);
        await ObservePropertyAsync(FullScreen, MpvFormat.Flag);
        await ObservePropertyAsync(CompactOverlay, MpvFormat.Flag);
        return instance;

        // 无法预期会出现怎样的错误，这里直接抛出异常.
        async Task ObservePropertyAsync(string name, MpvFormat format)
        {
            MpvError errorCode = MpvError.Success;
            await Task.Run(() =>
                errorCode = MpvNative.ObserveProperty(instanceHandle, 0, name, format)
            );
            ThrowIfFailed(errorCode, $"Mpv | observe property {name} failed");
        }
    }

    /// <summary>
    /// 设置日志等级.
    /// </summary>
    /// <param name="level">等级.</param>
    /// <returns><see cref="Task"/>.</returns>
    public async Task SetLogLevelAsync(MpvLogLevel level)
    {
        MpvError errorCode = MpvError.Success;
        string levelStr = level.ToMpvLogLevelString();
        await Task.Run(() => errorCode = MpvNative.RequestLogMessages(_handle, levelStr));
        ThrowIfFailed(errorCode, "Mpv | set log level failed");
    }

    /// <summary>
    /// 设置配置文件.
    /// </summary>
    /// <param name="filePath">配置文件地址.</param>
    /// <returns><see cref="Task"/>.</returns>
    public async Task SetConfigFileAsync(string filePath)
    {
        MpvError errorCode = MpvError.Success;
        await Task.Run(() => errorCode = MpvNative.LoadConfigFile(_handle, filePath));
        ThrowIfFailed(errorCode, "Mpv | load config file failed");
    }

    /// <summary>
    /// 是否开启闲置状态.
    /// </summary>
    /// <param name="idleEnable"><c>null</c> 对应 once, <c>true</c> 对应 yes, <c>false</c> 对应 no</param>
    /// <returns><see cref="Task"/>.</returns>
    public async Task UseIdleAsync(bool? idleEnable)
    {
        string state = idleEnable switch
        {
            null => "once",
            true => "yes",
            false => "no",
        };
        MpvError errorCode = MpvError.Success;
        await Task.Run(() => errorCode = MpvNative.SetOptionString(_handle, "idle", state));
        ThrowIfFailed(errorCode, "Mpv | set idle failed");
    }

    /// <summary>
    /// 是否允许保持开启状态（播放完成后保持最后一帧显示）.
    /// </summary>
    /// <param name="isKeepOpen">是否开启.</param>
    /// <param name="always">是否在播放列表多条目切换时也保持开启而不自动跳下一项.</param>
    /// <returns><see cref="Task"/>.</returns>
    public async Task UseKeepOpenAsync(bool isKeepOpen, bool always = false)
    {
        MpvError errorCode = MpvError.Success;
        string state = !isKeepOpen ? "no" : (always ? "always" : "yes");
        await Task.Run(() => errorCode = MpvNative.SetOptionString(_handle, "keep-open", state));
        ThrowIfFailed(errorCode, "Mpv | set keep open failed");
    }

    /// <summary>
    /// 初始化（启动事件轮询）.
    /// </summary>
    private void Run()
    {
        ObjectDisposedException.ThrowIf(IsDisposed, typeof(MpvClient));

        if (_eventCts is not null)
        {
            return;
        }

        _eventCts = new CancellationTokenSource();
        _eventLoopTask = Task.Run(
            () =>
            {
                try
                {
                    while (_eventCts is { Token.IsCancellationRequested: false })
                    {
                        nint eventPtr = MpvNative.WaitEvent(_handle, -1);
                        MpvEvent eventData = Marshal.PtrToStructure<MpvEvent>(eventPtr);
                        HandleEvent(eventData);

                        if (eventData.EventId == MpvEventId.Shutdown)
                        {
                            Shutdown?.Invoke(this, EventArgs.Empty);
                            break;
                        }
                    }
                }
                catch (Exception ex)
                {
                    _logger.ZLogError(ex, $"Event loop exited unexpectedly");
                }
            },
            _eventCts.Token
        );
    }

    /// <summary>
    /// 初始化 MPV 实例.
    /// </summary>
    /// <param name="options">初始化选项.</param>
    /// <returns><see cref="Task"/>.</returns>
    private async Task InitializeAsync(MpvInitializeOptions? options = null)
    {
        if (IsInitialized)
        {
            return;
        }

        MpvError errorCode = MpvError.Success;
        await Task.Run(() =>
        {
            if (options is not null)
            {
                void SetOption(string name, string? value)
                {
                    if (!string.IsNullOrEmpty(value))
                    {
                        ThrowIfFailed(
                            MpvNative.SetOptionString(_handle, name, value),
                            $"Instance | set --{name} failed"
                        );
                    }
                }

                void SetBoolOption(string name, bool? value)
                {
                    if (value is { } flag)
                    {
                        SetOption(name, flag ? "yes" : "no");
                    }
                }

                SetBoolOption("config", options.UseConfig);
                SetOption("config-dir", options.ConfigDirectory);
                SetOption("input-conf", options.InputConfigPath);
                SetBoolOption("load-scripts", options.LoadScripts);
                SetOption("script", options.ScriptPath);

                if (options.PlayerOperationMode is { } operationMode)
                {
                    string mode = operationMode switch
                    {
                        MpvPlayerOperationMode.PseudoGui => "pseudo-gui",
                        _ => "cplayer",
                    };
                    SetOption("player-operation-mode", mode);
                }
            }

            errorCode = MpvNative.Initialize(_handle);
        });

        ThrowIfFailed(errorCode, "Instance | initialize failed");
        Run();
        IsInitialized = true;
    }

    private static void ThrowIfFailed(MpvError errorCode, string message)
    {
        if (errorCode != MpvError.Success)
        {
            throw new MpvException(message, errorCode);
        }
    }

    /// <inheritdoc/>
    public async ValueTask DisposeAsync()
    {
        if (IsDisposed)
        {
            return;
        }

        IsDisposed = true;

        if (_eventCts is not null)
        {
            await _eventCts.CancelAsync();
            MpvNative.Wakeup(_handle);
            if (_eventLoopTask is not null)
            {
                try
                {
                    await _eventLoopTask.WaitAsync(TimeSpan.FromSeconds(1));
                }
                catch (Exception ex)
                {
                    _logger.ZLogWarning(ex, $"Event loop did not exit cleanly during dispose");
                }
            }

            _eventCts.Dispose();
            _eventCts = null;
        }

        await Task.Run(() => MpvNative.SetCommandString(_handle, "stop"));
        await Task.Run(() => MpvNative.Destroy(_handle));
    }

    private void SendNotify(MpvClientEventId id, object? data) =>
        DataNotify?.Invoke(this, new(id, data));
}
