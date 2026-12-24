using System.ComponentModel;
using System.Windows.Input;
using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using PhoenixReadCopilot.Controls.Components;
using PhoenixReadCopilot.Controls.Player;
using Windows.System;
using Symbol = FluentIcons.Common.Symbol;
using SymbolIcon = FluentIcons.WinUI.SymbolIcon;

namespace PhoenixReadCopilot.Controls.Core;

/// <summary>
/// 红果播放器.
/// </summary>
internal sealed partial class PhoenixReadPlayer
{
    private Func<FrameworkElement>? _createDanmakuControlFunc;
    private Func<FrameworkElement>? _createTransportControlFunc;
    private Func<SubtitlePresenter>? _createSubtitleControlFunc;

    private CursorGrid? _overlayContainer;
    private Panel? _operationContainer;
    private FrameworkElement? _danmakuControl;
    private FrameworkElement? _transportControl;
    private SubtitlePresenter? _subtitlePresenter;
    private ProgressBar? _progressBar;
    private Rectangle? _interactionControl;
    private StackPanel? _notificationContainer;
    private LoadingWidget? _loadingWidget;
    private EmptyHolder? _failedHolder;
    private MenuFlyout? _contextFlyout;

    /// <summary>
    /// 注入弹幕控件创建函数.
    /// </summary>
    public void InjectDanmakuControlFunc(Func<FrameworkElement> createDanmakuControlFunc) =>
        _createDanmakuControlFunc = createDanmakuControlFunc;

    /// <summary>
    /// 注入控制面板创建函数.
    /// </summary>
    public void InjectTransportControlFunc(Func<FrameworkElement> createTransportControlFunc) =>
        _createTransportControlFunc = createTransportControlFunc;

    /// <summary>
    /// 注入字幕控件创建函数.
    /// </summary>
    public void InjectSubtitleControlFunc(Func<SubtitlePresenter> createSubtitleControlFunc) =>
        _createSubtitleControlFunc = createSubtitleControlFunc;

    private CursorGrid CreateOverlayContainer()
    {
        CursorGrid rootGrid = new();

        _danmakuControl = _createDanmakuControlFunc?.Invoke();

        if (_danmakuControl is not null)
        {
            _danmakuControl.Margin = new Thickness(0);
            _danmakuControl.HorizontalAlignment = HorizontalAlignment.Stretch;
            _danmakuControl.VerticalAlignment = VerticalAlignment.Stretch;
            rootGrid.Children.Add(_danmakuControl);
        }

        _progressBar = new ProgressBar
        {
            Margin = new Thickness(0, 0, 0, 1),
            HorizontalAlignment = HorizontalAlignment.Stretch,
            VerticalAlignment = VerticalAlignment.Bottom,
            IsIndeterminate = ViewModel?.IsBuffering ?? false,
            Maximum = ViewModel?.Duration ?? 0,
            Value = ViewModel?.Position ?? 0,
            ShowPaused = ViewModel?.IsPaused ?? false,
            Visibility =
                ViewModel?.IsBottomProgressVisible ?? false
                    ? Visibility.Visible
                    : Visibility.Collapsed,
        };
        rootGrid.Children.Add(_progressBar);

        MenuFlyout contextFlyout = new();
        contextFlyout.Items.Add(
            new MenuFlyoutItem
            {
                Text = Strings.Resources.Screenshot,
                Command = ViewModel?.TakeScreenshotCommand,
                MinWidth = 160,
                Icon = new SymbolIcon { Symbol = Symbol.Screenshot },
            }
        );
        contextFlyout.Items.Add(
            new MenuFlyoutItem
            {
                Text = Strings.Resources.Reload,
                Command = ViewModel?.ReloadCommand,
                MinWidth = 160,
                Icon = new SymbolIcon { Symbol = Symbol.ArrowClockwise },
            }
        );

        _contextFlyout = contextFlyout;
        _interactionControl = new Rectangle
        {
            HorizontalAlignment = HorizontalAlignment.Stretch,
            VerticalAlignment = VerticalAlignment.Stretch,
            Fill = new SolidColorBrush(Colors.Transparent),
            Visibility = Visibility.Visible,
        };
        HookInteractionControlEvents(_interactionControl);
        rootGrid.Children.Add(_interactionControl);

        _notificationContainer = new StackPanel
        {
            HorizontalAlignment = HorizontalAlignment.Stretch,
            VerticalAlignment = VerticalAlignment.Top,
            Visibility = Visibility.Visible,
        };
        rootGrid.Children.Add(_notificationContainer);

        _operationContainer = new StackPanel
        {
            HorizontalAlignment = HorizontalAlignment.Stretch,
            VerticalAlignment = VerticalAlignment.Bottom,
        };

        _subtitlePresenter = _createSubtitleControlFunc?.Invoke();
        if (_subtitlePresenter is not null)
        {
            _subtitlePresenter.HorizontalAlignment = HorizontalAlignment.Stretch;
            _operationContainer.Children.Add(_subtitlePresenter);
        }

        _transportControl = _createTransportControlFunc?.Invoke();
        if (_transportControl is not null)
        {
            _transportControl.MinHeight = 16;
            _transportControl.HorizontalAlignment = HorizontalAlignment.Stretch;
            _transportControl.VerticalAlignment = VerticalAlignment.Bottom;
            _transportControl.SizeChanged += (_, _) => MeasureTransportTriggerRect();
            _operationContainer.Children.Add(_transportControl);
        }

        rootGrid.Children.Add(_operationContainer);

        _loadingWidget = new LoadingWidget
        {
            Margin = new Thickness(8),
            Text = Strings.Resources.LoadingAndWait,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Visibility =
                ViewModel?.IsPlayerDataLoading ?? false ? Visibility.Visible : Visibility.Collapsed,
        };
        rootGrid.Children.Add(_loadingWidget);

        _failedHolder = new EmptyHolder
        {
            Title = Strings.Resources.FailedToPlay,
            Description = Strings.Resources.FailedToPlayDescription,
            Symbol = Symbol.VideoClip,
            Visibility = ViewModel?.IsFailed ?? false ? Visibility.Visible : Visibility.Collapsed,
            ActionElement = new Button
            {
                HorizontalAlignment = HorizontalAlignment.Stretch,
                Command = ViewModel?.ReloadCommand,
                Content = Strings.Resources.Reload,
            },
        };
        rootGrid.Children.Add(_failedHolder);
        _overlayContainer = rootGrid;
        HookRootPointerEvents(rootGrid);
        return rootGrid;
    }

