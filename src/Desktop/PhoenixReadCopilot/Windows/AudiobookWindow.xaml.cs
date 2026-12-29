using CommunityToolkit.Mvvm.DependencyInjection;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using PhoenixReadCopilot.Contracts.Services;
using PhoenixReadCopilot.Controls.Components;
using PhoenixReadCopilot.Core.Contracts.Services;
using PhoenixReadCopilot.Core.Enums;
using PhoenixReadCopilot.Core.Models.Reading;
using PhoenixReadCopilot.Core.Models.Settings;
using PhoenixReadCopilot.Pages.Overlay;
using Windows.Graphics;
using WinUIEx;

namespace PhoenixReadCopilot.Windows;

/// <summary>
/// 独立有声听书窗口（与主窗口共享全局单例 IAudiobookPlaybackService，关闭窗口不断播）.
/// </summary>
internal sealed partial class AudiobookWindow : WindowEx, IPlayerHostWindow, ITipWindow
{
    private const int WindowMinWidth = 480;
    private const int WindowMinHeight = 400;

    private readonly WindowContextMenu _windowContextMenu;
    private readonly IWindowService _windowService;
    private readonly AppSettings _settings;
    private bool _isFirstActivated = true;
    private bool _isClosed;

    public AudiobookWindow()
    {
        _settings = Ioc.Default.GetRequiredService<ISettingsService>().Settings;
        _windowService = Ioc.Default.GetRequiredService<IWindowService>();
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
        Activated += OnActivated;
        Closed += OnClosed;
    }

    public void OpenAudiobook(AudiobookNavigationArgs args)
    {
        _windowService.ActiveWindow = this;
        TitleBar.Title = !string.IsNullOrWhiteSpace(args.Title)
            ? args.Title
            : Strings.Resources.AppName;
        Title = TitleBar.Title;
        Activate();
        MainFrame.Navigate(typeof(AudiobookPage), args);
    }

    public void EnterPlayerHostMode(PlayerDisplayMode mode)
    {
        TitleBar.Visibility =
            mode == PlayerDisplayMode.FullScreen ? Visibility.Collapsed : Visibility.Visible;
        TitleBar.IsBackButtonVisible =
            mode is PlayerDisplayMode.FullWindow or PlayerDisplayMode.CompactOverlay;
        TitleBar.IsBackButtonEnabled =
            mode is PlayerDisplayMode.FullWindow or PlayerDisplayMode.CompactOverlay;
        if (MainFrame.Content is AudiobookPage page)
        {
            TitleBar.Title = page.ViewModel.BookTitle;
            page.EnterHostModeState(mode);
        }
    }

    public void ExitPlayerHostMode()
    {
        TitleBar.Visibility = Visibility.Visible;
        TitleBar.IsBackButtonVisible = false;
        TitleBar.IsBackButtonEnabled = false;
        if (MainFrame.Content is AudiobookPage page)
        {
            TitleBar.Title = page.ViewModel.BookTitle;
            page.ExitHostModeState();
        }
    }

    public async Task ShowTipAsync(string text, InfoType type = InfoType.Error)
    {
        if (!DispatcherQueue.HasThreadAccess)
        {
            TaskCompletionSource tcs = new();
            DispatcherQueue.TryEnqueue(async () =>
            {
                try
                {
                    await ShowTipAsync(text, type);
                    tcs.TrySetResult();
                }
                catch (Exception ex)
                {
                    tcs.TrySetException(ex);
                }
            });
            await tcs.Task;
            return;
        }

        await TipPopup.ShowInPopupAsync(TipContainer, text, type);
    }

    private void InitializeWindowLayout()
    {
        double w =
            _settings.AudiobookWindowWidth > WindowMinWidth ? _settings.AudiobookWindowWidth : 1120;
        double h =
            _settings.AudiobookWindowHeight > WindowMinHeight
                ? _settings.AudiobookWindowHeight
                : 740;
        Width = w;
        Height = h;

        if (_settings.AudiobookWindowPositionLeft > 0 || _settings.AudiobookWindowPositionTop > 0)
        {
            AppWindow.Move(
                new PointInt32(
                    _settings.AudiobookWindowPositionLeft,
                    _settings.AudiobookWindowPositionTop
                )
            );
        }
        else
        {
            this.CenterOnScreen();
        }
    }

    private void SaveWindowBounds()
    {
        if (
            AppWindow.Presenter is OverlappedPresenter { State: OverlappedPresenterState.Maximized }
        )
        {
            _settings.IsAudiobookWindowMaximized = true;
            return;
        }

        _settings.IsAudiobookWindowMaximized = false;
        _settings.AudiobookWindowPositionLeft = AppWindow.Position.X;
        _settings.AudiobookWindowPositionTop = AppWindow.Position.Y;
        _settings.AudiobookWindowWidth = Width;
        _settings.AudiobookWindowHeight = Height;
        _ = Ioc.Default.GetRequiredService<ISettingsService>().SaveToDiskAsync();
    }

    private void OnActivated(object sender, WindowActivatedEventArgs args)
    {
        if (args.WindowActivationState != WindowActivationState.Deactivated)
        {
            _windowService.ActiveWindow = this;
        }

        if (_isFirstActivated)
        {
            _isFirstActivated = false;
            if (_settings.IsAudiobookWindowMaximized)
            {
                this.Maximize();
            }
        }
    }

    private void OnBackRequested(object sender, object args)
    {
        if (MainFrame.Content is AudiobookPage page && page.ViewModel.IsAnySpecialWindowMode)
        {
            page.ViewModel.ExitCurrentWindowMode();
        }
    }

    private void OnAppWindowClosing(AppWindow sender, AppWindowClosingEventArgs args)
    {
        if (!_isClosed)
        {
            SaveWindowBounds();
        }
    }

    private void OnClosed(object sender, WindowEventArgs args)
    {
        _isClosed = true;
        if (MainFrame.Content is AudiobookPage page)
        {
            page.ViewModel.Clean();
        }

        _windowService.UnregisterWindow(this);
    }
}
