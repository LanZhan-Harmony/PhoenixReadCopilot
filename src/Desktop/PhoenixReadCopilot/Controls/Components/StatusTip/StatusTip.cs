using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using FluentSymbolIcon = FluentIcons.WinUI.SymbolIcon;

namespace PhoenixReadCopilot.Controls.Components;

/// <summary>
/// 状态提示.
/// </summary>
[TemplatePart(Name = InformationIconPartName, Type = typeof(FluentSymbolIcon))]
[TemplatePart(Name = WarningIconPartName, Type = typeof(FluentSymbolIcon))]
[TemplatePart(Name = SuccessIconPartName, Type = typeof(FluentSymbolIcon))]
[TemplatePart(Name = ErrorIconPartName, Type = typeof(FluentSymbolIcon))]
[TemplatePart(Name = LoadingRingPartName, Type = typeof(ProgressRing))]
internal sealed partial class StatusTip : Control
{
    private const string InformationIconPartName = "PART_InformationIcon";
    private const string WarningIconPartName = "PART_WarningIcon";
    private const string SuccessIconPartName = "PART_SuccessIcon";
    private const string ErrorIconPartName = "PART_ErrorIcon";
    private const string LoadingRingPartName = "PART_LoadingRing";

    private FluentSymbolIcon? _informationIcon;
    private FluentSymbolIcon? _warningIcon;
    private FluentSymbolIcon? _successIcon;
    private FluentSymbolIcon? _errorIcon;
    private ProgressRing? _loadingRing;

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
        typeof(StatusTip),
        new PropertyMetadata(string.Empty)
    );

    /// <summary>
    /// 当前状态.
    /// </summary>
    public InfoType Status
    {
        get => (InfoType)GetValue(StatusProperty);
        set => SetValue(StatusProperty, value);
    }

    public static readonly DependencyProperty StatusProperty = DependencyProperty.Register(
        nameof(Status),
        typeof(InfoType),
        typeof(StatusTip),
        new PropertyMetadata(InfoType.Information, OnStatusChanged)
    );

    public StatusTip()
    {
        DefaultStyleKey = typeof(StatusTip);
    }

    protected override void OnApplyTemplate()
    {
        base.OnApplyTemplate();
        _informationIcon = GetTemplateChild(InformationIconPartName) as FluentSymbolIcon;
        _warningIcon = GetTemplateChild(WarningIconPartName) as FluentSymbolIcon;
        _successIcon = GetTemplateChild(SuccessIconPartName) as FluentSymbolIcon;
        _errorIcon = GetTemplateChild(ErrorIconPartName) as FluentSymbolIcon;
        _loadingRing = GetTemplateChild(LoadingRingPartName) as ProgressRing;
        ChangeStatus();
    }

    private static void OnStatusChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is StatusTip instance)
        {
            instance.ChangeStatus();
        }
    }

    private void ChangeStatus()
    {
        _informationIcon?.Visibility = Visibility.Collapsed;
        _successIcon?.Visibility = Visibility.Collapsed;
        _warningIcon?.Visibility = Visibility.Collapsed;
        _errorIcon?.Visibility = Visibility.Collapsed;
        if (_loadingRing is not null)
        {
            _loadingRing.Visibility = Visibility.Collapsed;
            _loadingRing.IsActive = false;
        }

        switch (Status)
        {
            case InfoType.Information:
                _informationIcon?.Visibility = Visibility.Visible;
                break;
            case InfoType.Success:
                _successIcon?.Visibility = Visibility.Visible;
                break;
            case InfoType.Warning:
                _warningIcon?.Visibility = Visibility.Visible;
                break;
            case InfoType.Error:
                _errorIcon?.Visibility = Visibility.Visible;
                break;
            case InfoType.Loading:
                if (_loadingRing is not null)
                {
                    _loadingRing.Visibility = Visibility.Visible;
                    _loadingRing.IsActive = true;
                }
                break;
            default:
                break;
        }
    }
}

/// <summary>
/// 信息类型.
/// </summary>
public enum InfoType
{
    /// <summary>
    /// 普通消息.
    /// </summary>
    Information,

    /// <summary>
    /// 错误消息.
    /// </summary>
    Error,

    /// <summary>
    /// 警告消息.
    /// </summary>
    Warning,

    /// <summary>
    /// 成功消息.
    /// </summary>
    Success,

    /// <summary>
    /// 加载中.
    /// </summary>
    Loading,
}
