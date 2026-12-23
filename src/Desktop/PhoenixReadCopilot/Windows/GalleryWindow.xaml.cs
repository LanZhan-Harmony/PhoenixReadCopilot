using System.Globalization;
using CommunityToolkit.Mvvm.DependencyInjection;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using PhoenixReadCopilot.Contracts.Services;
using PhoenixReadCopilot.Controls.Components;
using PhoenixReadCopilot.Core.Contracts.Services;
using PhoenixReadCopilot.Core.Models.Settings;
using PhoenixReadCopilot.ViewModels.View;
using Windows.Graphics;
using Windows.Win32;
using Windows.Win32.Foundation;
using WinUIEx;

namespace PhoenixReadCopilot.Windows;

/// <summary>
/// 图片浏览窗口.
/// </summary>
internal sealed partial class GalleryWindow : WindowEx, ITipWindow
{
    private readonly WindowContextMenu _windowContextMenu;
    private readonly IWindowService _windowService;
    private readonly AppSettings _settings;

    private bool _isFirstActivated;

    /// <summary>
    /// 视图模型.
    /// </summary>
    public GalleryWindowViewModel ViewModel { get; }

    public GalleryWindow(Uri image, List<Uri>? list = null)
    {
        _settings = Ioc.Default.GetRequiredService<ISettingsService>().Settings;
        _windowService = Ioc.Default.GetRequiredService<IWindowService>();
        ViewModel = new GalleryWindowViewModel(
            image,
            list ?? [image],
            _windowService,
            Ioc.Default.GetRequiredService<INotificationService>(),
            Ioc.Default.GetRequiredService<IHttpClientFactory>()
        );
        InitializeComponent();
        ExtendsContentIntoTitleBar = true;
        SetTitleBar(TitleBar);
        MinWidth = 500;
        MinHeight = 500;
        InitializeWindowLayout();
        _windowContextMenu = new WindowContextMenu(this);
        _windowService.RegisterWindow(this);
        Activated += OnActivated;
        Closed += OnClosed;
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

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        FactoryBlock.Text = 1.ToString("p00", CultureInfo.InvariantCulture);
        ImageScrollView.ZoomTo(0.8f, null);
        UpdateImageSelection();
    }

    private void OnScrollViewTapped(object sender, TappedRoutedEventArgs e)
    {
        ViewModel.IsMenuHide = !ViewModel.IsMenuHide;
    }

    private void OnToggleMenuClick(object sender, RoutedEventArgs e)
    {
        ViewModel.IsMenuHide = !ViewModel.IsMenuHide;
    }

    private void CheckButtonStatus()
    {
        ZoomOutButton.IsEnabled = ImageScrollView.ZoomFactor > 0.2;
        ZoomInButton.IsEnabled = ImageScrollView.ZoomFactor < 1.5;
    }

    private void OnScrollViewChanged(ScrollView sender, object args)
    {
        FactoryBlock.Text = ImageScrollView.ZoomFactor.ToString(
            "p00",
            CultureInfo.InvariantCulture
        );
        CheckButtonStatus();
    }

    private void OnZoomInButtonClick(object sender, RoutedEventArgs e) =>
        ImageScrollView.ZoomTo(ImageScrollView.ZoomFactor + 0.1f, null);

    private void OnZoomOutButtonClick(object sender, RoutedEventArgs e) =>
        ImageScrollView.ZoomTo(ImageScrollView.ZoomFactor - 0.1f, null);

    private void OnSettingToBackgroundClickAsync(object sender, RoutedEventArgs e) =>
        _ = ViewModel.SetWallPaperOrLockScreenAsync(true);

    private void OnSettingToLockScreenClickAsync(object sender, RoutedEventArgs e) =>
        _ = ViewModel.SetWallPaperOrLockScreenAsync(false);

    private void OnImageButtonClick(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: Uri image })
        {
            ViewModel.ChangeImage(image);
            UpdateImageSelection();
        }
    }

    private void ImageRepeater_ElementPrepared(
        ItemsRepeater sender,
        ItemsRepeaterElementPreparedEventArgs args
    )
    {
        if (args.Element is FrameworkElement element)
        {
            RevealFocusPanel.SetAttachToPanel(element, ImageRevealFocusPanel);
            if (element is SelectableButton button)
            {
                button.IsSelected = Equals(button.DataContext, ViewModel.SelectedImage);
            }
        }
    }

    private void ImageRepeater_ElementClearing(
        ItemsRepeater sender,
        ItemsRepeaterElementClearingEventArgs args
    )
    {
        if (args.Element is FrameworkElement element)
        {
            RevealFocusPanel.SetAttachToPanel(element, null);
        }
    }

    private void UpdateImageSelection()
    {
        SelectableButton.SyncRepeaterSelection(ImageRepeater, ViewModel.Images.Count, data =>
            Equals(data, ViewModel.SelectedImage)
        );
    }

    private PointInt32 GetSavedWindowPosition()
    {
        int left = _settings.GalleryWindowPositionLeft;
        int top = _settings.GalleryWindowPositionTop;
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
        if (_isFirstActivated)
        {
            return;
        }

        PointInt32 lastPoint = GetSavedWindowPosition();
        DisplayArea displayArea = DisplayArea.GetFromPoint(lastPoint, DisplayAreaFallback.Primary)
            ?? DisplayArea.Primary;

        RectInt32 rect = GetRenderRect(displayArea.WorkArea);
        AppWindow.MoveAndResize(rect);

        bool isMaximized = _settings.IsGalleryWindowMaximized;
        if (isMaximized)
        {
            (AppWindow.Presenter as OverlappedPresenter)?.Maximize();
        }

        _isFirstActivated = true;
    }

    private void OnClosed(object sender, WindowEventArgs args)
    {
        _windowService.UnregisterWindow(this);
        SaveCurrentWindowStats();
    }

    private RectInt32 GetRenderRect(RectInt32 workArea)
    {
        double scaleFactor = this.GetDpiForWindow() / 96d;
        double previousWidth = _settings.GalleryWindowWidth;
        double previousHeight = _settings.GalleryWindowHeight;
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
        _settings.IsGalleryWindowMaximized = isMaximized;

        if (!isMaximized)
        {
            _settings.GalleryWindowPositionLeft = left;
            _settings.GalleryWindowPositionTop = top;
            _settings.GalleryWindowHeight = Height < 500 ? 500d : Height;
            _settings.GalleryWindowWidth = Width;
        }
    }
}
