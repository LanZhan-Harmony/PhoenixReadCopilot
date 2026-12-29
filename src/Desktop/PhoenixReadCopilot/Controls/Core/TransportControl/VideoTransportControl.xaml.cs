using System.ComponentModel;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Input;
using PhoenixReadCopilot.ViewModels.Core;

namespace PhoenixReadCopilot.Controls.Core;

/// <summary>
/// 视频播放器控件.
/// </summary>
internal sealed partial class VideoTransportControl : UserControl
{
    private bool _isPointerInteracting;

    public PlayerViewModelBase? ViewModel
    {
        get => (PlayerViewModelBase?)GetValue(ViewModelProperty);
        set => SetValue(ViewModelProperty, value);
    }

    public static readonly DependencyProperty ViewModelProperty = DependencyProperty.Register(
        nameof(ViewModel),
        typeof(PlayerViewModelBase),
        typeof(VideoTransportControl),
        new PropertyMetadata(null, (d, e) =>
            ((VideoTransportControl)d).OnViewModelChanged(
                (PlayerViewModelBase?)e.OldValue,
                (PlayerViewModelBase?)e.NewValue
            )
        )
    );

    /// <summary>
    /// 左侧内容.
    /// </summary>
    public object LeftContent
    {
        get => (object)GetValue(LeftContentProperty);
        set => SetValue(LeftContentProperty, value);
    }

    public static readonly DependencyProperty LeftContentProperty = DependencyProperty.Register(
        nameof(LeftContent),
        typeof(object),
        typeof(VideoTransportControl),
        new PropertyMetadata(null)
    );

    /// <summary>
    /// 中部内容.
    /// </summary>
    public object MiddleContent
    {
        get => (object)GetValue(MiddleContentProperty);
        set => SetValue(MiddleContentProperty, value);
    }

    public static readonly DependencyProperty MiddleContentProperty = DependencyProperty.Register(
        nameof(MiddleContent),
        typeof(object),
        typeof(VideoTransportControl),
        new PropertyMetadata(null)
    );

    /// <summary>
    /// 右侧内容.
    /// </summary>
    public object RightContent
    {
        get => (object)GetValue(RightContentProperty);
        set => SetValue(RightContentProperty, value);
    }

    public static readonly DependencyProperty RightContentProperty = DependencyProperty.Register(
        nameof(RightContent),
        typeof(object),
        typeof(VideoTransportControl),
        new PropertyMetadata(null)
    );

    public VideoTransportControl()
    {
        InitializeComponent();
        ProgressSlider.AddHandler(
            PointerPressedEvent,
            new PointerEventHandler(OnProgressSliderPointerPressed),
            handledEventsToo: true
        );
        ProgressSlider.AddHandler(
            PointerReleasedEvent,
            new PointerEventHandler(OnProgressSliderPointerReleased),
            handledEventsToo: true
        );
        ProgressSlider.AddHandler(
            PointerCaptureLostEvent,
            new PointerEventHandler(OnProgressSliderPointerCaptureLost),
            handledEventsToo: true
        );
    }

    private void OnViewModelChanged(PlayerViewModelBase? oldValue, PlayerViewModelBase? newValue)
    {
        oldValue?.PropertyChanged -= OnViewModelPropertyChanged;
        newValue?.PropertyChanged += OnViewModelPropertyChanged;
        _isPointerInteracting = false;
        SyncProgressSliderValue();
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(PlayerViewModelBase.Position))
        {
            if (!_isPointerInteracting)
            {
                SyncProgressSliderValue();
            }
            return;
        }

        if (
            e.PropertyName
            is nameof(PlayerViewModelBase.Duration)
                or nameof(PlayerViewModelBase.IsPlayerDataLoading)
        )
        {
            // 切集或时长变化时重置交互状态，避免按住滑块切集后松手把旧位置误 Seek 到新剧集
            _isPointerInteracting = false;
            SyncProgressSliderValue();
        }
    }

    private void SyncProgressSliderValue()
    {
        if (ViewModel is null)
        {
            ProgressSlider.Value = 0;
            return;
        }

        ProgressSlider.Value = Math.Clamp(ViewModel.Position, 0, Math.Max(0, ViewModel.Duration));
    }

    private void OnVolumeSliderValueChanged(object sender, RangeBaseValueChangedEventArgs e) =>
        ViewModel?.SetVolume(Convert.ToInt32(e.NewValue));

    private void OnProgressSliderPointerPressed(object sender, PointerRoutedEventArgs e) =>
        _isPointerInteracting = true;

    private void OnProgressSliderPointerReleased(object sender, PointerRoutedEventArgs e) =>
        CommitProgressSeek();

    private void OnProgressSliderPointerCaptureLost(object sender, PointerRoutedEventArgs e) =>
        CommitProgressSeek();

    private void CommitProgressSeek()
    {
        if (!_isPointerInteracting)
        {
            return;
        }

        _isPointerInteracting = false;
        if (ViewModel is null || ViewModel.IsPlayerDataLoading)
        {
            return;
        }

        ViewModel.Seek(Convert.ToInt32(ProgressSlider.Value));
    }

    private void OnSpeedSliderValueChanged(object sender, RangeBaseValueChangedEventArgs e) =>
        ViewModel?.SetSpeed(Math.Round(e.NewValue, 1));
}
