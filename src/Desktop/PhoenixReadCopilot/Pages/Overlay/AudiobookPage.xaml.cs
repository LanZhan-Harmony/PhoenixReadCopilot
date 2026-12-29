using CommunityToolkit.Mvvm.DependencyInjection;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Navigation;
using PhoenixReadCopilot.Core.Enums;
using PhoenixReadCopilot.Core.Models.Reading;
using PhoenixReadCopilot.ViewModels.View;
using Windows.System;

namespace PhoenixReadCopilot.Pages.Overlay;

/// <summary>
/// 有声听书播放页面（无顶栏舞台 + 贯穿整宽底部播控甲板 + 可收起右栏）.
/// </summary>
internal sealed partial class AudiobookPage : Page
{
    private UIElement? _keyRoot;

    public AudiobookPageViewModel ViewModel { get; } =
        Ioc.Default.GetRequiredService<AudiobookPageViewModel>();

    public AudiobookPage()
    {
        InitializeComponent();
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

    protected override void OnNavigatedTo(NavigationEventArgs e)
    {
        if (Frame.Tag is "AudiobookWindow")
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
        if (XamlRoot?.Content is UIElement root && !ReferenceEquals(_keyRoot, root))
        {
            _keyRoot = root;
            _keyRoot.PreviewKeyDown += OnWindowPreviewKeyDown;
        }
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        if (_keyRoot is not null)
        {
            _keyRoot.PreviewKeyDown -= OnWindowPreviewKeyDown;
            _keyRoot = null;
        }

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
