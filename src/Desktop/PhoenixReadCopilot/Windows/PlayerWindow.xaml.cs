using CommunityToolkit.Mvvm.DependencyInjection;
using Microsoft.UI.Input;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using PhoenixReadCopilot.Contracts.Services;
using PhoenixReadCopilot.Controls.Components;
using PhoenixReadCopilot.Core.Contracts.Services;
using PhoenixReadCopilot.Core.Enums;
using PhoenixReadCopilot.Core.Models.Media;
using PhoenixReadCopilot.Core.Models.Settings;
using PhoenixReadCopilot.Pages.Overlay;
using Windows.Graphics;
using Windows.System;
using Windows.Win32;
using Windows.Win32.Foundation;
using WinUIEx;

namespace PhoenixReadCopilot.Windows;

/// <summary>
/// 播放器窗口.
/// </summary>
internal sealed partial class PlayerWindow : WindowEx, IPlayerHostWindow, ITipWindow
{
    private readonly WindowContextMenu _windowContextMenu;
    private readonly IWindowService _windowService;
    private readonly IGlobalKeyboardHookService _keyboardHookService;
    private readonly IStatisticsService _statisticsService;
    private readonly AppSettings _settings;

    private const int WindowMinWidth = 640;
    private const int WindowMinHeight = 480;
    private readonly InputActivationListener _inputActivationListener;
    private bool _isFirstActivated = true;
    private bool _isPlayerClosed;

    public PlayerWindow()
    {
        _settings = Ioc.Default.GetRequiredService<ISettingsService>().Settings;
        _statisticsService = Ioc.Default.GetRequiredService<IStatisticsService>();
        _windowService = Ioc.Default.GetRequiredService<IWindowService>();
        _keyboardHookService = Ioc.Default.GetRequiredService<IGlobalKeyboardHookService>();
        InitializeComponent();
        ExtendsContentIntoTitleBar = true;
        SetTitleBar(TitleBar);
        AppWindow.SetIcon("Assets/Logo/Icon.ico");
        AppWindow.TitleBar.PreferredHeightOption = TitleBarHeightOption.Standard;
        MinWidth = WindowMinWidth;
        MinHeight = WindowMinHeight;
        InitializeWindowLayout();
        _windowContextMenu = new WindowContextMenu(this);
        AppWindow.Closing += OnAppWindowClosing;
        _windowService.RegisterWindow(this);
        _inputActivationListener = InputActivationListener.GetForWindowId(AppWindow.Id);
        _inputActivationListener.InputActivationChanged += OnInputActivationChanged;
        Activated += OnActivated;
        Closed += OnClosed;
    }

    /// <summary>
    /// 打开可播放媒体内容.
    /// </summary>
    public void OpenPlayable(PlayableMedia media)
    {
        _windowService.ActiveWindow = this;
        Activate();
        MainFrame.Navigate(typeof(VideoPlayerPage), media);
    }

    /// <inheritdoc/>
    public void EnterPlayerHostMode(PlayerDisplayMode mode)
    {
        TitleBar.Visibility =
            mode == PlayerDisplayMode.FullScreen ? Visibility.Collapsed : Visibility.Visible;
        TitleBar.IsBackButtonVisible =
            mode is PlayerDisplayMode.FullWindow or PlayerDisplayMode.CompactOverlay;
        TitleBar.IsBackButtonEnabled =
            mode is PlayerDisplayMode.FullWindow or PlayerDisplayMode.CompactOverlay;
        if (MainFrame.Content is VideoPlayerPage vPage)
        {
            TitleBar.Title = vPage.ViewModel.Metadata.Title;
            vPage.EnterPlayerHostMode();
        }
    }

    /// <inheritdoc/>
    public void ExitPlayerHostMode()
    {
        TitleBar.Visibility = Visibility.Visible;
        TitleBar.Title = Strings.Resources.AppName;
        TitleBar.IsBackButtonVisible = false;
        if (MainFrame.Content is VideoPlayerPage vPage)
        {
            vPage.ExitPlayerHostMode();
        }
    }

    /// <inheritdoc/>
    public async Task ShowTipAsync(string text, InfoType type = InfoType.Error)
    {
        TipPopup popup = new() { Text = text };
        TipContainer.Visibility = Visibility.Visible;
        TipContainer.Children.Add(popup);
        await popup.ShowAsync(type);
        TipContainer.Children.Remove(popup);
        TipContainer.Visibility = Visibility.Collapsed;
    }

    private PointInt32 GetSavedWindowPosition()
    {
        int left = _settings.PlayerWindowPositionLeft;
        int top = _settings.PlayerWindowPositionTop;
        return new PointInt32(left, top);
    }

    private void OnActivated(object sender, WindowActivatedEventArgs args)
    {
        if (args.WindowActivationState != WindowActivationState.Deactivated)
        {
            _windowService.ActiveWindow = this;
        }
    }

    private void InitializeWindowLayout()
    {
        if (!_isFirstActivated)
        {
            return;
        }

        PointInt32 lastPoint = GetSavedWindowPosition();
        DisplayArea displayArea = DisplayArea.GetFromPoint(lastPoint, DisplayAreaFallback.Primary)
            ?? DisplayArea.Primary;
        RectInt32 rect = GetRenderRect(displayArea.WorkArea);
        AppWindow.MoveAndResize(rect);

        bool isMaximized = _settings.IsPlayerWindowMaximized;
        if (isMaximized)
        {
            (AppWindow.Presenter as OverlappedPresenter)?.Maximize();
        }

        _isFirstActivated = false;
    }

