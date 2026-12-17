using System.ComponentModel;
using CommunityToolkit.Mvvm.DependencyInjection;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Shapes;
using PhoenixReadCopilot.Core.Contracts.Services;
using PhoenixReadCopilot.Core.Enums;
using PhoenixReadCopilot.Core.Models.Settings;
using PhoenixReadCopilot.ViewModels.Core;
using PhoenixReadCopilot.ViewModels.Items;
using Windows.Foundation;

namespace PhoenixReadCopilot.Controls.Core;

internal sealed partial class PhoenixReadPlayer : UserControl
{
    private readonly AppSettings _settings;

    public PlayerViewModelBase? ViewModel
    {
        get => (PlayerViewModelBase?)GetValue(ViewModelProperty);
        set => SetValue(ViewModelProperty, value);
    }

    public static readonly DependencyProperty ViewModelProperty = DependencyProperty.Register(
        nameof(ViewModel),
        typeof(PlayerViewModelBase),
        typeof(PhoenixReadPlayer),
        new PropertyMetadata(null, (d, e) =>
            ((PhoenixReadPlayer)d).OnViewModelChanged(
                (PlayerViewModelBase?)e.OldValue,
                (PlayerViewModelBase?)e.NewValue
            )
        )
    );

    private Rect _transportControlTriggerRect;
    private DispatcherTimer? _cursorTimer;

    private bool _isHolding;
    private double _lastSpeed;
    private double _cursorStayTime;
    private double _mtcStayTime;
    private bool _isCursorDisposed;
    private Point? _lastPointerPoint;
    private Point? _lastRelativeMTCPoint;
    private bool _isDoubleTapped;

    private double _manipulationDeltaX;
    private double _manipulationDeltaY;
    private double _manipulationProgress;
    private double _manipulationVolume;
    private double _manipulationUnitLength;
    private bool _manipulationBeforeIsPlay;
    private PlayerManipulationType _manipulationType = PlayerManipulationType.None;
    private DateTimeOffset? _lastPressedTime;
    private DateTimeOffset? _lastRightArrowPressedTime;
    private bool? _isPointerHasPressed;
    private int _wheelDeltaAccumulator;
    private DateTimeOffset _lastWheelTriggerTime = DateTimeOffset.MinValue;

    public PhoenixReadPlayer()
    {
        _settings = Ioc.Default.GetRequiredService<ISettingsService>().Settings;
        InitializeComponent();
    }

    /// <summary>
    /// 获取当前是否有文本框获得焦点.
    /// </summary>
    /// <returns>结果.</returns>
    public bool IsTextBoxFocused() =>
        _overlayContainer is not null
        && FocusManager.GetFocusedElement(_overlayContainer.XamlRoot) is TextBox;

    /// <summary>
    /// 标记右箭头按下时间.
    /// </summary>
    public void MarkRightArrowKeyPressedTime()
    {
        if (_lastRightArrowPressedTime is not null)
        {
            return;
        }

        _lastRightArrowPressedTime = DateTimeOffset.Now;
    }

    /// <summary>
    /// 取消右箭头按下.
    /// </summary>
    public void CancelRightArrowKey()
    {
        if (_isHolding)
        {
            ToggleTripleSpeed(false);
        }
        else if (
            _lastPressedTime is null
            || DateTimeOffset.Now - _lastPressedTime < TimeSpan.FromSeconds(1)
        )
        {
            ViewModel?.ForwardSkip();
        }

        _lastRightArrowPressedTime = null;
    }

    /// <summary>
    /// 暂停播放器内部计时器（用于浮层隐藏复用时省电）.
    /// </summary>
    public void PauseTimers() => _cursorTimer?.Stop();

    /// <summary>
    /// 恢复播放器内部计时器（用于浮层重新显示时恢复）.
    /// </summary>
    public void ResumeTimers()
    {
        if (_cursorTimer is null)
        {
            _cursorTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(0.5) };
            _cursorTimer.Tick += OnCursorTimerTick;
        }

