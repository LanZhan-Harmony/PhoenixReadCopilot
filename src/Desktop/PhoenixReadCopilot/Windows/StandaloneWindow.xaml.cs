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
/// 独立内容窗口类型（用于区分各自记忆的窗口尺寸、位置与最小宽高）.
/// </summary>
internal enum StandaloneWindowKind
{
    Novel,
    Comic,
    Audiobook,
    Article,
}

/// <summary>
/// 统一独立浮层内容窗口（承载 NovelPage / ComicPage / AudiobookPage / ArticlePage）.
/// </summary>
internal sealed partial class StandaloneWindow : WindowEx, IPlayerHostWindow, ITipWindow
{
    private readonly WindowContextMenu _windowContextMenu;
    private readonly IWindowService _windowService;
    private readonly ISettingsService _settingsService;
    private readonly StandaloneWindowKind _kind;
    private readonly WindowLayoutProfile _profile;

    private bool _isFirstActivated = true;
    private bool _isContentClosed;
    private bool _isStatsSaved;
    private IHostableOverlayPage? _hostPage;

    public StandaloneWindow(StandaloneWindowKind kind)
    {
        _kind = kind;
        _settingsService = Ioc.Default.GetRequiredService<ISettingsService>();
        _windowService = Ioc.Default.GetRequiredService<IWindowService>();
        _profile = GetLayoutProfile(kind);

        InitializeComponent();
        ExtendsContentIntoTitleBar = true;
        SetTitleBar(TitleBar);
        AppWindow.SetIcon("Assets/Logo/Icon.ico");
        AppWindow.TitleBar.PreferredHeightOption = TitleBarHeightOption.Standard;
        MinWidth = _profile.MinWidth;
        MinHeight = _profile.MinHeight;
        InitializeWindowLayout();
        _windowContextMenu = new WindowContextMenu(this);
        AppWindow.Closing += OnAppWindowClosing;
        _windowService.RegisterWindow(this);
        Activated += OnActivated;
        Closed += OnClosed;
    }

    /// <summary>
    /// 在独立窗口中打开小说阅读页.
    /// </summary>
    public static void OpenNovel(NovelNavigationArgs args) =>
        new StandaloneWindow(StandaloneWindowKind.Novel).Open(typeof(NovelPage), args, args.Title);

    /// <summary>
    /// 在独立窗口中打开漫画阅读页.
    /// </summary>
    public static void OpenComic(ComicNavigationArgs args) =>
        new StandaloneWindow(StandaloneWindowKind.Comic).Open(typeof(ComicPage), args, args.Title);

    /// <summary>
    /// 在独立窗口中打开有声听书页.
    /// </summary>
    public static void OpenAudiobook(AudiobookNavigationArgs args) =>
        new StandaloneWindow(StandaloneWindowKind.Audiobook).Open(
            typeof(AudiobookPage),
            args,
            args.Title
        );

    /// <summary>
    /// 在独立窗口中打开图文详情页.
    /// </summary>
    public static void OpenArticle(ArticleNavigationArgs args) =>
        new StandaloneWindow(StandaloneWindowKind.Article).Open(
            typeof(ArticlePage),
            args,
            args.Title
        );

    /// <summary>
    /// 导航并激活当前独立窗口.
    /// </summary>
    public void Open(Type pageType, object parameter, string? initialTitle = null)
    {
        _windowService.ActiveWindow = this;
        UpdateWindowTitle(initialTitle);
        Activate();
        MainFrame.Navigate(pageType, parameter);
        AttachHostPage();
    }

    /// <inheritdoc/>
    public void EnterPlayerHostMode(PlayerDisplayMode mode)
    {
        // 仅全屏隐藏系统标题栏；全窗口/小窗保留系统标题栏以便拖动并显示返回按钮
        TitleBar.Visibility =
            mode == PlayerDisplayMode.FullScreen ? Visibility.Collapsed : Visibility.Visible;
        TitleBar.IsBackButtonVisible =
            mode is PlayerDisplayMode.FullWindow or PlayerDisplayMode.CompactOverlay;
        TitleBar.IsBackButtonEnabled =
            mode is PlayerDisplayMode.FullWindow or PlayerDisplayMode.CompactOverlay;
        if (_hostPage is not null)
        {
            UpdateWindowTitle(_hostPage.HostTitle);
            _hostPage.EnterHostModeState(mode);
        }
    }

