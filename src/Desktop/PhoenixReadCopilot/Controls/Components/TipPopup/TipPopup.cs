using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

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
    }
}
