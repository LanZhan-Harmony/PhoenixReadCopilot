using System.ComponentModel;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Mpv.Core.WinUI;
using PhoenixReadCopilot.ViewModels.Core;

namespace PhoenixReadCopilot.Controls.Core;

/// <summary>
/// MPV 播放器控件.
/// </summary>
internal sealed partial class MpvPlayer : Control
{
    private MpvIslandPlayer? _islandPlayer;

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
        if (_islandPlayer is not null)
        {
            _islandPlayer.HostReady -= OnHostReady;
        }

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
        if (oldValue is not null)
        {
            oldValue.PropertyChanged -= OnViewModelPropertyChanged;
        }

        if (newValue is not null)
        {
            newValue.PropertyChanged += OnViewModelPropertyChanged;
        }

        SyncControlProperties();
        CheckAndInitializePlayer();
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (_islandPlayer is null || ViewModel is null)
        {
            return;
        }

        if (e.PropertyName == nameof(MpvPlayerViewModel.OverlayContent))
        {
            _islandPlayer.OverlayContent = ViewModel.OverlayContent;
        }
        else if (e.PropertyName == nameof(MpvPlayerViewModel.IsHostVisible))
        {
            _islandPlayer.IsHostVisible = ViewModel.IsHostVisible;
        }
        else if (
            e.PropertyName == nameof(MpvPlayerViewModel.AttachedWindow)
            && ViewModel.AttachedWindow is not null
        )
        {
            _islandPlayer.AttachedWindow = ViewModel.AttachedWindow;
        }
    }

    private void OnHostReady(object? sender, nint hostWindowHandle) => CheckAndInitializePlayer();

    private void SyncControlProperties()
    {
        if (_islandPlayer is null || ViewModel is null)
        {
            return;
        }

        if (ViewModel.AttachedWindow is not null)
        {
            _islandPlayer.AttachedWindow = ViewModel.AttachedWindow;
        }

        _islandPlayer.IsHostVisible = ViewModel.IsHostVisible;
        _islandPlayer.OverlayContent = ViewModel.OverlayContent;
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