    /// <inheritdoc/>
    public void ExitPlayerHostMode()
    {
        TitleBar.Visibility = Visibility.Visible;
        TitleBar.IsBackButtonVisible = false;
        TitleBar.IsBackButtonEnabled = false;
        if (_hostPage is not null)
        {
            UpdateWindowTitle(_hostPage.HostTitle);
            _hostPage.ExitHostModeState();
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

    private AppSettings Settings => _settingsService.Settings;

    private void AttachHostPage()
    {
        DetachHostPage();
        if (MainFrame.Content is IHostableOverlayPage hostPage)
        {
            _hostPage = hostPage;
            _hostPage.IsSeparateWindow = true;
            _hostPage.HostTitleChanged += OnHostTitleChanged;
            if (!string.IsNullOrWhiteSpace(_hostPage.HostTitle))
            {
                UpdateWindowTitle(_hostPage.HostTitle);
            }
        }
    }

    private void DetachHostPage()
    {
        if (_hostPage is not null)
        {
            _hostPage.HostTitleChanged -= OnHostTitleChanged;
            _hostPage = null;
        }
    }

    private void OnHostTitleChanged(object? sender, EventArgs e)
    {
        if (_hostPage is not null)
        {
            UpdateWindowTitle(_hostPage.HostTitle);
        }
    }

    private void UpdateWindowTitle(string? title)
    {
        string resolved = !string.IsNullOrWhiteSpace(title) ? title : Strings.Resources.AppName;
        TitleBar.Title = resolved;
        Title = resolved;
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

        if (GetSavedMaximized())
        {
            (AppWindow.Presenter as OverlappedPresenter)?.Maximize();
        }

        _isFirstActivated = false;
    }

    private void OnAppWindowClosing(AppWindow sender, AppWindowClosingEventArgs e)
    {
        CloseContent();
        SaveCurrentWindowStats();
    }

    private void OnClosed(object sender, WindowEventArgs e)
    {
        CloseContent();
        SaveCurrentWindowStats();
        DetachHostPage();

        AppWindow.Closing -= OnAppWindowClosing;
        Activated -= OnActivated;
        Closed -= OnClosed;

        _windowService.UnregisterWindow(this);
    }

    private void CloseContent()
    {
        if (_isContentClosed)
        {
            return;
        }

        _isContentClosed = true;
        _hostPage?.CleanOnHostClose();
    }

    private RectInt32 GetRenderRect(RectInt32 workArea)
    {
        double scaleFactor = this.GetDpiForWindow() / 96d;
        (double savedWidth, double savedHeight) = GetSavedWindowSize();
        int width = Convert.ToInt32(savedWidth * scaleFactor);
        int height = Convert.ToInt32(savedHeight * scaleFactor);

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
        if (_isStatsSaved)
        {
            return;
        }

        _isStatsSaved = true;
        int left = AppWindow.Position.X;
        int top = AppWindow.Position.Y;
        BOOL isMaximized = PInvoke.IsZoomed(new HWND(this.GetWindowHandle()));
        SetSavedMaximized(isMaximized);

        if (!isMaximized)
        {
            double saveWidth =
                Height >= _profile.MinHeight && Width >= _profile.MinWidth
                    ? Width
                    : GetSavedWindowSize().Width;
            double saveHeight =
                Height >= _profile.MinHeight && Width >= _profile.MinWidth
                    ? Height
                    : GetSavedWindowSize().Height;
            SaveWindowBounds(left, top, saveWidth, saveHeight);
        }

        _ = _settingsService.SaveToDiskAsync();
    }

    private void OnBackRequested(Microsoft.UI.Xaml.Controls.TitleBar sender, object args) =>
        _hostPage?.ExitCurrentWindowMode();

    private PointInt32 GetSavedWindowPosition() =>
        _kind switch
        {
            StandaloneWindowKind.Novel => new(
                Settings.NovelWindowPositionLeft,
                Settings.NovelWindowPositionTop
            ),
            StandaloneWindowKind.Comic => new(
                Settings.ComicWindowPositionLeft,
                Settings.ComicWindowPositionTop
            ),
            StandaloneWindowKind.Audiobook => new(
                Settings.AudiobookWindowPositionLeft,
                Settings.AudiobookWindowPositionTop
            ),
            StandaloneWindowKind.Article => new(
                Settings.ArticleWindowPositionLeft,
                Settings.ArticleWindowPositionTop
            ),
            _ => new(0, 0),
        };

    private (double Width, double Height) GetSavedWindowSize() =>
        _kind switch
        {
            StandaloneWindowKind.Novel => (
                Settings.NovelWindowWidth > _profile.MinWidth ? Settings.NovelWindowWidth : 1180,
                Settings.NovelWindowHeight > _profile.MinHeight ? Settings.NovelWindowHeight : 760
            ),
            StandaloneWindowKind.Comic => (
                Settings.ComicWindowWidth > _profile.MinWidth ? Settings.ComicWindowWidth : 1180,
                Settings.ComicWindowHeight > _profile.MinHeight ? Settings.ComicWindowHeight : 800
            ),
            StandaloneWindowKind.Audiobook => (
                Settings.AudiobookWindowWidth > _profile.MinWidth
                    ? Settings.AudiobookWindowWidth
                    : 1120,
                Settings.AudiobookWindowHeight > _profile.MinHeight
                    ? Settings.AudiobookWindowHeight
                    : 740
            ),
            StandaloneWindowKind.Article => (
                Settings.ArticleWindowWidth > _profile.MinWidth
                    ? Settings.ArticleWindowWidth
                    : 1120,
                Settings.ArticleWindowHeight > _profile.MinHeight
                    ? Settings.ArticleWindowHeight
                    : 760
            ),
            _ => (1120, 740),
        };

    private bool GetSavedMaximized() =>
        _kind switch
        {
            StandaloneWindowKind.Novel => Settings.IsNovelWindowMaximized,
            StandaloneWindowKind.Comic => Settings.IsComicWindowMaximized,
            StandaloneWindowKind.Audiobook => Settings.IsAudiobookWindowMaximized,
            StandaloneWindowKind.Article => Settings.IsArticleWindowMaximized,
            _ => false,
        };

    private void SetSavedMaximized(bool isMaximized)
    {
        switch (_kind)
        {
            case StandaloneWindowKind.Novel:
                Settings.IsNovelWindowMaximized = isMaximized;
                break;
            case StandaloneWindowKind.Comic:
                Settings.IsComicWindowMaximized = isMaximized;
                break;
            case StandaloneWindowKind.Audiobook:
                Settings.IsAudiobookWindowMaximized = isMaximized;
                break;
            case StandaloneWindowKind.Article:
                Settings.IsArticleWindowMaximized = isMaximized;
                break;
        }
    }

    private void SaveWindowBounds(int left, int top, double width, double height)
    {
        switch (_kind)
        {
            case StandaloneWindowKind.Novel:
                Settings.NovelWindowPositionLeft = left;
                Settings.NovelWindowPositionTop = top;
                Settings.NovelWindowWidth = width;
                Settings.NovelWindowHeight = height;
                break;
            case StandaloneWindowKind.Comic:
                Settings.ComicWindowPositionLeft = left;
                Settings.ComicWindowPositionTop = top;
                Settings.ComicWindowWidth = width;
                Settings.ComicWindowHeight = height;
                break;
            case StandaloneWindowKind.Audiobook:
                Settings.AudiobookWindowPositionLeft = left;
                Settings.AudiobookWindowPositionTop = top;
                Settings.AudiobookWindowWidth = width;
                Settings.AudiobookWindowHeight = height;
                break;
            case StandaloneWindowKind.Article:
                Settings.ArticleWindowPositionLeft = left;
                Settings.ArticleWindowPositionTop = top;
                Settings.ArticleWindowWidth = width;
                Settings.ArticleWindowHeight = height;
                break;
        }
    }

    private static WindowLayoutProfile GetLayoutProfile(StandaloneWindowKind kind) =>
        kind switch
        {
            StandaloneWindowKind.Audiobook => new(480, 400),
            _ => new(640, 480),
        };

    private readonly record struct WindowLayoutProfile(int MinWidth, int MinHeight);
}
