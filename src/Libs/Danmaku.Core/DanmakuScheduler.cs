using System.Diagnostics;
using Danmaku.Core.Enums;
using Danmaku.Core.Models;

namespace Danmaku.Core;

/// <summary>
/// 弹幕调度器 - 负责时间队列管理和弹幕列表调度.
/// </summary>
internal sealed class DanmakuScheduler : IDisposable
{
    private readonly Queue<uint> _updateTimeQueue = new();
    private readonly AutoResetEvent _updateEvent = new(false);
    private List<DanmakuItem> _danmakuList = [];
    private volatile bool _isSeeking;
    private volatile bool _isClosing;
    private volatile int _lastIndex;
    private volatile uint _lastTimeMs;
    private volatile uint _lastExternalTimeMs;
    private volatile bool _hasExternalTime;
    private volatile bool _isPaused = true;
    private readonly Stopwatch _playStopwatch = new();
    private volatile bool _isTopEnabled = true;
    private volatile bool _isBottomEnabled = true;
    private volatile bool _isRollingEnabled = true;
    private readonly Thread _updateThread;

    /// <summary>
    /// 当需要渲染弹幕时触发.
    /// </summary>
    internal event Action<uint, DanmakuItem>? DanmakuRendered;

    /// <summary>
    /// 当需要暂停时触发.
    /// </summary>
    internal event Action? PauseRequested;

    /// <summary>
    /// 当需要恢复时触发.
    /// </summary>
    internal event Action? ResumeRequested;

    /// <summary>
    /// 当需要停止时触发.
    /// </summary>
    internal event Action? StopRequested;

    internal DanmakuScheduler()
    {
        _updateThread = new Thread(UpdaterWorker)
        {
            IsBackground = true,
            Name = "DanmakuScheduler",
        };
        _updateThread.Start();
    }

    /// <summary>
    /// 设置弹幕类型的启用状态.
    /// </summary>
    internal void SetDanmakuEnabledType(
        bool? isRollingEnabled,
        bool? isTopEnabled,
        bool? isBottomEnabled
    )
    {
        if (isRollingEnabled.HasValue)
        {
            _isRollingEnabled = isRollingEnabled.Value;
        }

        if (isTopEnabled.HasValue)
        {
            _isTopEnabled = isTopEnabled.Value;
        }

        if (isBottomEnabled.HasValue)
        {
            _isBottomEnabled = isBottomEnabled.Value;
        }
    }

    /// <summary>
    /// 更新当前播放时间.
    /// </summary>
    internal void UpdateTime(uint currentMs)
    {
        lock (_updateTimeQueue)
        {
            if (
                (_updateTimeQueue.Count > 0 && _updateTimeQueue.Last() == currentMs)
                || (
                    _updateTimeQueue.Count == 0
                    && _hasExternalTime
                    && currentMs == _lastExternalTimeMs
                )
            )
            {
                // 避免重复更新或同整数秒高频重入
                return;
            }

            _updateTimeQueue.Enqueue(currentMs);
        }
        _updateEvent.Set();
    }

    /// <summary>
    /// 暂停调度.
    /// </summary>
    internal void Pause()
    {
        _isPaused = true;
        _playStopwatch.Stop();
        if (!_isClosing)
        {
            PauseRequested?.Invoke();
        }
    }

    /// <summary>
    /// 恢复调度.
    /// </summary>
    internal void Resume()
    {
        _isPaused = false;
        _playStopwatch.Restart();
        ResumeRequested?.Invoke();
    }

    /// <summary>
    /// 停止调度.
    /// </summary>
    internal void Stop()
    {
        Pause();
        _playStopwatch.Reset();
        StopRequested?.Invoke();
        lock (_updateTimeQueue)
        {
            _updateTimeQueue.Clear();
        }
    }

    /// <summary>
    /// 重新开始（从0开始）.
    /// </summary>
    internal void Restart()
    {
        Seek(0);
    }

    /// <summary>
    /// 跳转到指定时间.
    /// </summary>
    internal void Seek(uint targetMs)
    {
        _isSeeking = true;
        Stop();
        lock (_danmakuList)
        {
            _lastIndex = FindFirstIndexAtOrAfter(targetMs);
            _lastTimeMs = targetMs;
            _lastExternalTimeMs = targetMs;
            Resume();
            _isSeeking = false;
        }
    }

    /// <summary>
    /// 使用二分查找快速定位第一个 StartMs >= targetMs 的索引.
    /// </summary>
    private int FindFirstIndexAtOrAfter(uint targetMs)
    {
        if (_danmakuList.Count == 0)
        {
            return 0;
        }

        int low = 0;
        int high = _danmakuList.Count - 1;
        int result = _danmakuList.Count;

        while (low <= high)
        {
            int mid = low + ((high - low) >> 1);
            if (_danmakuList[mid].StartMs >= targetMs)
            {
                result = mid;
                high = mid - 1;
            }
            else
            {
                low = mid + 1;
            }
        }

        return result;
    }

    /// <summary>
    /// 清空弹幕列表.
    /// </summary>
    internal void Clear()
    {
        lock (_danmakuList)
        {
            _danmakuList?.Clear();
            _lastIndex = 0;
            _lastTimeMs = 0;
            _lastExternalTimeMs = 0;
            _hasExternalTime = false;
            _playStopwatch.Reset();
        }
        StopRequested?.Invoke();
    }

