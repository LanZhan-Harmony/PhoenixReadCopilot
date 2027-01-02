using System.Collections;
using System.Collections.Specialized;
using System.ComponentModel;
using CommunityToolkit.Mvvm.DependencyInjection;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Animation;
using PhoenixReadCopilot.Controls.Components;
using PhoenixReadCopilot.Core.Contracts.Services;
using PhoenixReadCopilot.Core.Models.Settings;
using PhoenixReadCopilot.ViewModels.Items;
using Windows.Foundation;

namespace PhoenixReadCopilot.Controls.Home;

internal sealed partial class HeaderCarousel : UserControl
{
    private const int MaxTileCount = 10;

    private readonly Random _random = new();
    private readonly DispatcherQueueTimer _selectionTimer;
    private readonly DispatcherQueueTimer _deselectionTimer;
    private readonly List<int> _numbers = [];
    private readonly Dictionary<string, bool> _luminanceCache = [with(StringComparer.Ordinal)];
    private ISettingsService? _settingsService;
    private HeaderTile? _selectedTile;
    private int _currentIndex;
    private CancellationTokenSource? _tileCts;
    private INotifyCollectionChanged? _subscribedCollection;
    private HoverLight? _sharedHoverLight;
    private AmbLight? _sharedAmbLight;
    private Storyboard? _titleFade;
    private bool _isPaused;

    /// <summary>
    /// 是否启用高级视觉效果（背景模糊遮罩与标题自适应反色动画）.
    /// </summary>
    public bool IsAdvancedVisualEffectsEnabled
    {
        get => (bool)GetValue(IsAdvancedVisualEffectsEnabledProperty);
        set => SetValue(IsAdvancedVisualEffectsEnabledProperty, value);
    }

    public static readonly DependencyProperty IsAdvancedVisualEffectsEnabledProperty =
        DependencyProperty.Register(
            nameof(IsAdvancedVisualEffectsEnabled),
            typeof(bool),
            typeof(HeaderCarousel),
            new PropertyMetadata(true)
        );

    /// <summary>
    /// 轮播展示的新剧推荐列表.
    /// </summary>
    public IReadOnlyList<DramaItemViewModel>? ItemsSource
    {
        get => (IReadOnlyList<DramaItemViewModel>?)GetValue(ItemsSourceProperty);
        set => SetValue(ItemsSourceProperty, value);
    }

    public static readonly DependencyProperty ItemsSourceProperty = DependencyProperty.Register(
        nameof(ItemsSource),
        typeof(IReadOnlyList<DramaItemViewModel>),
        typeof(HeaderCarousel),
        new PropertyMetadata(null, (d, e) =>
            ((HeaderCarousel)d).OnItemsSourceChanged(
                e.OldValue as IReadOnlyList<DramaItemViewModel>,
                e.NewValue as IReadOnlyList<DramaItemViewModel>
            )
        )
    );

    public HeaderCarousel()
    {
        IsAdvancedVisualEffectsEnabled = ReadEffectsEnabled();
        InitializeComponent();

        _selectionTimer = DispatcherQueue.CreateTimer();
        _selectionTimer.Interval = TimeSpan.FromMilliseconds(4000);
        _selectionTimer.IsRepeating = true;

        _deselectionTimer = DispatcherQueue.CreateTimer();
        _deselectionTimer.Interval = TimeSpan.FromMilliseconds(3000);
        _deselectionTimer.IsRepeating = false;
    }

    private bool ReadEffectsEnabled()
    {
        return (_settingsService ??= Ioc.Default.GetService<ISettingsService>())
            ?.Settings
            .EnableAdvancedVisualEffects
            ?? true;
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        ActualThemeChanged += OnActualThemeChanged;

        _settingsService ??= Ioc.Default.GetService<ISettingsService>();
        if (_settingsService is not null)
        {
            _settingsService.Settings.PropertyChanged -= OnSettingsPropertyChanged;
            _settingsService.Settings.PropertyChanged += OnSettingsPropertyChanged;
        }

        UpdateEffectsEnabled();

        if (ItemsSource is INotifyCollectionChanged notify && _subscribedCollection is null)
        {
            notify.CollectionChanged += OnItemsCollectionChanged;
            _subscribedCollection = notify;
        }

        RebuildTiles();
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        ActualThemeChanged -= OnActualThemeChanged;
        _settingsService?.Settings.PropertyChanged -= OnSettingsPropertyChanged;

        DetachCollectionChanged();
        Pause();
        UnsubscribeToEvents();
        ReleaseSharedLights();
        _luminanceCache.Clear();
    }

