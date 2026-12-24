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
    private DispatcherTimer? _seekDebounceTimer;
    private double _pendingSeekPosition = -1;
    private bool _isPointerInteracting;
    private double _lastSliderMaximum;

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
        CancelPendingSeek();
        _isPointerInteracting = false;
        _lastSliderMaximum = newValue?.Duration ?? 0;
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (
            e.PropertyName
            is nameof(PlayerViewModelBase.Duration)
                or nameof(PlayerViewModelBase.IsPlayerDataLoading)
        )
        {
            // 切集或时长变化时取消未提交的 Seek，避免旧剧集滑块位置误作用到新剧集
            CancelPendingSeek();
            _isPointerInteracting = false;
            if (e.PropertyName == nameof(PlayerViewModelBase.Duration) && ViewModel is not null)
            {
                _lastSliderMaximum = ViewModel.Duration;
            }
        }
    }

    private void OnVolumeSliderValueChanged(object sender, RangeBaseValueChangedEventArgs e) =>
        ViewModel?.SetVolume(Convert.ToInt32(e.NewValue));

    private void OnProgressSliderPointerPressed(object sender, PointerRoutedEventArgs e)
    {
        _isPointerInteracting = true;

        // WinUI Slider 的内部 PointerPressed 处理会在本回调之前同步更新 Value，
        // 单击轨道时 ValueChanged 可能先于 _isPointerInteracting=true 触发，此处补录一次目标位置
        if (
            ViewModel is not null
            && !ViewModel.IsPlayerDataLoading
            && Math.Abs(ProgressSlider.Maximum - _lastSliderMaximum) <= 0.001
            && Math.Abs(ProgressSlider.Value - ViewModel.Position) >= 1.5
        )
        {
            ScheduleSeek(ProgressSlider.Value);
        }
    }

    private void OnProgressSliderValueChanged(object sender, RangeBaseValueChangedEventArgs e)
    {
        if (ViewModel is null || ViewModel.IsPlayerDataLoading)
        {
            return;
        }

        // 切集导致 Maximum 缩小时，WinUI 会自动将 Value 钳制到新的 Maximum 并触发 ValueChanged；
        // 非用户交互（未按下指针且未获得键盘焦点）引起的变更一律忽略，防止误 Seek 到片尾连跳
        bool isMaximumChanged = Math.Abs(ProgressSlider.Maximum - _lastSliderMaximum) > 0.001;
        if (isMaximumChanged)
        {
            _lastSliderMaximum = ProgressSlider.Maximum;
        }

        bool isUserInitiated =
            _isPointerInteracting || ProgressSlider.FocusState == FocusState.Keyboard;
        if (!isUserInitiated || isMaximumChanged)
        {
            CancelPendingSeek();
            return;
        }

        // 常规播放微小步进，不触发防抖和底层 Seek
        if (Math.Abs(e.NewValue - ViewModel.Position) < 1.5)
        {
            return;
        }

        ScheduleSeek(e.NewValue);
    }

    private void ScheduleSeek(double targetPosition)
    {
        _pendingSeekPosition = targetPosition;

        if (_seekDebounceTimer is null)
        {
            _seekDebounceTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(160) };
            _seekDebounceTimer.Tick += (_, _) =>
            {
                _seekDebounceTimer.Stop();
                CommitPendingSeek();
            };
        }

        _seekDebounceTimer.Stop();
        _seekDebounceTimer.Start();
    }

    private void OnProgressSliderPointerReleased(object sender, PointerRoutedEventArgs e)
    {
        CommitPendingSeek();
        _isPointerInteracting = false;
    }

    private void OnProgressSliderPointerCaptureLost(object sender, PointerRoutedEventArgs e)
    {
        CommitPendingSeek();
        _isPointerInteracting = false;
    }

    private void CancelPendingSeek()
    {
        _seekDebounceTimer?.Stop();
        _pendingSeekPosition = -1;
    }

    private void CommitPendingSeek()
    {
        _seekDebounceTimer?.Stop();
        if (_pendingSeekPosition >= 0)
        {
            double target = _pendingSeekPosition;
            _pendingSeekPosition = -1;
            ViewModel?.Seek(Convert.ToInt32(target));
        }
    }

    private void OnSpeedSliderValueChanged(object sender, RangeBaseValueChangedEventArgs e) =>
        ViewModel?.SetSpeed(Math.Round(e.NewValue, 1));
}
