using FluentIcons.Common;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Symbol = FluentIcons.Common.Symbol;

namespace PhoenixReadCopilot.Controls.Components;

/// <summary>
/// 占位符.
/// </summary>
internal sealed partial class EmptyHolder : UserControl
{
    /// <summary>
    /// Title.
    /// </summary>
    public string Title
    {
        get => (string)GetValue(TitleProperty);
        set => SetValue(TitleProperty, value);
    }

    public static readonly DependencyProperty TitleProperty = DependencyProperty.Register(
        nameof(Title),
        typeof(string),
        typeof(EmptyHolder),
        new PropertyMetadata(null)
    );

    /// <summary>
    /// Description.
    /// </summary>
    public string Description
    {
        get => (string)GetValue(DescriptionProperty);
        set => SetValue(DescriptionProperty, value);
    }

    public static readonly DependencyProperty DescriptionProperty = DependencyProperty.Register(
        nameof(Description),
        typeof(string),
        typeof(EmptyHolder),
        new PropertyMetadata(null)
    );

    /// <summary>
    /// Symbol.
    /// </summary>
    public Symbol Symbol
    {
        get => (Symbol)GetValue(SymbolProperty);
        set => SetValue(SymbolProperty, value);
    }

    public static readonly DependencyProperty SymbolProperty = DependencyProperty.Register(
        nameof(Symbol),
        typeof(Symbol),
        typeof(EmptyHolder),
        new PropertyMetadata(Symbol.Warning)
    );

    /// <summary>
    /// IconVariant
    /// </summary>
    public IconVariant IconVariant
    {
        get => (IconVariant)GetValue(IconVariantProperty);
        set => SetValue(IconVariantProperty, value);
    }

    public static readonly DependencyProperty IconVariantProperty = DependencyProperty.Register(
        nameof(IconVariant),
        typeof(IconVariant),
        typeof(EmptyHolder),
        new PropertyMetadata(IconVariant.Regular)
    );

    /// <summary>
    /// The element that performs the action.
    /// </summary>
    public object ActionElement
    {
        get => GetValue(ActionElementProperty);
        set => SetValue(ActionElementProperty, value);
    }

    public static readonly DependencyProperty ActionElementProperty = DependencyProperty.Register(
        nameof(ActionElement),
        typeof(object),
        typeof(EmptyHolder),
        new PropertyMetadata(null)
    );

    public EmptyHolder()
    {
        InitializeComponent();
    }
}