    private void OnAppWindowClosing(AppWindow sender, AppWindowClosingEventArgs e)
    {
        ClosePlayer();
    }

    private async void OnClosed(object sender, WindowEventArgs e)
    {
        ClosePlayer();

        AppWindow.Closing -= OnAppWindowClosing;
        _inputActivationListener.InputActivationChanged -= OnInputActivationChanged;
        _keyboardHookService.KeyDown -= OnWindowKeyDown;
        _keyboardHookService.KeyUp -= OnWindowKeyUp;
        Activated -= OnActivated;
        Closed -= OnClosed;

        _windowService.UnregisterWindow(this);
        _keyboardHookService.Stop();
        SaveCurrentWindowStats();
        try
        {
            await _statisticsService.FlushAsync();
        }
        catch { }
    }

    private void OnInputActivationChanged(
        InputActivationListener sender,
        InputActivationListenerActivationChangedEventArgs args
    )
    {
        bool isDeactivated = sender.State == InputActivationState.Deactivated;
        if (isDeactivated)
        {
            _keyboardHookService.KeyDown -= OnWindowKeyDown;
            _keyboardHookService.KeyUp -= OnWindowKeyUp;
            _keyboardHookService.Stop();
        }
        else
        {
            _windowService.ActiveWindow = this;
            _keyboardHookService.Start();
            _keyboardHookService.KeyDown += OnWindowKeyDown;
            _keyboardHookService.KeyUp += OnWindowKeyUp;
        }
    }

    private bool TryBackToDefaultMode()
    {
        if (MainFrame.Content is VideoPlayerPage vPage)
        {
            vPage.ViewModel.Player.BackToDefaultMode();
            return true;
        }

        return false;
    }

    private bool TryTogglePlayPauseIfInPlayer()
    {
        if (MainFrame.Content is VideoPlayerPage vPage)
        {
            return vPage.ViewModel.Player.TryTogglePlayPause();
        }

        return false;
    }

    private bool TryMarkRightArrowPressedTime()
    {
        if (MainFrame.Content is VideoPlayerPage vPage)
        {
            return vPage.MarkRightArrowPressed();
        }

        return false;
    }

    private bool TryCancelRightArrow()
    {
        if (MainFrame.Content is VideoPlayerPage vPage)
        {
            return vPage.CancelRightArrow();
        }

        return false;
    }

    private void ClosePlayer()
    {
        if (_isPlayerClosed)
        {
            return;
        }

        _isPlayerClosed = true;
        if (MainFrame.Content is VideoPlayerPage vPage)
        {
            vPage.ViewModel.Clean();
        }
    }

    private void OnWindowKeyDown(object? sender, PlayerKeyboardEventArgs e)
    {
        if (e.Key is VirtualKey.Space or VirtualKey.Pause)
        {
            if (e.Key == VirtualKey.Space)
            {
                object focusEle = FocusManager.GetFocusedElement(MainFrame.XamlRoot);
                if (focusEle is TextBox)
                {
                    return;
                }
            }

            e.Handled = TryTogglePlayPauseIfInPlayer();
        }
        else if (e.Key == VirtualKey.Right)
        {
            e.Handled = TryMarkRightArrowPressedTime();
        }
    }

    private void OnWindowKeyUp(object? sender, PlayerKeyboardEventArgs e)
    {
        if (e.Key == VirtualKey.Right)
        {
            e.Handled = TryCancelRightArrow();
        }
    }

    private RectInt32 GetRenderRect(RectInt32 workArea)
    {
        double scaleFactor = this.GetDpiForWindow() / 96d;
        double previousWidth = _settings.PlayerWindowWidth;
        double previousHeight = _settings.PlayerWindowHeight;
        int width = Convert.ToInt32(previousWidth * scaleFactor);
        int height = Convert.ToInt32(previousHeight * scaleFactor);

        // Ensure the window is not larger than the work area.
        if (height > workArea.Height - 20)
        {
            height = workArea.Height - 20;
        }

        PointInt32 lastPoint = GetSavedWindowPosition();
        bool isZeroPoint = lastPoint is { X: 0, Y: 0 };
        bool isValidPosition = lastPoint.X >= workArea.X && lastPoint.Y >= workArea.Y;
        double left = isZeroPoint || !isValidPosition ? (workArea.Width - width) / 2d : lastPoint.X;
        double top =
            isZeroPoint || !isValidPosition ? (workArea.Height - height) / 2d : lastPoint.Y;
        return new RectInt32(Convert.ToInt32(left), Convert.ToInt32(top), width, height);
    }

    private void SaveCurrentWindowStats()
    {
        int left = AppWindow.Position.X;
        int top = AppWindow.Position.Y;
        BOOL isMaximized = PInvoke.IsZoomed(new HWND(this.GetWindowHandle()));
        _settings.IsPlayerWindowMaximized = isMaximized;

        if (!isMaximized)
        {
            _settings.PlayerWindowPositionLeft = left;
            _settings.PlayerWindowPositionTop = top;

            if (Height >= WindowMinHeight && Width >= WindowMinWidth)
            {
                _settings.PlayerWindowHeight = Height;
                _settings.PlayerWindowWidth = Width;
            }
        }
    }

    private void OnPointerPressed(object sender, PointerRoutedEventArgs e)
    {
        PointerPoint point = e.GetCurrentPoint((UIElement)sender);
        if (point.Properties.IsXButton1Pressed || point.Properties.IsXButton2Pressed)
        {
            e.Handled = true;
            TryBackToDefaultMode();
        }
    }

    private void OnBackRequested(Microsoft.UI.Xaml.Controls.TitleBar sender, object args)
    {
        TryBackToDefaultMode();
    }
}