        if (!_cursorTimer.IsEnabled)
        {
            _cursorTimer.Start();
        }
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (_cursorTimer is null)
        {
            _cursorTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(0.5) };
            _cursorTimer.Tick += OnCursorTimerTick;
        }

        if (ViewModel is null)
        {
            return;
        }

        PlayerPresenter.ViewModel = ViewModel;
        ViewModel.SetIsTextBoxFocusedFunc(IsTextBoxFocused);
        SizeChanged += OnSizeChanged;

        DispatcherQueue.TryEnqueue(DispatcherQueuePriority.Low, () =>
        {
            ArrangeSubtitleSize();
            MeasureTransportTriggerRect();
        });

        _cursorTimer?.Start();
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        UnHookEventsWithoutViewModel();
        if (ViewModel is not null)
        {
            ViewModel.RequestShowNotification -= OnRequestShowNotification;
            ViewModel.RequestCancelNotification -= OnRequestCancelNotification;
            ViewModel.PropertyChanged -= OnViewModelInnerPropertyChanged;
            ViewModel.Initialized -= OnViewModelInitialized;
        }

        ViewModel = null;
        PlayerPresenter.ViewModel = null;
    }

    private void OnViewModelChanged(PlayerViewModelBase? oldValue, PlayerViewModelBase? newValue)
    {
        if (newValue is null)
        {
            PlayerPresenter.ViewModel = null;
            return;
        }

        if (oldValue is not null)
        {
            oldValue.PropertyChanged -= OnViewModelInnerPropertyChanged;
            oldValue.RequestShowNotification -= OnRequestShowNotification;
            oldValue.RequestCancelNotification -= OnRequestCancelNotification;
            oldValue.Initialized -= OnViewModelInitialized;
        }

        PlayerPresenter.ViewModel = newValue;
        newValue.PropertyChanged += OnViewModelInnerPropertyChanged;
        newValue.RequestShowNotification += OnRequestShowNotification;
        newValue.RequestCancelNotification += OnRequestCancelNotification;
        newValue.Initialized += OnViewModelInitialized;

        DispatcherQueue.TryEnqueue(DispatcherQueuePriority.Low, ArrangeSubtitleSize);
    }

    private void HookRootPointerEvents(CursorGrid overlayContainer)
    {
        overlayContainer.PointerMoved += OnRootPointerMoved;
        overlayContainer.PointerEntered += OnRootPointerEntered;
        overlayContainer.PointerExited += OnRootPointerExited;
        overlayContainer.PointerPressed += OnRootPointerPressed;
        overlayContainer.PointerCanceled += OnRootPointerCanceled;
        overlayContainer.PointerReleased += OnRootPointerReleased;
    }

    private void ToggleTripleSpeed(bool isQuick)
    {
        if (ViewModel is null)
        {
            return;
        }

        _isHolding = isQuick;
        if (isQuick)
        {
            _lastSpeed = ViewModel.Speed;
            ViewModel.SetSpeed(3d);
        }
        else
        {
            _lastSpeed = _lastSpeed == 0 ? 1.0 : _lastSpeed;
            ViewModel.SetSpeed(_lastSpeed);
            _lastSpeed = 0;
            _lastPressedTime = null;
        }
    }

    private void UnhookRootPointerEvents()
    {
        if (_overlayContainer is not null)
        {
            _overlayContainer.PointerMoved -= OnRootPointerMoved;
            _overlayContainer.PointerEntered -= OnRootPointerEntered;
            _overlayContainer.PointerExited -= OnRootPointerExited;
            _overlayContainer.PointerPressed -= OnRootPointerPressed;
            _overlayContainer.PointerCanceled -= OnRootPointerCanceled;
            _overlayContainer.PointerReleased -= OnRootPointerReleased;
        }
    }

    private void HookInteractionControlEvents(Rectangle interactionControl)
    {
        interactionControl.DoubleTapped += OnCoreDoubleTapped;
        interactionControl.ManipulationMode =
            ManipulationModes.TranslateX | ManipulationModes.TranslateY;
        interactionControl.ManipulationStarted += OnInteractionControlManipulationStarted;
        interactionControl.ManipulationDelta += OnInteractionControlManipulationDelta;
        interactionControl.ManipulationCompleted += OnInteractionControlManipulationCompleted;
        interactionControl.PointerWheelChanged += OnInteractionControlPointerWheelChanged;
    }

    private void UnhookInteractionControlEvents()
    {
        if (_interactionControl is not null)
        {
            _interactionControl.DoubleTapped -= OnCoreDoubleTapped;
            _interactionControl.ManipulationStarted -= OnInteractionControlManipulationStarted;
            _interactionControl.ManipulationDelta -= OnInteractionControlManipulationDelta;
            _interactionControl.ManipulationCompleted -= OnInteractionControlManipulationCompleted;
            _interactionControl.PointerWheelChanged -= OnInteractionControlPointerWheelChanged;
        }
    }

    private void UnHookEventsWithoutViewModel()
    {
        SizeChanged -= OnSizeChanged;

        if (_cursorTimer is not null)
        {
            _cursorTimer.Tick -= OnCursorTimerTick;
            _cursorTimer.Stop();
            _cursorTimer = null;
        }

        UnhookInteractionControlEvents();
        UnhookRootPointerEvents();
    }

    private void HandlePointerEvent(
        PointerRoutedEventArgs e,
        bool forceHideTransportControls = false
    )
    {
        RestoreCursor();
        bool isManual = _settings.MTCBehavior == MTCBehavior.Manual;
        if (!isManual)
        {
            if (forceHideTransportControls)
            {
                _lastPointerPoint = null;
                _mtcStayTime = 0;
                SetTransportVisibility(false);
                return;
            }

            _mtcStayTime = 0;
            CheckTransportControlVisibility(e);
        }
    }

    private void OnRequestShowNotification(object? sender, PlayerNotificationItemViewModel e)
    {
        if (_notificationContainer is null)
        {
            return;
        }

        _notificationContainer.Visibility = Visibility.Visible;
        _notificationContainer.Children.Clear();
        PlayerNotificationControl control = new() { ViewModel = e };
        e.IsNotificationVisible = true;
        _notificationContainer.Children.Add(control);
    }

    private void OnRequestCancelNotification(object? sender, EventArgs e)
    {
        if (_notificationContainer?.Children.FirstOrDefault() is PlayerNotificationControl control)
        {
            control.ViewModel?.Cancel();
            _notificationContainer.Children.Clear();
        }
    }

    private void OnViewModelInitialized(object? sender, EventArgs e)
    {
        if (_overlayContainer is not null)
        {
            return;
        }

        CursorGrid overlayContainer = CreateOverlayContainer();
        if (ViewModel is MpvPlayerViewModel mpvVm)
        {
            overlayContainer.Children.Add(CreateHiddenControlsContainer());
            mpvVm.AttachOverlay(overlayContainer);
        }
        else
        {
            RootGrid.Children.Add(overlayContainer);
        }
    }

    private void OnCoreDoubleTapped(object sender, DoubleTappedRoutedEventArgs e)
    {
        if (ViewModel is null)
        {
            return;
        }

        _isDoubleTapped = true;
        bool isManual = _settings.MTCBehavior == MTCBehavior.Manual;
        if (isManual)
        {
            ViewModel.TogglePlayPause();
        }
        else
        {
            ViewModel.ToggleFullScreen();

            if (ViewModel.IsPaused)
            {
                ViewModel.TogglePlayPause();
            }
        }
    }

    private void OnViewModelInnerPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (_overlayContainer is not null)
        {
            HandleViewModelPropertyChanged(e);
        }

        if (ViewModel is not null && e.PropertyName == "IsPaused" && _transportControl is not null)
        {
            if (
                _transportControl.Visibility == Visibility.Collapsed
                && (ViewModel.IsPlayerDataLoading || _mtcStayTime >= 2)
            )
            {
                // 控制器此前已处于隐藏状态，在切集加载或未活动时保持隐藏，避免闪现弹出
                return;
            }

            SetTransportVisibility(ViewModel.IsPaused);
        }
    }

    private void OnSizeChanged(object sender, SizeChangedEventArgs e)
    {
        MeasureTransportTriggerRect();
        ArrangeSubtitleSize();
    }
}
