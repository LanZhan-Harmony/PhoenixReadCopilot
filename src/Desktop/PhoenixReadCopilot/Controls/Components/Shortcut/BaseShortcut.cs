using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace PhoenixReadCopilot.Controls.Components;

public partial class BaseShortcut : Control
{
    public Thickness KeysMargin
    {
        get => (Thickness)GetValue(KeysMarginProperty);
        set => SetValue(KeysMarginProperty, value);
    }

    public static readonly DependencyProperty KeysMarginProperty = DependencyProperty.Register(
        nameof(KeysMargin),
        typeof(Thickness),
        typeof(BaseShortcut),
        new PropertyMetadata(new Thickness(0, 24, 0, 24), OnPropertyChanged)
    );

    public object Title
    {
        get => GetValue(TitleProperty);
        set => SetValue(TitleProperty, value);
    }

    public static readonly DependencyProperty TitleProperty = DependencyProperty.Register(
        nameof(Title),
        typeof(object),
        typeof(BaseShortcut),
        new PropertyMetadata(Strings.Resources.BaseShortcutTitle, OnPropertyChanged)
    );

    public Visibility TitleVisibility
    {
        get => (Visibility)GetValue(TitleVisibilityProperty);
        private set => SetValue(TitleVisibilityProperty, value);
    }

    public static readonly DependencyProperty TitleVisibilityProperty = DependencyProperty.Register(
        nameof(TitleVisibility),
        typeof(Visibility),
        typeof(BaseShortcut),
        new PropertyMetadata(ToVisibility(Strings.Resources.BaseShortcutTitle))
    );

    public DataTemplate TitleTemplate
    {
        get => (DataTemplate)GetValue(TitleTemplateProperty);
        set => SetValue(TitleTemplateProperty, value);
    }

    public static readonly DependencyProperty TitleTemplateProperty = DependencyProperty.Register(
        nameof(TitleTemplate),
        typeof(DataTemplate),
        typeof(BaseShortcut),
        new PropertyMetadata(null, OnPropertyChanged)
    );

    public List<object> Keys
    {
        get => (List<object>)GetValue(KeysProperty);
        set => SetValue(KeysProperty, value);
    }

    public static readonly DependencyProperty KeysProperty = DependencyProperty.Register(
        nameof(Keys),
        typeof(List<object>),
        typeof(BaseShortcut),
        new PropertyMetadata(null, OnPropertyChanged)
    );

    public bool IsError
    {
        get => (bool)GetValue(IsErrorProperty);
        set => SetValue(IsErrorProperty, value);
    }

    public static readonly DependencyProperty IsErrorProperty = DependencyProperty.Register(
        nameof(IsError),
        typeof(bool),
        typeof(BaseShortcut),
        new PropertyMetadata(false, OnPropertyChanged)
    );

    public string ErrorTitle
    {
        get => (string)GetValue(ErrorTitleProperty);
        set => SetValue(ErrorTitleProperty, value);
    }

    public static readonly DependencyProperty ErrorTitleProperty = DependencyProperty.Register(
        nameof(ErrorTitle),
        typeof(string),
        typeof(BaseShortcut),
        new PropertyMetadata(Strings.Resources.BaseShortcutErrorTitle, OnPropertyChanged)
    );

    public Visibility ErrorTitleVisibility
    {
        get => (Visibility)GetValue(ErrorTitleVisibilityProperty);
        private set => SetValue(ErrorTitleVisibilityProperty, value);
    }

    public static readonly DependencyProperty ErrorTitleVisibilityProperty =
        DependencyProperty.Register(
            nameof(ErrorTitleVisibility),
            typeof(Visibility),
            typeof(BaseShortcut),
            new PropertyMetadata(ToVisibility(Strings.Resources.BaseShortcutErrorTitle))
        );

    public string ErrorToolTip
    {
        get => (string)GetValue(ErrorToolTipProperty);
        set => SetValue(ErrorToolTipProperty, value);
    }

    public static readonly DependencyProperty ErrorToolTipProperty = DependencyProperty.Register(
        nameof(ErrorToolTip),
        typeof(string),
        typeof(BaseShortcut),
        new PropertyMetadata(null, OnPropertyChanged)
    );

    public bool IsWarning
    {
        get => (bool)GetValue(IsWarningProperty);
        set => SetValue(IsWarningProperty, value);
    }

    public static readonly DependencyProperty IsWarningProperty = DependencyProperty.Register(
        nameof(IsWarning),
        typeof(bool),
        typeof(BaseShortcut),
        new PropertyMetadata(false, OnPropertyChanged)
    );

    public string WarningTitle
    {
        get => (string)GetValue(WarningTitleProperty);
        set => SetValue(WarningTitleProperty, value);
    }

    public static readonly DependencyProperty WarningTitleProperty = DependencyProperty.Register(
        nameof(WarningTitle),
        typeof(string),
        typeof(BaseShortcut),
        new PropertyMetadata(Strings.Resources.BaseShortcutWarningTitle, OnPropertyChanged)
    );

