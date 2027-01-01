using Microsoft.Extensions.Logging;
using PhoenixReadCopilot.Core.Contracts.Services;
using ZLogger;

namespace PhoenixReadCopilot.Core.Helpers;

/// <summary>
/// 按当前登录用户/匿名态隔离的轻量 JSON 索引存储辅助类（封装线程安全锁、账号切换重置与持久化）.
/// </summary>
public sealed class UserScopedJsonStore<TEntry>(
    IAuthenticationService authService,
    IPathService pathService,
    ILogger logger,
    string category,
    string fileName,
    Func<TEntry, string> idSelector,
    Func<string, (string Json, bool Migrated)>? jsonMigrator = null
)
    where TEntry : class
{
    private readonly IAuthenticationService _authService = authService;
    private readonly IPathService _pathService = pathService;
    private readonly ILogger _logger = logger;
    private readonly string _category = category;
    private readonly string _fileName = fileName;
    private readonly Func<TEntry, string> _idSelector = idSelector;
    private readonly Func<string, (string Json, bool Migrated)>? _jsonMigrator = jsonMigrator;
    private readonly SemaphoreSlim _lock = new(1, 1);

    private List<TEntry>? _items;
    private readonly HashSet<string> _ids = [with(StringComparer.OrdinalIgnoreCase)];
    private string? _cachedUserKey;

    public string GetCurrentUserKey() =>
        _authService.IsAuthenticated && !string.IsNullOrWhiteSpace(_authService.CurrentUser?.Id)
            ? _authService.CurrentUser.Id
            : "anonymous";

    public string GetStorageFilePath()
    {
        string targetDir = _pathService.GetUserFolderPath(GetCurrentUserKey(), _category);
        return Path.Combine(targetDir, _fileName);
    }

    /// <summary>
    /// 快速同步检查指定 ID 是否存在于当前用户索引中（若未加载则会同步读取磁盘并缓存）.
    /// </summary>
    public bool ContainsSync(string id)
    {
        if (string.IsNullOrWhiteSpace(id))
        {
            return false;
        }

        string userKey = GetCurrentUserKey();
        if (_items is not null && _cachedUserKey == userKey)
        {
            return _ids.Contains(id);
        }

        string filePath = GetStorageFilePath();
        if (!File.Exists(filePath))
        {
            return false;
        }

        try
        {
            string json = File.ReadAllText(filePath);
            List<TEntry> loaded = JsonAotSerializer.Deserialize<List<TEntry>>(json) ?? [];
            _items = loaded;
            RebuildIds();
            _cachedUserKey = userKey;
            return _ids.Contains(id);
        }
        catch
        {
            return false;
        }
    }

    public async Task<bool> ContainsAsync(string id, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(id))
        {
            return false;
        }

        await _lock.WaitAsync(cancellationToken);
        try
        {
            await EnsureLoadedLockedAsync(cancellationToken);
            return _ids.Contains(id);
        }
        finally
        {
            _lock.Release();
        }
    }

    public async Task<IReadOnlyList<TEntry>> GetAllAsync(
        CancellationToken cancellationToken = default
    )
    {
        await _lock.WaitAsync(cancellationToken);
        try
        {
            await EnsureLoadedLockedAsync(cancellationToken);
            return [.. _items!];
        }
        finally
        {
            _lock.Release();
        }
    }

    public async Task<bool> MutateAsync(
        Func<List<TEntry>, HashSet<string>, bool> mutator,
        CancellationToken cancellationToken = default
    )
    {
        await _lock.WaitAsync(cancellationToken);
        try
        {
            await EnsureLoadedLockedAsync(cancellationToken);
            bool changed = mutator(_items!, _ids);
            if (changed)
            {
                RebuildIds();
                await SaveLockedAsync(cancellationToken);
            }
            return changed;
        }
        finally
        {
            _lock.Release();
        }
    }

    public async Task ReplaceAllAsync(
        IEnumerable<TEntry> entries,
        CancellationToken cancellationToken = default
    )
    {
        await _lock.WaitAsync(cancellationToken);
        try
        {
            _cachedUserKey = GetCurrentUserKey();
            _items = [.. entries];
            RebuildIds();
            await SaveLockedAsync(cancellationToken);
        }
        finally
        {
            _lock.Release();
        }
    }

    public async Task ResetAsync()
    {
        await _lock.WaitAsync();
        try
        {
            ResetLocked();
        }
        finally
        {
            _lock.Release();
        }
    }

    private void ResetLocked()
    {
        _items = null;
        _ids.Clear();
        _cachedUserKey = null;
    }

    private async Task EnsureLoadedLockedAsync(CancellationToken cancellationToken)
    {
        string userKey = GetCurrentUserKey();
        if (_cachedUserKey != userKey)
        {
            ResetLocked();
            _cachedUserKey = userKey;
        }

        if (_items is not null)
        {
            return;
        }

        _ids.Clear();
        string filePath = GetStorageFilePath();
        if (File.Exists(filePath))
        {
            try
            {
                string json = await File.ReadAllTextAsync(filePath, cancellationToken);
                if (_jsonMigrator is not null)
                {
                    (string migratedJson, bool migrated) = _jsonMigrator(json);
                    if (migrated)
                    {
                        json = migratedJson;
                        await WriteAtomicTextAsync(filePath, json, cancellationToken);
                    }
                }

                _items = JsonAotSerializer.Deserialize<List<TEntry>>(json) ?? [];
                RebuildIds();
                return;
            }
            catch (Exception ex)
            {
                _logger.ZLogWarning(ex, $"加载用户索引文件失败: {filePath}");
            }
        }

        _items = [];
    }

    private async Task SaveLockedAsync(CancellationToken cancellationToken)
    {
        string filePath = GetStorageFilePath();
        try
        {
            string? dir = Path.GetDirectoryName(filePath);
            if (!string.IsNullOrEmpty(dir))
            {
                Directory.CreateDirectory(dir);
            }

            string json = JsonAotSerializer.Serialize(_items ?? []);
            await WriteAtomicTextAsync(filePath, json, cancellationToken);
        }
        catch (Exception ex)
        {
            _logger.ZLogError(ex, $"保存用户索引文件失败: {filePath}");
        }
    }

    private static async Task WriteAtomicTextAsync(
        string targetPath,
        string content,
        CancellationToken cancellationToken
    )
    {
        string tempPath = $"{targetPath}.{Guid.NewGuid():N}.tmp";
        try
        {
            await File.WriteAllTextAsync(tempPath, content, cancellationToken);
            File.Move(tempPath, targetPath, overwrite: true);
        }
        finally
        {
            if (File.Exists(tempPath))
            {
                try
                {
                    File.Delete(tempPath);
                }
                catch { }
            }
        }
    }

    private void RebuildIds()
    {
        _ids.Clear();
        if (_items is null)
        {
            return;
        }

        foreach (TEntry item in _items)
        {
            string id = _idSelector(item);
            if (!string.IsNullOrWhiteSpace(id))
            {
                _ids.Add(id);
            }
        }
    }
}
