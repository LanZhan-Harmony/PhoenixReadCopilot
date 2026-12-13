using FluentIcons.Common;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.UI.Text;
using FluentSymbolIcon = FluentIcons.WinUI.SymbolIcon;
using Symbol = FluentIcons.Common.Symbol;

namespace PhoenixReadCopilot.Controls.Components;

/// <summary>
/// 图标与文本组合展示控件（继承自 <see cref="Grid"/>，未指定前景色时可透传父容器的文本前景色）.
/// </summary>
public sealed partial class IconTextBlock : Grid
{
    private readonly FluentSymbolIcon _iconPart;
    private readonly TextBlock _textPart;

    /// <summary>
    /// 图标.
    /// </summary>
    public Symbol Symbol
    {
        get => (Symbol)GetValue(SymbolProperty);
        set => SetValue(SymbolProperty, value);
    }

    public static readonly DependencyProperty SymbolProperty = DependencyProperty.Register(
        nameof(Symbol),
        typeof(Symbol),
        typeof(IconTextBlock),
        new PropertyMetadata(
            Symbol.History,
            (d, e) => ((IconTextBlock)d)._iconPart.Symbol = (Symbol)e.NewValue
        )
    );

    /// <summary>
    /// 图标填充类型.
    /// </summary>
    public IconVariant IconVarient
    {
        get => (IconVariant)GetValue(IconVarientProperty);
        set => SetValue(IconVarientProperty, value);
    }

    public static readonly DependencyProperty IconVarientProperty = DependencyProperty.Register(
        nameof(IconVarient),
        typeof(IconVariant),
        typeof(IconTextBlock),
        new PropertyMetadata(
            IconVariant.Regular,
            (d, e) => ((IconTextBlock)d)._iconPart.IconVariant = (IconVariant)e.NewValue
        )
    );

    /// <summary>
    /// 文本.
    /// </summary>
    public string? Text
    {
        get => (string?)GetValue(TextProperty);
        set => SetValue(TextProperty, value);
    }

    public static readonly DependencyProperty TextProperty = DependencyProperty.Register(
        nameof(Text),
        typeof(string),
        typeof(IconTextBlock),
        new PropertyMetadata(null, OnTextChanged)
    );

    /// <summary>
    /// 统一前景色（图标与文字画刷未单独指定时使用）. 若未设置则继承父容器的前景色.
    /// </summary>
    public Brush? Foreground
    {
        get => (Brush?)GetValue(ForegroundProperty);
        set => SetValue(ForegroundProperty, value);
    }

    public static readonly DependencyProperty ForegroundProperty = DependencyProperty.Register(
        nameof(Foreground),
        typeof(Brush),
        typeof(IconTextBlock),
        new PropertyMetadata(null, OnBrushPropertyChanged)
    );

    /// <summary>
    /// 图标画刷. 若未设置则回退使用 <see cref="Foreground"/> 或继承父容器前景色.
    /// </summary>
    public Brush? IconBrush
    {
        get => (Brush?)GetValue(IconBrushProperty);
        set => SetValue(IconBrushProperty, value);
    }

    public static readonly DependencyProperty IconBrushProperty = DependencyProperty.Register(
        nameof(IconBrush),
        typeof(Brush),
        typeof(IconTextBlock),
        new PropertyMetadata(null, OnBrushPropertyChanged)
    );

    /// <summary>
    /// 文字画刷. 若未设置则回退使用 <see cref="Foreground"/> 或继承父容器前景色.
    /// </summary>
    public Brush? TextBrush
    {
        get => (Brush?)GetValue(TextBrushProperty);
        set => SetValue(TextBrushProperty, value);
    }

    public static readonly DependencyProperty TextBrushProperty = DependencyProperty.Register(
        nameof(TextBrush),
        typeof(Brush),
        typeof(IconTextBlock),
        new PropertyMetadata(null, OnBrushPropertyChanged)
    );

    /// <summary>
    /// 文字裁剪方式.
    /// </summary>
    public TextTrimming TextTrimming
    {
        get => (TextTrimming)GetValue(TextTrimmingProperty);
        set => SetValue(TextTrimmingProperty, value);
    }

    public static readonly DependencyProperty TextTrimmingProperty = DependencyProperty.Register(
        nameof(TextTrimming),
        typeof(TextTrimming),
        typeof(IconTextBlock),
        new PropertyMetadata(
            TextTrimming.CharacterEllipsis,
            (d, e) => ((IconTextBlock)d)._textPart.TextTrimming = (TextTrimming)e.NewValue
        )
    );

    /// <summary>
    /// 图标大小.
    /// </summary>
    public double IconSize
    {
        get => (double)GetValue(IconSizeProperty);
        set => SetValue(IconSizeProperty, value);
    }

    public static readonly DependencyProperty IconSizeProperty = DependencyProperty.Register(
        nameof(IconSize),
        typeof(double),
        typeof(IconTextBlock),
        new PropertyMetadata(
            10d,
            (d, e) => ((IconTextBlock)d)._iconPart.FontSize = (double)e.NewValue
        )
    );

