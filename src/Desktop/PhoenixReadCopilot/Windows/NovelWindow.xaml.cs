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
using Windows.Win32;
using Windows.Win32.Foundation;
using WinUIEx;

namespace PhoenixReadCopilot.Windows;

/// <summary>
/// 独立小说阅读窗口.
/// </summary>
internal sealed partial class NovelWindow : WindowEx, IPlayerHostWindow, ITipWindow
{
    private readonly WindowContextMenu _windowContextMenu;
    private readonly IWindowService _windowService;
    private readonly AppSettings _settings;

    private const int WindowMinWidth = 640;
    private const int WindowMinHeight = 480;
    private bool _isFirstActivated = true;
    private bool _isNovelClosed;

    public NovelWindow()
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

    /// <summary>
    /// 在独立窗口中打开指定小说.
    /// </summary>
    public void OpenNovel(NovelNavigationArgs args)
    {
        _windowService.ActiveWindow = this;
        TitleBar.Title = !string.IsNullOrWhiteSpace(args.Title)
            ? args.Title
            : Strings.Resources.AppName;
        Title = TitleBar.Title;
        Activate();
        MainFrame.Navigate(typeof(NovelPage), args);
    }

    /// <inheritdoc/>
    public void EnterPlayerHostMode(PlayerDisplayMode mode)
    {
        // 仅全屏隐藏系统标题栏；全窗口/小窗保留系统标题栏以便拖动，同时隐藏页面内顶栏
        TitleBar.Visibility =
            mode == PlayerDisplayMode.FullScreen ? Visibility.Collapsed : Visibility.Visible;
        TitleBar.IsBackButtonVisible =
            mode is PlayerDisplayMode.FullWindow or PlayerDisplayMode.CompactOverlay;
        TitleBar.IsBackButtonEnabled =
            mode is PlayerDisplayMode.FullWindow or PlayerDisplayMode.CompactOverlay;
        if (MainFrame.Content is NovelPage nPage)
        {
            TitleBar.Title = nPage.ViewModel.BookTitle;
            nPage.EnterHostModeState();
        }
    }

    /// <inheritdoc/>
    public void ExitPlayerHostMode()
    {
        TitleBar.Visibility = Visibility.Visible;
        TitleBar.IsBackButtonVisible = false;
        if (MainFrame.Content is NovelPage nPage)
        {
            TitleBar.Title = nPage.ViewModel.BookTitle;
            nPage.ExitHostModeState();
        }
    }

    /// <inheritdoc/>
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

    private PointInt32 GetSavedWindowPosition() =>
        new(_settings.NovelWindowPositionLeft, _settings.NovelWindowPositionTop);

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

        if (_settings.IsNovelWindowMaximized)
        {
            (AppWindow.Presenter as OverlappedPresenter)?.Maximize();
        }

        _isFirstActivated = false;
    }

    private void OnAppWindowClosing(AppWindow sender, AppWindowClosingEventArgs e)
    {
        CloseNovel();
    }

    private void OnClosed(object sender, WindowEventArgs e)
    {
        CloseNovel();

        AppWindow.Closing -= OnAppWindowClosing;
        Activated -= OnActivated;
        Closed -= OnClosed;

        _windowService.UnregisterWindow(this);
        SaveCurrentWindowStats();
    }

    private void CloseNovel()
    {
        if (_isNovelClosed)
        {
            return;
        }

        _isNovelClosed = true;
        if (MainFrame.Content is NovelPage nPage)
        {
            nPage.ViewModel.Clean();
        }
    }

    private RectInt32 GetRenderRect(RectInt32 workArea)
    {
        double scaleFactor = this.GetDpiForWindow() / 96d;
        int width = Convert.ToInt32(_settings.NovelWindowWidth * scaleFactor);
        int height = Convert.ToInt32(_settings.NovelWindowHeight * scaleFactor);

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
        _settings.IsNovelWindowMaximized = isMaximized;

        if (!isMaximized)
        {
            _settings.NovelWindowPositionLeft = left;
            _settings.NovelWindowPositionTop = top;

            if (Height >= WindowMinHeight && Width >= WindowMinWidth)
            {
                _settings.NovelWindowHeight = Height;
                _settings.NovelWindowWidth = Width;
            }
        }
    }

    private void OnBackRequested(Microsoft.UI.Xaml.Controls.TitleBar sender, object args)
    {
        if (MainFrame.Content is NovelPage nPage)
        {
            nPage.ViewModel.ExitCurrentWindowMode();
        }
    }
}
