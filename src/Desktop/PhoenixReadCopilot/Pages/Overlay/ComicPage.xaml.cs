using System.ComponentModel;
using CommunityToolkit.Mvvm.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Navigation;
using PhoenixReadCopilot.Core.Enums;
using PhoenixReadCopilot.Core.Models.Reading;
using PhoenixReadCopilot.ViewModels.View;
using PhoenixReadCopilot.Windows;
using Windows.System;

namespace PhoenixReadCopilot.Pages.Overlay;

/// <summary>
/// 漫画阅读页面.
/// </summary>
internal sealed partial class ComicPage : Page, IHostableOverlayPage
{
    private UIElement? _hostRoot;

    public ComicPageViewModel ViewModel { get; } =
        Ioc.Default.GetRequiredService<ComicPageViewModel>();

    /// <inheritdoc/>
    public string HostTitle => ViewModel.ComicTitle;

    /// <inheritdoc/>
    public event EventHandler? HostTitleChanged;

    /// <inheritdoc/>
    public bool IsSeparateWindow
    {
        get => ViewModel.IsSeparateWindow;
        set => ViewModel.IsSeparateWindow = value;
    }

    public ComicPage()
    {
        InitializeComponent();
        ViewModel.PropertyChanged += OnViewModelPropertyChanged;
    }

    /// <summary>
    /// 进入独占窗口模式展示态（全屏/全窗口/小窗均隐藏页面内顶栏与右栏，仅保留右上角退出按钮与底部胶囊）.
    /// </summary>
    public void EnterHostModeState(PlayerDisplayMode mode) =>
        VisualStateManager.GoToState(this, "HostModeState", false);

    /// <summary>
    /// 退出独占窗口模式展示态.
    /// </summary>
    public void ExitHostModeState() => VisualStateManager.GoToState(this, "DefaultState", false);

    /// <inheritdoc/>
    public void ExitCurrentWindowMode() => ViewModel.ExitCurrentWindowMode();

    /// <inheritdoc/>
    public void CleanOnHostClose() => ViewModel.Clean();

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ComicPageViewModel.ComicTitle))
        {
            HostTitleChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    private void OnExitHostModeButtonClick(object sender, RoutedEventArgs e) =>
        ViewModel.ExitCurrentWindowMode();

    protected override void OnNavigatedTo(NavigationEventArgs e)
    {
        if (Frame.Tag is "StandaloneWindow")
        {
            ViewModel.IsSeparateWindow = true;
        }

        if (e.Parameter is ComicNavigationArgs args)
        {
            _ = ViewModel.InitializePageAsync(args);
        }
    }

    protected override void OnNavigatingFrom(NavigatingCancelEventArgs e)
    {
        DetachHostKeyboardHook();
        ViewModel.Clean();
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        ViewModel.PropertyChanged -= OnViewModelPropertyChanged;
        ViewModel.PropertyChanged += OnViewModelPropertyChanged;
        AttachHostKeyboardHook();
        Focus(FocusState.Programmatic);
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        ViewModel.PropertyChanged -= OnViewModelPropertyChanged;
        DetachHostKeyboardHook();
        ViewModel.Clean();
    }

    private void AttachHostKeyboardHook()
    {
        DetachHostKeyboardHook();
        if (XamlRoot?.Content is UIElement root)
        {
            _hostRoot = root;
            _hostRoot.PreviewKeyDown += OnHostPreviewKeyDown;
        }
    }

    private void DetachHostKeyboardHook()
    {
        _hostRoot?.PreviewKeyDown -= OnHostPreviewKeyDown;
        _hostRoot = null;
    }

    private void OnHostPreviewKeyDown(object sender, KeyRoutedEventArgs e)
    {
        object? focused = FocusManager.GetFocusedElement(XamlRoot);
        if (focused is TextBox or NumberBox or ComboBox or Slider or AutoSuggestBox)
        {
            return;
        }

        switch (e.Key)
        {
            case VirtualKey.Escape when ViewModel.IsAnySpecialWindowMode:
                ViewModel.ExitCurrentWindowMode();
                e.Handled = true;
                break;
            case VirtualKey.F11:
                ViewModel.ToggleFullScreenCommand.Execute(null);
                e.Handled = true;
                break;
            case VirtualKey.Left:
                ViewModel.PreviousChapterCommand.Execute(null);
                e.Handled = true;
                break;
            case VirtualKey.Right:
                ViewModel.NextChapterCommand.Execute(null);
                e.Handled = true;
                break;
            case VirtualKey.Up:
                ReaderBody.ScrollByViewport(-0.35);
                e.Handled = true;
                break;
            case VirtualKey.Down:
                ReaderBody.ScrollByViewport(0.35);
                e.Handled = true;
                break;
            case VirtualKey.PageUp:
                ReaderBody.ScrollByViewport(-0.85);
                e.Handled = true;
                break;
            case VirtualKey.PageDown:
            case VirtualKey.Space:
                ReaderBody.ScrollByViewport(0.85);
                e.Handled = true;
                break;
        }
    }
}
