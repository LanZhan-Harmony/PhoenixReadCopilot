using Microsoft.Extensions.Logging;
using PhoenixReadCopilot.Core.Contracts.Services;
using PhoenixReadCopilot.Core.Helpers;
using PhoenixReadCopilot.Core.Models.Reading;

namespace PhoenixReadCopilot.Core.Services;

/// <summary>
/// 有声听书本地精细进度与单书偏好音色存储实现（按用户账号隔离）.
/// </summary>
public sealed class AudiobookStoreService : IAudiobookStoreService
{
    private readonly IAuthenticationService _authService;
    private readonly UserScopedJsonStore<AudiobookListeningProgress> _progressStore;
    private readonly UserScopedJsonStore<AudiobookBookSettingsEntry> _settingsStore;

    public AudiobookStoreService(
        IAuthenticationService authService,
        IPathService pathService,
        ILogger<AudiobookStoreService> logger
    )
    {
        _authService = authService;
        _progressStore = new(
            authService,
            pathService,
            logger,
            "Reader",
            "audiobook_progress.json",
            x => x.AudiobookId
        );
        _settingsStore = new(
            authService,
            pathService,
            logger,
            "Reader",
            "audiobook_book_settings.json",
            x => x.AudiobookId
        );

        _authService.StateChanged += OnAuthStateChanged;
    }

    private void OnAuthStateChanged(object? sender, bool isAuthenticated)
    {
        _ = Task.WhenAll(_progressStore.ResetAsync(), _settingsStore.ResetAsync());
    }

    /// <inheritdoc/>
    public async Task<AudiobookListeningProgress?> GetProgressAsync(
        string audiobookId,
        CancellationToken cancellationToken = default
    )
    {
        if (string.IsNullOrWhiteSpace(audiobookId))
        {
            return null;
        }

        IReadOnlyList<AudiobookListeningProgress> all = await _progressStore.GetAllAsync(
            cancellationToken
        );
        return all.FirstOrDefault(p =>
            string.Equals(p.AudiobookId, audiobookId, StringComparison.Ordinal)
        );
    }

    /// <inheritdoc/>
    public async Task SaveProgressAsync(
        AudiobookListeningProgress progress,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentNullException.ThrowIfNull(progress);
        if (string.IsNullOrWhiteSpace(progress.AudiobookId))
        {
            return;
        }

        await _progressStore.MutateAsync(
            (items, _) =>
            {
                items.RemoveAll(p =>
                    string.Equals(p.AudiobookId, progress.AudiobookId, StringComparison.Ordinal)
                );
                items.Insert(0, progress);
                return true;
            },
            cancellationToken
        );
    }

    /// <inheritdoc/>
    public async Task<int?> GetPreferredToneIdAsync(
        string audiobookId,
        CancellationToken cancellationToken = default
    )
    {
        if (string.IsNullOrWhiteSpace(audiobookId))
        {
            return null;
        }

        IReadOnlyList<AudiobookBookSettingsEntry> all = await _settingsStore.GetAllAsync(
            cancellationToken
        );
        AudiobookBookSettingsEntry? entry = all.FirstOrDefault(e =>
            string.Equals(e.AudiobookId, audiobookId, StringComparison.Ordinal)
        );
        return entry is { PreferredToneId: >= 0 } ? entry.PreferredToneId : null;
    }

    /// <inheritdoc/>
    public async Task SavePreferredToneIdAsync(
        string audiobookId,
        int toneId,
        CancellationToken cancellationToken = default
    )
    {
        if (string.IsNullOrWhiteSpace(audiobookId) || toneId < 0)
        {
            return;
        }

        await _settingsStore.MutateAsync(
            (items, _) =>
            {
                items.RemoveAll(e =>
                    string.Equals(e.AudiobookId, audiobookId, StringComparison.Ordinal)
                );
                items.Add(
                    new AudiobookBookSettingsEntry
                    {
                        AudiobookId = audiobookId,
                        PreferredToneId = toneId,
                    }
                );
                return true;
            },
            cancellationToken
        );
    }
}
