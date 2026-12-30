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
/// 小说阅读页面.
/// </summary>
internal sealed partial class NovelPage : Page, IHostableOverlayPage
{
    public NovelPageViewModel ViewModel { get; } =
        Ioc.Default.GetRequiredService<NovelPageViewModel>();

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

    public NovelPage()
    {
        InitializeComponent();
        ViewModel.PropertyChanged += OnViewModelPropertyChanged;
    }

    /// <summary>
    /// 进入独占窗口模式展示态（全屏/全窗口/小窗均隐藏页面内顶栏与右栏，仅保留右上角退出按钮与底栏章名/翻页按钮）.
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
        if (e.PropertyName == nameof(NovelPageViewModel.BookTitle))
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

        if (e.Parameter is NovelNavigationArgs args)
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
        Focus(FocusState.Programmatic);
    }

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        ViewModel.PropertyChanged -= OnViewModelPropertyChanged;
        ViewModel.Clean();
    }

    private void OnPageKeyDown(object sender, KeyRoutedEventArgs e)
    {
        object? focused = FocusManager.GetFocusedElement(XamlRoot);
        if (focused is TextBox or NumberBox or ComboBox)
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
            case VirtualKey.PageUp:
            case VirtualKey.Up
                when ViewModel.SettingsVm.ActiveSettings.Mode == NovelReaderMode.Paged:
                ViewModel.PreviousActionCommand.Execute(null);
                e.Handled = true;
                break;
            case VirtualKey.Right:
            case VirtualKey.PageDown:
            case VirtualKey.Down
                when ViewModel.SettingsVm.ActiveSettings.Mode == NovelReaderMode.Paged:
            case VirtualKey.Space
                when ViewModel.SettingsVm.ActiveSettings.Mode == NovelReaderMode.Paged:
                ViewModel.NextActionCommand.Execute(null);
                e.Handled = true;
                break;
        }
    }
}