    /// <summary>
    /// 添加实时弹幕.
    /// </summary>
    internal void AddRealtimeDanmaku(DanmakuItem item, bool insertToList)
    {
        item.AllowDensityControl = false;
        item.IsRealtime = true;

        // 获取图层 ID
        uint layerId = GetLayerId(item.Mode);
        DanmakuRendered?.Invoke(layerId, item);

        if (insertToList)
        {
            lock (_danmakuList)
            {
                bool added = false;
                for (int i = 0; i < _danmakuList.Count; i++)
                {
                    if (_danmakuList[i].StartMs > item.StartMs)
                    {
                        _danmakuList.Insert(i, item);
                        added = true;
                        break;
                    }
                }
                if (!added)
                {
                    _danmakuList.Add(item);
                }
            }
        }
    }

    /// <summary>
    /// 获取弹幕列表.
    /// </summary>
    internal List<DanmakuItem> GetDanmakuList()
    {
        lock (_danmakuList)
        {
            return [.. _danmakuList];
        }
    }

    /// <summary>
    /// 设置弹幕列表（必须按 StartMs 排序）.
    /// </summary>
    internal void SetDanmakuList(List<DanmakuItem> danmakuList)
    {
        Clear();
        lock (_danmakuList)
        {
            _danmakuList = danmakuList ?? [];
        }
    }

    /// <summary>
    /// 添加弹幕列表.
    /// </summary>
    internal void AddDanmakuList(List<DanmakuItem> danmakuList)
    {
        if (danmakuList is null || danmakuList.Count == 0)
        {
            return;
        }

        lock (_danmakuList)
        {
            _danmakuList.AddRange(danmakuList);
            _danmakuList.Sort(static (a, b) => a.StartMs.CompareTo(b.StartMs));

            // 若播放进度已推进（如网络请求在起播后才返回），重新定位索引，避免一次性倾泻大量历史弹幕
            if (_lastTimeMs > 0)
            {
                uint windowStartMs = _lastTimeMs > 500 ? _lastTimeMs - 500 : 0;
                _lastIndex = FindFirstIndexAtOrAfter(windowStartMs);
            }
        }
    }

    public void Dispose()
    {
        if (!_isClosing)
        {
            _isClosing = true;
            _updateEvent?.Set();
            _updateEvent?.Dispose();
        }
    }

    private void UpdaterWorker()
    {
        try
        {
            while (!_isClosing)
            {
                // 每 200ms 唤醒一次进行亚秒级插值推进，打散整秒跳变时的集中派发
                _updateEvent.WaitOne(200);

                if (_isClosing)
                {
                    break;
                }

                uint currentTimeMs = 0;
                bool hasTime = false;
                lock (_updateTimeQueue)
                {
                    if (_updateTimeQueue.Count > 0)
                    {
                        currentTimeMs = _updateTimeQueue.Dequeue();
                        _lastExternalTimeMs = currentTimeMs;
                        _hasExternalTime = true;
                        _playStopwatch.Restart();
                        hasTime = true;
                    }
                }

                if (!hasTime && !_isPaused && !_isSeeking)
                {
                    uint elapsed = (uint)Math.Min(950, _playStopwatch.ElapsedMilliseconds);
                    uint interpolatedMs = _lastExternalTimeMs + elapsed;
                    if (interpolatedMs > _lastTimeMs)
                    {
                        currentTimeMs = interpolatedMs;
                        hasTime = true;
                    }
                }

                if (!hasTime)
                {
                    continue;
                }

                lock (_danmakuList)
                {
                    // 检查是否真正发生回退或长距离跳跃 Seek（容忍 1500ms 内的整数秒/亚秒插值超前）
                    if (currentTimeMs < _lastTimeMs)
                    {
                        if (_lastTimeMs - currentTimeMs > 1500)
                        {
                            Seek(currentTimeMs);
                        }
                        continue;
                    }

                    if (currentTimeMs - _lastTimeMs > 5000)
                    {
                        Seek(currentTimeMs);
                        continue;
                    }

                    _lastTimeMs = currentTimeMs;

                    while (
                        _lastIndex < _danmakuList.Count
                        && _danmakuList[_lastIndex].StartMs <= currentTimeMs
                    )
                    {
                        if (_isClosing || _isSeeking)
                        {
                            break;
                        }

                        DanmakuItem item = _danmakuList[_lastIndex];
                        bool skip = false;

                        if (item.IsRealtime)
                        {
                            item.IsRealtime = false;
                            skip = true;
                        }

                        if (!skip)
                        {
                            bool shouldShow = item.Mode switch
                            {
                                DanmakuMode.Bottom => _isBottomEnabled,
                                DanmakuMode.Top => _isTopEnabled,
                                _ => _isRollingEnabled,
                            };

                            if (shouldShow)
                            {
                                uint layerId = GetLayerId(item.Mode);
                                DanmakuRendered?.Invoke(layerId, item);
                            }
                        }

                        _lastIndex++;
                    }
                }
            }
        }
        catch (Exception ex)
        {
            Logger.Log($"DanmakuScheduler error: {ex.Message}");
        }
    }

    private static uint GetLayerId(DanmakuMode mode)
    {
        return mode switch
        {
            DanmakuMode.Bottom => DanmakuDefaultLayerDef.BottomLayerId,
            DanmakuMode.Top => DanmakuDefaultLayerDef.TopLayerId,
            DanmakuMode.ReverseRolling => DanmakuDefaultLayerDef.ReverseRollingLayerId,
            DanmakuMode.Subtitle => DanmakuDefaultLayerDef.SubtitleLayerId,
            _ => DanmakuDefaultLayerDef.RollingLayerId,
        };
    }
}
