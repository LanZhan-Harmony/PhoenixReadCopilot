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
/// 有声听书播放页面（无顶栏舞台 + 贯穿整宽底部播控甲板 + 可收起右栏）.
/// </summary>
internal sealed partial class AudiobookPage : Page, IHostableOverlayPage
{
    private UIElement? _keyRoot;

    public AudiobookPageViewModel ViewModel { get; } =
        Ioc.Default.GetRequiredService<AudiobookPageViewModel>();

    /// <inheritdoc/>
    public string HostTitle => ViewModel.BookTitle;

    /// <inheritdoc/>
    public event EventHandler? HostTitleChanged;

    /// <inheritdoc/>
    public bool IsSeparateWindow
    {
        get => ViewModel.IsSeparateWindow;
        set => ViewModel.IsSeparateWindow = value;
    }

    public AudiobookPage()
    {
        InitializeComponent();
        ViewModel.PropertyChanged += OnViewModelPropertyChanged;
    }

    public void EnterHostModeState(PlayerDisplayMode mode)
    {
        VisualStateManager.GoToState(this, "HostModeState", false);
        bool isCompact = mode == PlayerDisplayMode.CompactOverlay;
        Stage.SetCompactLayout(isCompact);
        TransportBar.SetCompactLayout(isCompact);
    }

    public void ExitHostModeState()
    {
        VisualStateManager.GoToState(this, "DefaultState", false);
        Stage.SetCompactLayout(false);
        TransportBar.SetCompactLayout(false);
    }

    /// <inheritdoc/>
    public void ExitCurrentWindowMode() => ViewModel.ExitCurrentWindowMode();

    /// <inheritdoc/>
    public void CleanOnHostClose() => ViewModel.Clean();

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(AudiobookPageViewModel.BookTitle))
        {
            HostTitleChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    protected override void OnNavigatedTo(NavigationEventArgs e)
    {
        if (Frame.Tag is "StandaloneWindow")
        {
            ViewModel.IsSeparateWindow = true;
        }

        if (e.Parameter is AudiobookNavigationArgs args)
        {
            _ = ViewModel.InitializePageAsync(args);
        }
    }

    protected override void OnNavigatingFrom(NavigatingCancelEventArgs e)
    {
        ViewModel.Clean();
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        ViewModel.PropertyChanged -= OnViewModelPropertyChanged;
        ViewModel.PropertyChanged += OnViewModelPropertyChanged;
        if (XamlRoot?.Content is UIElement root && !ReferenceEquals(_keyRoot, root))
        {
            _keyRoot = root;
            _keyRoot.PreviewKeyDown += OnWindowPreviewKeyDown;
        }
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        ViewModel.PropertyChanged -= OnViewModelPropertyChanged;
        _keyRoot?.PreviewKeyDown -= OnWindowPreviewKeyDown;
        _keyRoot = null;

        ViewModel.Clean();
    }

    private void OnWindowPreviewKeyDown(object sender, KeyRoutedEventArgs e)
    {
        object? focused = FocusManager.GetFocusedElement(XamlRoot);
        if (focused is TextBox or NumberBox or ComboBox or AutoSuggestBox or Slider)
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
            case VirtualKey.Space:
                ViewModel.TogglePlayPauseCommand.Execute(null);
                e.Handled = true;
                break;
            case VirtualKey.Left:
                ViewModel.SeekBack15Command.Execute(null);
                e.Handled = true;
                break;
            case VirtualKey.Right:
                ViewModel.SeekForward15Command.Execute(null);
                e.Handled = true;
                break;
        }
    }
}