    /// <summary>
    /// 文字大小.
    /// </summary>
    public double TextSize
    {
        get => (double)GetValue(TextSizeProperty);
        set => SetValue(TextSizeProperty, value);
    }

    public static readonly DependencyProperty TextSizeProperty = DependencyProperty.Register(
        nameof(TextSize),
        typeof(double),
        typeof(IconTextBlock),
        new PropertyMetadata(
            12d,
            (d, e) => ((IconTextBlock)d)._textPart.FontSize = (double)e.NewValue
        )
    );

    /// <summary>
    /// 文字字重.
    /// </summary>
    public FontWeight TextWeight
    {
        get => (FontWeight)GetValue(TextWeightProperty);
        set => SetValue(TextWeightProperty, value);
    }

    public static readonly DependencyProperty TextWeightProperty = DependencyProperty.Register(
        nameof(TextWeight),
        typeof(FontWeight),
        typeof(IconTextBlock),
        new PropertyMetadata(
            FontWeights.Normal,
            (d, e) => ((IconTextBlock)d)._textPart.FontWeight = (FontWeight)e.NewValue
        )
    );

    /// <summary>
    /// 图标与文字间距.
    /// </summary>
    public double IconTextSpacing
    {
        get => (double)GetValue(IconTextSpacingProperty);
        set => SetValue(IconTextSpacingProperty, value);
    }

    public static readonly DependencyProperty IconTextSpacingProperty = DependencyProperty.Register(
        nameof(IconTextSpacing),
        typeof(double),
        typeof(IconTextBlock),
        new PropertyMetadata(
            4d,
            (d, e) => ((IconTextBlock)d).ColumnSpacing = (double)e.NewValue
        )
    );

    /// <summary>
    /// 是否反转图标与文字位置（为 true 时文字在前，图标在后）.
    /// </summary>
    public bool IsReversed
    {
        get => (bool)GetValue(IsReversedProperty);
        set => SetValue(IsReversedProperty, value);
    }

    public static readonly DependencyProperty IsReversedProperty = DependencyProperty.Register(
        nameof(IsReversed),
        typeof(bool),
        typeof(IconTextBlock),
        new PropertyMetadata(false, OnIsReversedChanged)
    );

    public IconTextBlock()
    {
        VerticalAlignment = VerticalAlignment.Center;
        ColumnSpacing = IconTextSpacing;
        ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        _iconPart = new FluentSymbolIcon
        {
            VerticalAlignment = VerticalAlignment.Center,
            FontSize = IconSize,
            IconVariant = IconVarient,
            Symbol = Symbol,
        };

        _textPart = new TextBlock
        {
            VerticalAlignment = VerticalAlignment.Center,
            FontSize = TextSize,
            FontWeight = TextWeight,
            TextTrimming = TextTrimming,
        };

        Children.Add(_iconPart);
        Children.Add(_textPart);

        UpdateLayoutOrder();
        UpdateBrushes();
    }

    private static void OnTextChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is IconTextBlock control)
        {
            control.UpdateText();
        }
    }

    private static void OnIsReversedChanged(
        DependencyObject d,
        DependencyPropertyChangedEventArgs e
    )
    {
        if (d is IconTextBlock control)
        {
            control.UpdateLayoutOrder();
        }
    }

    private static void OnBrushPropertyChanged(
        DependencyObject d,
        DependencyPropertyChangedEventArgs e
    )
    {
        if (d is IconTextBlock control)
        {
            control.UpdateBrushes();
        }
    }

    private void UpdateText()
    {
        string? text = Text;
        _textPart.Text = text ?? string.Empty;
        ToolTipService.SetToolTip(_textPart, string.IsNullOrEmpty(text) ? null : text);
    }

    private void UpdateLayoutOrder()
    {
        SetColumn(_iconPart, IsReversed ? 1 : 0);
        SetColumn(_textPart, IsReversed ? 0 : 1);

        if (ColumnDefinitions.Count == 2)
        {
            ColumnDefinitions[0].Width = IsReversed
                ? new GridLength(1, GridUnitType.Star)
                : GridLength.Auto;
            ColumnDefinitions[1].Width = IsReversed
                ? GridLength.Auto
                : new GridLength(1, GridUnitType.Star);
        }
    }

    private void UpdateBrushes()
    {
        Brush? iconBrush = IconBrush ?? Foreground;
        if (iconBrush is not null)
        {
            _iconPart.Foreground = iconBrush;
        }
        else
        {
            _iconPart.ClearValue(FluentSymbolIcon.ForegroundProperty);
        }

        Brush? textBrush = TextBrush ?? Foreground;
        if (textBrush is not null)
        {
            _textPart.Foreground = textBrush;
        }
        else
        {
            _textPart.ClearValue(TextBlock.ForegroundProperty);
        }
    }
}
