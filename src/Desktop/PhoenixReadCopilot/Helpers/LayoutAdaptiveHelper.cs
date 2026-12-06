using Microsoft.UI.Xaml;
using PhoenixReadCopilot.ViewModels;

namespace PhoenixReadCopilot.Helpers;

/// <summary>
/// 页面容器宽度自适应追踪附加属性（驱动侧栏在窄窗时临时隐藏、宽窗时自动恢复）.
/// </summary>
internal static class LayoutAdaptiveHelper
{
    public static LayoutPageViewModelBase? GetViewModel(DependencyObject obj) =>
        (LayoutPageViewModelBase?)obj.GetValue(ViewModelProperty);

    public static void SetViewModel(DependencyObject obj, LayoutPageViewModelBase? value) =>
        obj.SetValue(ViewModelProperty, value);

    public static readonly DependencyProperty ViewModelProperty =
        DependencyProperty.RegisterAttached(
            "ViewModel",
            typeof(LayoutPageViewModelBase),
            typeof(LayoutAdaptiveHelper),
            new PropertyMetadata(null, OnViewModelChanged)
        );

    private static void OnViewModelChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not FrameworkElement element)
        {
            return;
        }

        element.Loaded -= OnElementLoaded;
        element.Unloaded -= OnElementUnloaded;
        element.SizeChanged -= OnElementSizeChanged;

        if (e.NewValue is LayoutPageViewModelBase vm)
        {
            element.Loaded += OnElementLoaded;
            element.Unloaded += OnElementUnloaded;
            element.SizeChanged += OnElementSizeChanged;

            if (element.ActualWidth > 0)
            {
                vm.UpdateAvailableWidth(element.ActualWidth);
            }
        }
    }

    private static void OnElementLoaded(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement element)
        {
            return;
        }

        element.SizeChanged -= OnElementSizeChanged;
        element.SizeChanged += OnElementSizeChanged;

        if (element.ActualWidth > 0 && GetViewModel(element) is { } vm)
        {
            vm.UpdateAvailableWidth(element.ActualWidth);
        }
    }

    private static void OnElementUnloaded(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement element)
        {
            element.SizeChanged -= OnElementSizeChanged;
        }
    }

    private static void OnElementSizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (sender is FrameworkElement element && GetViewModel(element) is { } vm)
        {
            vm.UpdateAvailableWidth(e.NewSize.Width);
        }
    }
}