    private void HandleViewModelPropertyChanged(PropertyChangedEventArgs e)
    {
        if (ViewModel is not { } vm)
        {
            return;
        }

        if (e.PropertyName == nameof(vm.IsPaused))
        {
            _progressBar?.ShowPaused = vm.IsPaused;
        }
        else if (e.PropertyName == nameof(vm.IsBuffering))
        {
            _progressBar?.IsIndeterminate = vm.IsBuffering;
        }
        else if (e.PropertyName == nameof(vm.Duration))
        {
            _progressBar?.Maximum = vm.Duration;
        }
        else if (e.PropertyName == nameof(vm.Position))
        {
            _progressBar?.Value = vm.Position;
        }
        else if (e.PropertyName == nameof(vm.IsBottomProgressVisible))
        {
            _progressBar?.Visibility = vm.IsBottomProgressVisible
                ? Visibility.Visible
                : Visibility.Collapsed;
        }
        else if (e.PropertyName == nameof(vm.IsFailed))
        {
            _notificationContainer?.Visibility = vm.IsFailed
                ? Visibility.Collapsed
                : Visibility.Visible;

            _operationContainer?.Visibility = vm.IsFailed
                ? Visibility.Collapsed
                : Visibility.Visible;

            _failedHolder?.Visibility = vm.IsFailed ? Visibility.Visible : Visibility.Collapsed;
        }
        else if (e.PropertyName == nameof(vm.IsPlayerDataLoading))
        {
            _loadingWidget?.Visibility = vm.IsPlayerDataLoading
                ? Visibility.Visible
                : Visibility.Collapsed;

            if (!vm.IsPlayerDataLoading)
            {
                DispatcherQueue.TryEnqueue(() =>
                {
                    ArrangeSubtitleSize();
                    PlayerPresenter.RefreshOverlay();
                });
            }
        }
        else if (e.PropertyName == nameof(vm.IsDanmakuInputFocused))
        {
            DispatcherQueue.TryEnqueue(() => CheckTransportControlVisibility());
        }
    }

    private void AttachKeyboardAccelerators(UIElement target)
    {
        target.KeyboardAcceleratorPlacementMode = KeyboardAcceleratorPlacementMode.Hidden;
        AddAccelerator(VirtualKey.Up, () => ViewModel?.PlayPreviousCommand);
        AddAccelerator(VirtualKey.Down, () => ViewModel?.PlayNextCommand);
        AddAccelerator(VirtualKey.Left, () => ViewModel?.BackwardSkipCommand);
        AddAccelerator(VirtualKey.Right, () => ViewModel?.ForwardSkipCommand);
        AddAccelerator(VirtualKey.F9, () => ViewModel?.ToggleCompactOverlayCommand);
        AddAccelerator(
            VirtualKey.M,
            () => ViewModel?.ToggleCompactOverlayCommand,
            VirtualKeyModifiers.Control
        );
        AddAccelerator(VirtualKey.F10, () => ViewModel?.ToggleFullWindowCommand);
        AddAccelerator(VirtualKey.F11, () => ViewModel?.ToggleFullScreenCommand);
        AddAccelerator(VirtualKey.Escape, () => ViewModel?.BackToDefaultModeCommand);

        void AddAccelerator(
            VirtualKey key,
            Func<ICommand?> commandProvider,
            VirtualKeyModifiers modifiers = VirtualKeyModifiers.None
        )
        {
            KeyboardAccelerator accelerator = new()
            {
                Key = key,
                Modifiers = modifiers,
                IsEnabled = true,
            };

            accelerator.Invoked += (_, args) =>
            {
                if (
                    key is VirtualKey.Up or VirtualKey.Down or VirtualKey.Left or VirtualKey.Right
                    && target.XamlRoot is not null
                    && FocusManager.GetFocusedElement(target.XamlRoot)
                        is TextBox
                            or Slider
                            or ComboBox
                )
                {
                    return;
                }

                if (commandProvider() is { } command && command.CanExecute(null))
                {
                    command.Execute(null);
                    args.Handled = true;
                }
            };

            target.KeyboardAccelerators.Add(accelerator);
        }
    }
}
