using System.ComponentModel;
using CommunityToolkit.Mvvm.DependencyInjection;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media.Imaging;
using PhoenixReadCopilot.Contracts.Services;
using PhoenixReadCopilot.Controls.Components;
using PhoenixReadCopilot.Core.Contracts.Services;
using PhoenixReadCopilot.ViewModels.View;
using WinUIEx;

namespace PhoenixReadCopilot.Windows;

/// <summary>
/// 初始窗口.
/// </summary>
internal sealed partial class LoginWindow : WindowEx
{
    private readonly WindowContextMenu _windowContextMenu;
    private readonly IWindowService _windowService =
        Ioc.Default.GetRequiredService<IWindowService>();
    private readonly IAuthenticationService _authService =
        Ioc.Default.GetRequiredService<IAuthenticationService>();

    public LoginWindowViewModel ViewModel { get; } =
        Ioc.Default.GetRequiredService<LoginWindowViewModel>();

    public LoginWindow()
    {
        InitializeComponent();
        ExtendsContentIntoTitleBar = true;
        SetTitleBar(TitleBar);
        AppWindow.SetIcon("Assets/Logo/Icon.ico");
        IsMaximizable = false;
        IsMinimizable = false;
        IsResizable = false;

        AppWindow.SetPresenter(AppWindowPresenterKind.CompactOverlay);

        // 必须在 AppWindow.SetPresenter 之后设置窗口大小，否则会被重置
        Width = 720;
        Height = 460;
        this.CenterOnScreen();
        _windowContextMenu = new WindowContextMenu(this);
        _windowService.RegisterWindow(this);

        ViewModel.PropertyChanged += OnViewModelPropertyChanged;
        _ = ViewModel.InitializeAsync();
        Closed += OnClosed;
        ViewModel.RequestClose += OnRequestClose;
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(LoginWindowViewModel.QrCodeImageBytes))
        {
            _ = RenderQrCodeAsync(ViewModel.QrCodeImageBytes);
        }
    }

    private async Task RenderQrCodeAsync(byte[]? imageData)
    {
        try
        {
            if (imageData is not { Length: > 0 })
            {
                QRCodeImage.Source = null;
                return;
            }

            using MemoryStream stream = new(imageData);
            BitmapImage bitmap = new();
            await bitmap.SetSourceAsync(stream.AsRandomAccessStream());
            QRCodeImage.Source = bitmap;
        }
        finally
        {
            ViewModel.IsQRCodeLoading = false;
        }
    }

    private async void OnRefreshQRButtonClick(object sender, RoutedEventArgs e)
    {
        await ViewModel.ReloadQRCodeAsync();
    }

    private void OnRequestClose(object? sender, EventArgs e)
    {
        Close();
    }

    private void OnClosed(object sender, WindowEventArgs args)
    {
        ViewModel.PropertyChanged -= OnViewModelPropertyChanged;
        ViewModel.RequestClose -= OnRequestClose;
        _windowService.UnregisterWindow(this);
        Closed -= OnClosed;

        bool isAuthenticated = false;
        try
        {
            isAuthenticated = _authService.IsAuthenticated;
        }
        catch
        {
            // Ignore
        }

        if (!isAuthenticated)
        {
            ViewModel.Exit(false);
        }
    }
}
