using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Windows.Foundation;

namespace PhoenixReadCopilot.Controls.Components;

/// <summary>
/// 消息提醒.
/// </summary>
[TemplatePart(Name = PopupContainerPartName, Type = typeof(StatusTip))]
internal sealed partial class TipPopup : Control
{
    private const string PopupContainerPartName = "PART_PopupContainer";

    private StatusTip? _popupContainer;
    private InfoType _pendingStatus = InfoType.Information;

    /// <summary>
    /// 显示文本.
    /// </summary>
    public string Text
    {
        get => (string)GetValue(TextProperty);
        set => SetValue(TextProperty, value);
    }

    public static readonly DependencyProperty TextProperty = DependencyProperty.Register(
        nameof(Text),
        typeof(string),
        typeof(TipPopup),
        new PropertyMetadata(string.Empty)
    );

    public TipPopup()
    {
        DefaultStyleKey = typeof(TipPopup);
    }

    protected override void OnApplyTemplate()
    {
        base.OnApplyTemplate();
        _popupContainer = GetTemplateChild(PopupContainerPartName) as StatusTip;
        _popupContainer?.Status = _pendingStatus;
    }

    /// <summary>
    /// 显示内容.
    /// </summary>
    /// <param name="type">信息级别.</param>
    /// <returns><see cref="Task"/>.</returns>
    public async Task ShowAsync(InfoType type = InfoType.Information)
    {
        _pendingStatus = type;
        _popupContainer?.Status = type;
        Visibility = Visibility.Visible;
        await Task.Delay(TimeSpan.FromSeconds(3.5));
        Visibility = Visibility.Collapsed;
        await Task.Delay(TimeSpan.FromMilliseconds(550));
    }

    /// <summary>
    /// 使用独立弹出层（Popup）显示通知，避免被原生子窗口（如 MPV wid 模式）遮挡.
    /// </summary>
    public static async Task ShowInPopupAsync(
        FrameworkElement anchor,
        string text,
        InfoType type = InfoType.Information
    )
    {
        if (anchor.XamlRoot is null)
        {
            return;
        }

        const double showAnimationHeadroom = 56;
        TipPopup tip = new()
        {
            Text = text,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Bottom,
            IsHitTestVisible = false,
            Visibility = Visibility.Collapsed,
        };

        Grid wrapper = new()
        {
            IsHitTestVisible = false,
            Padding = new Thickness(0, showAnimationHeadroom, 0, 0),
            RequestedTheme = anchor.ActualTheme,
            Children = { tip },
        };

        Popup popup = new()
        {
            XamlRoot = anchor.XamlRoot,
            ShouldConstrainToRootBounds = false,
            IsLightDismissEnabled = false,
            IsHitTestVisible = false,
            RequestedTheme = anchor.ActualTheme,
            Child = wrapper,
        };

        void UpdatePosition()
        {
            double width = wrapper.ActualWidth;
            double height = wrapper.ActualHeight;
            if (width <= 0 || height <= 0)
            {
                return;
            }

            if (tip.Visibility == Visibility.Visible)
            {
                if (width > wrapper.MinWidth)
                {
                    wrapper.MinWidth = width;
                }

                if (height > wrapper.MinHeight)
                {
                    wrapper.MinHeight = height;
                }
            }

            double finalWidth = Math.Max(width, wrapper.MinWidth);
            double finalHeight = Math.Max(height, wrapper.MinHeight);
            Point origin = anchor
                .TransformToVisual(anchor.XamlRoot.Content)
                .TransformPoint(new Point(0, 0));
            popup.HorizontalOffset = origin.X + Math.Max(0, (anchor.ActualWidth - finalWidth) / 2);
            popup.VerticalOffset = origin.Y + Math.Max(0, anchor.ActualHeight - finalHeight);
        }

        wrapper.SizeChanged += OnSizeChanged;
        anchor.SizeChanged += OnSizeChanged;
        anchor.ActualThemeChanged += OnActualThemeChanged;
        popup.IsOpen = true;

        try
        {
            UpdatePosition();
            await tip.ShowAsync(type);
        }
        finally
        {
            wrapper.SizeChanged -= OnSizeChanged;
            anchor.SizeChanged -= OnSizeChanged;
            anchor.ActualThemeChanged -= OnActualThemeChanged;
            popup.IsOpen = false;
            popup.Child = null;
        }

        void OnSizeChanged(object sender, SizeChangedEventArgs e) => UpdatePosition();

        void OnActualThemeChanged(FrameworkElement sender, object args)
        {
            popup.RequestedTheme = sender.ActualTheme;
            wrapper.RequestedTheme = sender.ActualTheme;
        }
    }
}