    private void OnSettingsPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(AppSettings.EnableAdvancedVisualEffects))
        {
            DispatcherQueue.TryEnqueue(UpdateEffectsEnabled);
        }
    }

    private void UpdateEffectsEnabled()
    {
        bool enabled = ReadEffectsEnabled();
        if (IsAdvancedVisualEffectsEnabled != enabled)
        {
            IsAdvancedVisualEffectsEnabled = enabled;
        }

        ApplyTitleForegroundMode();
        UpdateSharedLights();

        if (enabled && _selectedTile is not null)
        {
            SetTileVisuals();
        }
    }

    private void UpdateSharedLights()
    {
        if (IsAdvancedVisualEffectsEnabled && IsLoaded)
        {
            EnsureSharedLights();
            foreach (HeaderTile tile in TilePanel.Children.OfType<HeaderTile>())
            {
                tile.SetSharedLights(_sharedHoverLight, _sharedAmbLight);
            }
        }
        else
        {
            ReleaseSharedLights();
        }
    }

    private void EnsureSharedLights()
    {
        if (_sharedAmbLight is null)
        {
            _sharedAmbLight = new AmbLight { AutoTargetConnectedElement = false };
            TilePanel.Lights.Add(_sharedAmbLight);
        }

        if (_sharedHoverLight is null)
        {
            _sharedHoverLight = new HoverLight
            {
                AutoTargetConnectedElement = false,
                CoordinateSource = TilePanel,
            };
            TilePanel.Lights.Add(_sharedHoverLight);
        }
    }

    private void ReleaseSharedLights()
    {
        foreach (HeaderTile tile in TilePanel.Children.OfType<HeaderTile>())
        {
            tile.SetSharedLights(null, null);
        }

        if (_sharedAmbLight is not null)
        {
            TilePanel.Lights.Remove(_sharedAmbLight);
            _sharedAmbLight = null;
        }

        if (_sharedHoverLight is not null)
        {
            TilePanel.Lights.Remove(_sharedHoverLight);
            _sharedHoverLight = null;
        }
    }

    private void ApplyTitleForegroundMode()
    {
        bool enabled = IsAdvancedVisualEffectsEnabled;
        TitleTextBlock.Visibility = enabled ? Visibility.Collapsed : Visibility.Visible;
        DarkTitleTextBlock.Visibility = enabled ? Visibility.Visible : Visibility.Collapsed;
        LightTitleTextBlock.Visibility = DarkTitleTextBlock.Visibility;

        // 挂入视觉树后才能取得页面的实际主题，首帧和重新启用特效时直接显示目标文字。
        ApplyTitleGradient(ActualTheme == ElementTheme.Dark, animate: false);
    }

    /// <summary>
    /// 暂停轮播计时器与标题动画，避免在滚动到下方或进入浮层时持续占用 UI 与合成资源.
    /// </summary>
    public void Pause()
    {
        if (_isPaused)
        {
            return;
        }

        _isPaused = true;
        CancelPendingSelection();
        _selectionTimer.Stop();
        _deselectionTimer.Stop();
        StopTitleFade();
    }

    /// <summary>
    /// 恢复轮播计时器.
    /// </summary>
    public void Resume()
    {
        if (!_isPaused)
        {
            return;
        }

        _isPaused = false;
        if (IsLoaded && TilePanel.Children.Count > 0)
        {
            _selectionTimer.Start();
        }
    }

    private void OnActualThemeChanged(FrameworkElement sender, object args)
    {
        if (!IsAdvancedVisualEffectsEnabled)
        {
            return;
        }

        if (
            _selectedTile is { ImageUri: { Length: > 0 } url }
            && _luminanceCache.TryGetValue(url, out bool isLight)
        )
        {
            ApplyTitleGradient(!isLight, animate: true);
            return;
        }

        ApplyTitleGradient(ActualTheme == ElementTheme.Dark, animate: true);
    }

    private void OnItemsSourceChanged(
        IReadOnlyList<DramaItemViewModel>? oldValue,
        IReadOnlyList<DramaItemViewModel>? newValue
    )
    {
        DetachCollectionChanged();

        if (IsLoaded && newValue is INotifyCollectionChanged notify)
        {
            notify.CollectionChanged += OnItemsCollectionChanged;
            _subscribedCollection = notify;
        }

        RebuildTiles();
    }

    private void OnItemsCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (e.Action == NotifyCollectionChangedAction.Add && e.NewItems is not null)
        {
            AppendTiles(e.NewItems);
            return;
        }

        RebuildTiles();
    }

    private void DetachCollectionChanged()
    {
        _subscribedCollection?.CollectionChanged -= OnItemsCollectionChanged;
        _subscribedCollection = null;
    }

    private void RebuildTiles()
    {
        CancelPendingSelection();
        UnsubscribeToEvents();
        foreach (HeaderTile tile in TilePanel.Children.OfType<HeaderTile>())
        {
            tile.SetSharedLights(null, null);
        }

        _selectedTile = null;
        TilePanel.Children.Clear();
        _luminanceCache.Clear();

        if (ItemsSource is null)
        {
            return;
        }

        if (IsAdvancedVisualEffectsEnabled)
        {
            ApplyTitleGradient(ActualTheme == ElementTheme.Dark, animate: true);
        }

        int count = Math.Min(ItemsSource.Count, MaxTileCount);
        for (int i = 0; i < count; i++)
        {
            HeaderTile tile = CreateHeaderTile(ItemsSource[i]);
            if (IsAdvancedVisualEffectsEnabled && IsLoaded)
            {
                EnsureSharedLights();
                tile.SetSharedLights(_sharedHoverLight, _sharedAmbLight);
            }

            TilePanel.Children.Add(tile);
        }

        if (IsLoaded && TilePanel.Children.Count > 0)
        {
            ResetAndShuffle();
            SubscribeToEvents();
            if (!_isPaused)
            {
                _ = SelectNextTileAsync();
            }
        }
    }

    private void AppendTiles(IList newItems)
    {
        if (newItems.Count == 0 || TilePanel.Children.Count >= MaxTileCount)
        {
            return;
        }

        bool wasEmpty = TilePanel.Children.Count == 0;
        if (wasEmpty && IsAdvancedVisualEffectsEnabled)
        {
            ApplyTitleGradient(ActualTheme == ElementTheme.Dark, animate: true);
        }

        foreach (object? item in newItems)
        {
            if (TilePanel.Children.Count >= MaxTileCount)
            {
                break;
            }

            if (item is not DramaItemViewModel drama)
            {
                continue;
            }

            HeaderTile tile = CreateHeaderTile(drama);
            if (IsAdvancedVisualEffectsEnabled && IsLoaded)
            {
                EnsureSharedLights();
                tile.SetSharedLights(_sharedHoverLight, _sharedAmbLight);
            }

            TilePanel.Children.Add(tile);
            if (!wasEmpty && IsLoaded)
            {
                SubscribeTileEvents(tile);
            }
        }

        if (IsLoaded && TilePanel.Children.Count > 0 && wasEmpty)
        {
            ResetAndShuffle();
            SubscribeToEvents();
            if (!_isPaused)
            {
                _ = SelectNextTileAsync();
            }
        }
    }

    private static HeaderTile CreateHeaderTile(DramaItemViewModel drama)
    {
        return new HeaderTile
        {
            Header = drama.Title,
            Description = drama.Drama.Description,
            ImageUri = drama.CoverUri?.AbsoluteUri ?? string.Empty,
            SampleID = drama.Drama.Id,
            ViewModel = drama,
            TabIndex = 1,
        };
    }

    private void StopTitleFade()
    {
        _titleFade?.Stop();
        _titleFade = null;
    }

    private void ApplyTitleGradient(bool useLightGradient, bool animate)
    {
        double targetLight = useLightGradient ? 1 : 0;
        double targetDark = 1 - targetLight;
        bool canAnimate = animate && IsLoaded && !_isPaused && IsAdvancedVisualEffectsEnabled;
        if (
            canAnimate
            && LightTitleTextBlock.GetAnimationBaseValue(OpacityProperty) is double currentTarget
            && currentTarget == targetLight
        )
        {
            return;
        }

        double fromLight = LightTitleTextBlock.Opacity;
        double fromDark = DarkTitleTextBlock.Opacity;
        StopTitleFade();

        // 先写入 XAML 基值，动画结束或被暂停时自动回到正确的透明度。
        LightTitleTextBlock.Opacity = targetLight;
        DarkTitleTextBlock.Opacity = targetDark;
        if (!canAnimate)
        {
            return;
        }

        _titleFade = new Storyboard { FillBehavior = FillBehavior.Stop };
        _titleFade.Children.Add(CreateTitleFade(LightTitleTextBlock, fromLight, targetLight));
        _titleFade.Children.Add(CreateTitleFade(DarkTitleTextBlock, fromDark, targetDark));
        _titleFade.Begin();
    }

    private static DoubleAnimation CreateTitleFade(TextBlock target, double from, double to)
    {
        DoubleAnimation fade = new()
        {
            From = from,
            To = to,
            Duration = TimeSpan.FromMilliseconds(500),
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
        };
        Storyboard.SetTarget(fade, target);
        Storyboard.SetTargetProperty(fade, nameof(Opacity));
        return fade;
    }

    private void SubscribeToEvents()
    {
        UnsubscribeToEvents();

        _selectionTimer.Tick += SelectionTimer_Tick;
        _deselectionTimer.Tick += DeselectionTimer_Tick;
        if (!_isPaused)
        {
            _selectionTimer.Start();
        }

        foreach (HeaderTile tile in TilePanel.Children.OfType<HeaderTile>())
        {
            SubscribeTileEvents(tile);
        }
    }

    private void SubscribeTileEvents(HeaderTile tile)
    {
        tile.PointerEntered += Tile_PointerEntered;
        tile.PointerExited += Tile_PointerExited;
        tile.GotFocus += Tile_GotFocus;
        tile.LostFocus += Tile_LostFocus;
        tile.Click += Tile_Click;
        tile.ImageLoaded += Tile_ImageLoaded;
    }

    private void UnsubscribeToEvents()
    {
        _selectionTimer.Tick -= SelectionTimer_Tick;
        _deselectionTimer.Tick -= DeselectionTimer_Tick;
        _selectionTimer.Stop();
        _deselectionTimer.Stop();

        foreach (HeaderTile tile in TilePanel.Children.OfType<HeaderTile>())
        {
            tile.PointerEntered -= Tile_PointerEntered;
            tile.PointerExited -= Tile_PointerExited;
            tile.GotFocus -= Tile_GotFocus;
            tile.LostFocus -= Tile_LostFocus;
            tile.Click -= Tile_Click;
            tile.ImageLoaded -= Tile_ImageLoaded;
        }
    }

    private void Tile_Click(object sender, RoutedEventArgs e)
    {
        if (sender is HeaderTile { ViewModel: { } drama })
        {
            drama.Play();
        }
    }

    private void Tile_ImageLoaded(object? sender, EventArgs e)
    {
        if (
            IsAdvancedVisualEffectsEnabled
            && sender is HeaderTile tile
            && IsLoaded
            && tile == _selectedTile
        )
        {
            _ = UpdateTitleForegroundAsync(tile);
        }
    }

    private void SelectionTimer_Tick(DispatcherQueueTimer sender, object args)
    {
        if (_isPaused)
        {
            return;
        }

        _ = SelectNextTileAsync();
    }

    private void CancelPendingSelection()
    {
        _tileCts?.Cancel();
        _tileCts?.Dispose();
        _tileCts = null;
    }

    private async Task SelectNextTileAsync()
    {
        if (_isPaused || !IsLoaded || TilePanel.Children.Count == 0)
        {
            return;
        }

        CancelPendingSelection();
        _tileCts = new CancellationTokenSource();
        CancellationToken ct = _tileCts.Token;

        int index = GetNextUniqueRandom();
        if (index < 0 || index >= TilePanel.Children.Count)
        {
            return;
        }

        if (TilePanel.Children[index] is HeaderTile tile)
        {
            _deselectionTimer.Stop();
            if (_selectedTile is not null && _selectedTile != tile)
            {
                _selectedTile.IsSelected = false;
            }

            _selectedTile = tile;

            try
            {
                if (
                    RecommendScrollViewer.ViewportWidth > 0
                    && _selectedTile.ActualWidth > 0
                    && TilePanel.Children.Contains(_selectedTile)
                )
                {
                    GeneralTransform transform = _selectedTile.TransformToVisual(TilePanel);
                    Point center = transform.TransformPoint(
                        new Point(_selectedTile.ActualWidth / 2, _selectedTile.ActualHeight / 2)
                    );
                    RecommendScrollViewer.ChangeView(
                        center.X - (RecommendScrollViewer.ViewportWidth / 2),
                        null,
                        null
                    );
                }

                await Task.Delay(500, ct);
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch
            {
                return;
            }

            if (_isPaused || !IsLoaded || ct.IsCancellationRequested || _selectedTile != tile)
            {
                return;
            }

            SetTileVisuals();
            if (!_isPaused)
            {
                _deselectionTimer.Start();
            }
        }
    }

    private void DeselectionTimer_Tick(DispatcherQueueTimer sender, object args)
    {
        _selectedTile?.IsSelected = false;
        _selectedTile = null;
    }

    private void ResetAndShuffle()
    {
        _numbers.Clear();
        for (int i = 0; i < TilePanel.Children.Count; i++)
        {
            _numbers.Add(i);
        }

        for (int i = _numbers.Count - 1; i > 0; i--)
        {
            int j = _random.Next(i + 1);
            (_numbers[j], _numbers[i]) = (_numbers[i], _numbers[j]);
        }

        _currentIndex = 0;
    }

    private int GetNextUniqueRandom()
    {
        if (_numbers.Count == 0 || _currentIndex >= _numbers.Count)
        {
            ResetAndShuffle();
        }

        return _numbers.Count > 0 ? _numbers[_currentIndex++] : -1;
    }

    private void SetTileVisuals()
    {
        if (_selectedTile is null)
        {
            return;
        }

        foreach (HeaderTile tile in TilePanel.Children.OfType<HeaderTile>())
        {
            if (tile != _selectedTile && tile.IsSelected)
            {
                tile.IsSelected = false;
            }
        }

        _selectedTile.IsSelected = true;

        if (!IsAdvancedVisualEffectsEnabled)
        {
            return;
        }

        if (
            BackDropImage is not null
            && Uri.TryCreate(_selectedTile.ImageUri, UriKind.Absolute, out Uri? imageUri)
        )
        {
            BackDropImage.ImageUri = imageUri;
        }

        _ = UpdateTitleForegroundAsync(_selectedTile);
    }

    private async Task UpdateTitleForegroundAsync(HeaderTile tile)
    {
        if (!IsAdvancedVisualEffectsEnabled || !IsLoaded || tile != _selectedTile)
        {
            return;
        }

        string url = tile.ImageUri ?? string.Empty;
        if (!string.IsNullOrEmpty(url) && _luminanceCache.TryGetValue(url, out bool cachedIsLight))
        {
            ApplyTitleGradient(!cachedIsLight, animate: true);
            return;
        }

        if (!tile.IsImageLoaded)
        {
            ApplyTitleGradient(ActualTheme == ElementTheme.Dark, animate: true);
            return;
        }

        bool? isLight = await tile.IsLightImageAsync();
        if (!IsAdvancedVisualEffectsEnabled || !IsLoaded || tile != _selectedTile)
        {
            return;
        }

        if (isLight.HasValue && !string.IsNullOrEmpty(url))
        {
            _luminanceCache[url] = isLight.Value;
        }

        bool useLight = isLight.HasValue ? !isLight.Value : ActualTheme == ElementTheme.Dark;
        ApplyTitleGradient(useLight, animate: true);
    }

    private void Tile_PointerExited(object sender, PointerRoutedEventArgs e)
    {
        CancelPendingSelection();
        HeaderTile tile = (HeaderTile)sender;
        tile.IsSelected = false;
        if (ReferenceEquals(_selectedTile, tile))
        {
            _selectedTile = null;
        }

        if (!_isPaused)
        {
            _selectionTimer.Start();
        }
    }

    private void Tile_PointerEntered(object sender, PointerRoutedEventArgs e)
    {
        if (_isPaused)
        {
            return;
        }

        _selectedTile = (HeaderTile)sender;
        _ = SelectTileAsync();
    }

    private async Task SelectTileAsync()
    {
        if (_isPaused)
        {
            return;
        }

        CancelPendingSelection();
        _tileCts = new CancellationTokenSource();
        CancellationToken ct = _tileCts.Token;
        HeaderTile? targetTile = _selectedTile;

        try
        {
            await Task.Delay(100, ct);
            _selectionTimer.Stop();
            _deselectionTimer.Stop();

            foreach (HeaderTile tile in TilePanel.Children.OfType<HeaderTile>())
            {
                tile.IsSelected = false;
            }

            // Wait for the animation of a potential other tile to finish
            await Task.Delay(360, ct);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        if (_isPaused || !IsLoaded || ct.IsCancellationRequested || _selectedTile != targetTile)
        {
            return;
        }

        SetTileVisuals();
    }

    private void Tile_GotFocus(object sender, RoutedEventArgs e)
    {
        if (_isPaused)
        {
            return;
        }

        _selectedTile = (HeaderTile)sender;
        _ = SelectTileAsync();
    }

    private void Tile_LostFocus(object sender, RoutedEventArgs e)
    {
        CancelPendingSelection();
        HeaderTile tile = (HeaderTile)sender;
        tile.IsSelected = false;
        if (ReferenceEquals(_selectedTile, tile))
        {
            _selectedTile = null;
        }

        if (!_isPaused)
        {
            _selectionTimer.Start();
        }
    }
}
