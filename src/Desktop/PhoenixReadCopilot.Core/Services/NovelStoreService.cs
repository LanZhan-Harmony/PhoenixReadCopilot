using Microsoft.Extensions.Logging;
using PhoenixReadCopilot.Core.Contracts.Services;
using PhoenixReadCopilot.Core.Helpers;
using PhoenixReadCopilot.Core.Models.Reading;

namespace PhoenixReadCopilot.Core.Services;

/// <summary>
/// 小说本地书签、精细进度与单书设置存储实现（按用户账号隔离）.
/// </summary>
public sealed class NovelStoreService : INovelStoreService
{
    private readonly IAuthenticationService _authService;
    private readonly UserScopedJsonStore<NovelBookmark> _bookmarkStore;
    private readonly UserScopedJsonStore<NovelReadingProgress> _progressStore;
    private readonly UserScopedJsonStore<NovelBookSettingsEntry> _bookSettingsStore;

    /// <inheritdoc/>
    public event EventHandler<string>? BookmarksChanged;

    public NovelStoreService(
        IAuthenticationService authService,
        IPathService pathService,
        ILogger<NovelStoreService> logger
    )
    {
        _authService = authService;
        _bookmarkStore = new(
            authService,
            pathService,
            logger,
            "Reader",
            "novel_bookmarks.json",
            x => x.Id
        );
        _progressStore = new(authService, pathService, logger, "Reader", "novel_progress.json", x =>
            x.NovelId
        );
        _bookSettingsStore = new(
            authService,
            pathService,
            logger,
            "Reader",
            "novel_book_settings.json",
            x => x.NovelId
        );

        _authService.StateChanged += OnAuthStateChanged;
    }

    private void OnAuthStateChanged(object? sender, bool isAuthenticated)
    {
        _ = Task.WhenAll(
            _bookmarkStore.ResetAsync(),
            _progressStore.ResetAsync(),
            _bookSettingsStore.ResetAsync()
        );
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<NovelBookmark>> GetBookmarksAsync(
        string novelId,
        CancellationToken cancellationToken = default
    )
    {
        if (string.IsNullOrWhiteSpace(novelId))
        {
            return [];
        }

        IReadOnlyList<NovelBookmark> all = await _bookmarkStore.GetAllAsync(cancellationToken);
        return
        [
            .. all.Where(b => string.Equals(b.NovelId, novelId, StringComparison.Ordinal))
                .OrderByDescending(b => b.CreatedAtUnixMilliseconds),
        ];
    }

    /// <inheritdoc/>
    public async Task AddBookmarkAsync(
        NovelBookmark bookmark,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentNullException.ThrowIfNull(bookmark);
        if (string.IsNullOrWhiteSpace(bookmark.NovelId) || string.IsNullOrWhiteSpace(bookmark.Id))
        {
            return;
        }

        await _bookmarkStore.MutateAsync(
            (items, _) =>
            {
                items.RemoveAll(b => string.Equals(b.Id, bookmark.Id, StringComparison.Ordinal));
                items.Insert(0, bookmark);
                return true;
            },
            cancellationToken
        );
        BookmarksChanged?.Invoke(this, bookmark.NovelId);
    }

    /// <inheritdoc/>
    public async Task RemoveBookmarkAsync(
        string novelId,
        string bookmarkId,
        CancellationToken cancellationToken = default
    )
    {
        if (string.IsNullOrWhiteSpace(novelId) || string.IsNullOrWhiteSpace(bookmarkId))
        {
            return;
        }

        bool changed = await _bookmarkStore.MutateAsync(
            (items, _) =>
                items.RemoveAll(b => string.Equals(b.Id, bookmarkId, StringComparison.Ordinal)) > 0,
            cancellationToken
        );
        if (changed)
        {
            BookmarksChanged?.Invoke(this, novelId);
        }
    }

    /// <inheritdoc/>
    public async Task<NovelReadingProgress?> GetProgressAsync(
        string novelId,
        CancellationToken cancellationToken = default
    )
    {
        if (string.IsNullOrWhiteSpace(novelId))
        {
            return null;
        }

        IReadOnlyList<NovelReadingProgress> all = await _progressStore.GetAllAsync(
            cancellationToken
        );
        return all.FirstOrDefault(p => string.Equals(p.NovelId, novelId, StringComparison.Ordinal));
    }

    /// <inheritdoc/>
    public async Task SaveProgressAsync(
        NovelReadingProgress progress,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentNullException.ThrowIfNull(progress);
        if (string.IsNullOrWhiteSpace(progress.NovelId))
        {
            return;
        }

        await _progressStore.MutateAsync(
            (items, _) =>
            {
                items.RemoveAll(p =>
                    string.Equals(p.NovelId, progress.NovelId, StringComparison.Ordinal)
                );
                items.Insert(0, progress);
                return true;
            },
            cancellationToken
        );
    }

    /// <inheritdoc/>
    public async Task<NovelReaderSettings?> GetBookSettingsAsync(
        string novelId,
        CancellationToken cancellationToken = default
    )
    {
        if (string.IsNullOrWhiteSpace(novelId))
        {
            return null;
        }

        IReadOnlyList<NovelBookSettingsEntry> all = await _bookSettingsStore.GetAllAsync(
            cancellationToken
        );
        return all.FirstOrDefault(e => string.Equals(e.NovelId, novelId, StringComparison.Ordinal))
            ?.Settings.Clone();
    }

    /// <inheritdoc/>
    public async Task SaveBookSettingsAsync(
        string novelId,
        NovelReaderSettings settings,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(novelId);
        ArgumentNullException.ThrowIfNull(settings);

        NovelBookSettingsEntry entry = new() { NovelId = novelId, Settings = settings.Clone() };

        await _bookSettingsStore.MutateAsync(
            (items, _) =>
            {
                items.RemoveAll(e => string.Equals(e.NovelId, novelId, StringComparison.Ordinal));
                items.Insert(0, entry);
                return true;
            },
            cancellationToken
        );
    }
}
