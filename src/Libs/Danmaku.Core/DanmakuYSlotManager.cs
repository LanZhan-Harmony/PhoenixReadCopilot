namespace Danmaku.Core;

internal sealed class DanmakuYSlotManager
{
    private readonly Lock _lock = new();
    private readonly Random _random;
    private Slot[] _ySlotArray;

    internal DanmakuYSlotManager(uint length)
    {
        _ySlotArray = new Slot[length];
        _random = new Random();
    }

    internal void UpdateLength(uint newLength)
    {
        lock (_lock)
        {
            _ySlotArray = new Slot[newLength];
        }
    }

    /// <summary>
    /// Get an available Y position for Danmaku.
    /// </summary>
    /// <returns>Is any slot occupied.</returns>
    internal bool GetY(uint danmakuId, uint height, out uint y)
    {
        lock (_lock)
        {
            if (height > _ySlotArray.Length)
            {
                // Danmaku's height is larger than total available height
                y = 0;
                return false;
            }

            uint index = 0;
            while (index + height < _ySlotArray.Length)
            {
                bool found = true;
                // 反向探测：命中占用块时可直接跳过整个区间，减少高密度弹幕下的扫描次数
                for (int i = (int)height - 1; i >= 0; i--)
                {
                    uint occupiedLen = _ySlotArray[index + (uint)i].Length;
                    if (occupiedLen > 0)
                    {
                        found = false;
                        index = index + (uint)i + occupiedLen;
                        break;
                    }
                }

                if (found)
                {
                    _ySlotArray[index].Id = danmakuId;
                    _ySlotArray[index].Length = height;
                    y = index;
                    return true;
                }
            }

            // Can't find available slot, then return a random Y.
            y = (uint)_random.Next(0, Math.Max(1, _ySlotArray.Length - (int)height));
            return false;
        }
    }

    internal void ReleaseYSlot(uint danmakuId, uint y)
    {
        lock (_lock)
        {
            if (y < _ySlotArray.Length && _ySlotArray[y].Id == danmakuId)
            {
                _ySlotArray[y].Id = 0;
                _ySlotArray[y].Length = 0;
            }
        }
    }

    /// <summary>
    /// Thread safe.
    /// </summary>
    internal void Clear()
    {
        lock (_lock)
        {
            for (int i = 0; i < _ySlotArray.Length; i++)
            {
                _ySlotArray[i].Id = 0;
                _ySlotArray[i].Length = 0;
            }
        }
    }

    private struct Slot
    {
        internal uint Id;
        internal uint Length;
    }
}