    public Visibility WarningTitleVisibility
    {
        get => (Visibility)GetValue(WarningTitleVisibilityProperty);
        private set => SetValue(WarningTitleVisibilityProperty, value);
    }

    public static readonly DependencyProperty WarningTitleVisibilityProperty =
        DependencyProperty.Register(
            nameof(WarningTitleVisibility),
            typeof(Visibility),
            typeof(BaseShortcut),
            new PropertyMetadata(ToVisibility(Strings.Resources.BaseShortcutWarningTitle))
        );

    public string WarningToolTip
    {
        get => (string)GetValue(WarningToolTipProperty);
        set => SetValue(WarningToolTipProperty, value);
    }

    public static readonly DependencyProperty WarningToolTipProperty = DependencyProperty.Register(
        nameof(WarningToolTip),
        typeof(string),
        typeof(BaseShortcut),
        new PropertyMetadata(Strings.Resources.BaseShortcutWarningToolTip, OnPropertyChanged)
    );

    public bool IsInfo
    {
        get => (bool)GetValue(IsInfoProperty);
        set => SetValue(IsInfoProperty, value);
    }

    public static readonly DependencyProperty IsInfoProperty = DependencyProperty.Register(
        nameof(IsInfo),
        typeof(bool),
        typeof(BaseShortcut),
        new PropertyMetadata(true, OnPropertyChanged)
    );

    public string InfoTitle
    {
        get => (string)GetValue(InfoTitleProperty);
        set => SetValue(InfoTitleProperty, value);
    }

    public static readonly DependencyProperty InfoTitleProperty = DependencyProperty.Register(
        nameof(InfoTitle),
        typeof(string),
        typeof(BaseShortcut),
        new PropertyMetadata(Strings.Resources.BaseShortcutInfoTitle, OnPropertyChanged)
    );

    public Visibility InfoTitleVisibility
    {
        get => (Visibility)GetValue(InfoTitleVisibilityProperty);
        private set => SetValue(InfoTitleVisibilityProperty, value);
    }

    public static readonly DependencyProperty InfoTitleVisibilityProperty =
        DependencyProperty.Register(
            nameof(InfoTitleVisibility),
            typeof(Visibility),
            typeof(BaseShortcut),
            new PropertyMetadata(ToVisibility(Strings.Resources.BaseShortcutInfoTitle))
        );

    public string InfoToolTip
    {
        get => (string)GetValue(InfoToolTipProperty);
        set => SetValue(InfoToolTipProperty, value);
    }

    public static readonly DependencyProperty InfoToolTipProperty = DependencyProperty.Register(
        nameof(InfoToolTip),
        typeof(string),
        typeof(BaseShortcut),
        new PropertyMetadata(null, OnPropertyChanged)
    );

    public object Footer
    {
        get => GetValue(FooterProperty);
        set => SetValue(FooterProperty, value);
    }

    public static readonly DependencyProperty FooterProperty = DependencyProperty.Register(
        nameof(Footer),
        typeof(object),
        typeof(BaseShortcut),
        new PropertyMetadata(null, OnPropertyChanged)
    );

    public Visibility FooterVisibility
    {
        get => (Visibility)GetValue(FooterVisibilityProperty);
        private set => SetValue(FooterVisibilityProperty, value);
    }

    public static readonly DependencyProperty FooterVisibilityProperty =
        DependencyProperty.Register(
            nameof(FooterVisibility),
            typeof(Visibility),
            typeof(BaseShortcut),
            new PropertyMetadata(Visibility.Collapsed)
        );

    public DataTemplate FooterTemplate
    {
        get => (DataTemplate)GetValue(FooterTemplateProperty);
        set => SetValue(FooterTemplateProperty, value);
    }

    public static readonly DependencyProperty FooterTemplateProperty = DependencyProperty.Register(
        nameof(FooterTemplate),
        typeof(DataTemplate),
        typeof(BaseShortcut),
        new PropertyMetadata(null, OnPropertyChanged)
    );

    private static Visibility ToVisibility(object? value) =>
        value is string str
            ? (string.IsNullOrEmpty(str) ? Visibility.Collapsed : Visibility.Visible)
            : (value is not null ? Visibility.Visible : Visibility.Collapsed);

    private static void OnPropertyChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is BaseShortcut ctl)
        {
            if (e.Property == TitleProperty)
            {
                ctl.TitleVisibility = ToVisibility(e.NewValue);
            }
            else if (e.Property == ErrorTitleProperty)
            {
                ctl.ErrorTitleVisibility = ToVisibility(e.NewValue);
            }
            else if (e.Property == WarningTitleProperty)
            {
                ctl.WarningTitleVisibility = ToVisibility(e.NewValue);
            }
            else if (e.Property == InfoTitleProperty)
            {
                ctl.InfoTitleVisibility = ToVisibility(e.NewValue);
            }
            else if (e.Property == FooterProperty)
            {
                ctl.FooterVisibility = ToVisibility(e.NewValue);
            }

            ctl.OnBasePropertyChanged(e.Property, e.OldValue, e.NewValue);
        }
    }

    protected virtual void OnBasePropertyChanged(
        DependencyProperty property,
        object oldValue,
        object newValue
    ) { }
}
