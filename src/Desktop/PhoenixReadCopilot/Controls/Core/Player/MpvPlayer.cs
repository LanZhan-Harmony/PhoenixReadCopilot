using System.ComponentModel;
using CommunityToolkit.Mvvm.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Mpv.Core.WinUI;
using PhoenixReadCopilot.Contracts.Services;
using PhoenixReadCopilot.ViewModels.Core;
using WinUIEx;

namespace PhoenixReadCopilot.Controls.Core;

/// <summary>
/// MPV 播放器控件.
/// </summary>
internal sealed partial class MpvPlayer : Control
{
    private readonly IWindowService _windowService =
        Ioc.Default.GetRequiredService<IWindowService>();
    private MpvIslandPlayer? _islandPlayer;

    /// <summary>
    /// 叠加在视频之上的 XAML 内容（弹幕、控制栏等）.
    /// </summary>
    public UIElement? OverlayContent
    {
        get => (UIElement?)GetValue(OverlayContentProperty);
        set => SetValue(OverlayContentProperty, value);
    }

    public static readonly DependencyProperty OverlayContentProperty = DependencyProperty.Register(
        nameof(OverlayContent),
        typeof(UIElement),
        typeof(MpvPlayer),
        new PropertyMetadata(null, (d, e) =>
            ((MpvPlayer)d).OnOverlayContentChanged((UIElement?)e.NewValue)
        )
    );

    /// <summary>
    /// 视图模型.
    /// </summary>
    public MpvPlayerViewModel? ViewModel
    {
        get => (MpvPlayerViewModel?)GetValue(ViewModelProperty);
        set => SetValue(ViewModelProperty, value);
    }

    public static readonly DependencyProperty ViewModelProperty = DependencyProperty.Register(
        nameof(ViewModel),
        typeof(MpvPlayerViewModel),
        typeof(MpvPlayer),
        new PropertyMetadata(null, (d, e) =>
            ((MpvPlayer)d).OnViewModelChanged(
                (MpvPlayerViewModel?)e.OldValue,
                (MpvPlayerViewModel?)e.NewValue
            )
        )
    );

    /// <summary>
    /// 刷新叠加层 XAML 岛的合成状态.
    /// </summary>
    public void RefreshOverlay() => _islandPlayer?.RefreshOverlay();

    public MpvPlayer()
    {
        DefaultStyleKey = typeof(MpvPlayer);
        Loaded += OnLoaded;
    }

    /// <inheritdoc/>
    protected override void OnApplyTemplate()
    {
        base.OnApplyTemplate();
        Grid? rootGrid = GetTemplateChild("RootGrid") as Grid;
        _islandPlayer?.HostReady -= OnHostReady;

        _islandPlayer = new MpvIslandPlayer
        {
            HorizontalAlignment = HorizontalAlignment.Stretch,
            VerticalAlignment = VerticalAlignment.Stretch,
        };
        _islandPlayer.HostReady += OnHostReady;

        if (rootGrid is not null)
        {
            rootGrid.Children.Clear();
            rootGrid.Children.Add(_islandPlayer);
        }

        SyncControlProperties();
        CheckAndInitializePlayer();
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        SyncControlProperties();
        CheckAndInitializePlayer();
    }

    private void OnViewModelChanged(MpvPlayerViewModel? oldValue, MpvPlayerViewModel? newValue)
    {
        oldValue?.PropertyChanged -= OnViewModelPropertyChanged;

        newValue?.PropertyChanged += OnViewModelPropertyChanged;

        SyncControlProperties();
        CheckAndInitializePlayer();
    }

    private void OnOverlayContentChanged(UIElement? overlayContent)
    {
        if (_islandPlayer is not null)
        {
            _islandPlayer.OverlayContent = overlayContent;
        }
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (_islandPlayer is null || ViewModel is null)
        {
            return;
        }

        if (e.PropertyName == nameof(MpvPlayerViewModel.IsHostVisible))
        {
            _islandPlayer.IsHostVisible = ViewModel.IsHostVisible;
        }
    }

    private void OnHostReady(object? sender, nint hostWindowHandle) => CheckAndInitializePlayer();

    private void SyncControlProperties()
    {
        if (_islandPlayer is null || ViewModel is null)
        {
            return;
        }

        Window? targetWindow = ResolveAttachedWindow();
        if (targetWindow is not null)
        {
            _islandPlayer.AttachedWindow = targetWindow;
        }

        _islandPlayer.IsHostVisible = ViewModel.IsHostVisible;
        _islandPlayer.OverlayContent = OverlayContent;
    }

    private Window? ResolveAttachedWindow()
    {
        if (ViewModel is not null && ViewModel.AttachedWindowHandle != 0)
        {
            Window? matched = _windowService.Windows.FirstOrDefault(w =>
                w.GetWindowHandle() == ViewModel.AttachedWindowHandle
            );
            if (matched is not null)
            {
                return matched;
            }
        }

        return _windowService.ActiveWindow;
    }

    private void CheckAndInitializePlayer()
    {
        if (
            IsLoaded
            && ViewModel is not null
            && _islandPlayer is { HostWindowHandle: not 0 } player
        )
        {
            _ = ViewModel.InitializeAsync(player, player.HostWindowHandle);
        }
    }
}
