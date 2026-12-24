using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using PhoenixReadCopilot.Controls.Dialog;
using Windows.System;
using Symbol = FluentIcons.Common.Symbol;

namespace PhoenixReadCopilot.Controls.Components;

[TemplatePart(Name = nameof(PART_OpenDialog), Type = typeof(Button))]
public partial class Shortcut : Control
{
    private const string PART_OpenDialog = "PART_OpenDialog";
    private Button? _openDialog;
    private ShortcutDialog? _dialog;

    public event EventHandler<ContentDialogButtonClickEventArgs>? CloseButtonClick;
    public event EventHandler<ContentDialogButtonClickEventArgs>? PrimaryButtonClick;
    public event EventHandler<ContentDialogButtonClickEventArgs>? SecondaryButtonClick;
    public event EventHandler<ContentDialogOpenedEventArgs>? OpenedContentDialog;
    public event EventHandler<ContentDialogClosedEventArgs>? ClosedContentDialog;
    public event EventHandler<ContentDialogClosingEventArgs>? ClosingContentDialog;
    public event EventHandler<ShortcutValidationEventArgs>? ValidateShortcut;

    public Func<VirtualKey, string>? KeyNameProvider { get; set; }

    public Thickness KeysMargin
    {
        get => (Thickness)GetValue(KeysMarginProperty);
        set => SetValue(KeysMarginProperty, value);
    }

    public static readonly DependencyProperty KeysMarginProperty = DependencyProperty.Register(
        nameof(KeysMargin),
        typeof(Thickness),
        typeof(Shortcut),
        new PropertyMetadata(new Thickness(0, 24, 0, 24))
    );

    public object? Title
    {
        get => GetValue(TitleProperty);
        set => SetValue(TitleProperty, value);
    }

    public static readonly DependencyProperty TitleProperty = DependencyProperty.Register(
        nameof(Title),
        typeof(object),
        typeof(Shortcut),
        new PropertyMetadata(Strings.Resources.BaseShortcutTitle)
    );

    public DataTemplate? TitleTemplate
    {
        get => (DataTemplate?)GetValue(TitleTemplateProperty);
        set => SetValue(TitleTemplateProperty, value);
    }

    public static readonly DependencyProperty TitleTemplateProperty = DependencyProperty.Register(
        nameof(TitleTemplate),
        typeof(DataTemplate),
        typeof(Shortcut),
        new PropertyMetadata(null)
    );

    public List<object> Keys
    {
        get => (List<object>)GetValue(KeysProperty);
        set => SetValue(KeysProperty, value);
    }

    public static readonly DependencyProperty KeysProperty = DependencyProperty.Register(
        nameof(Keys),
        typeof(List<object>),
        typeof(Shortcut),
        new PropertyMetadata(null, (d, e) =>
            ((Shortcut)d)._dialog?.PreviewKeys = (List<object>)e.NewValue
        )
    );

    public bool IsError
    {
        get => (bool)GetValue(IsErrorProperty);
        set => SetValue(IsErrorProperty, value);
    }

    public static readonly DependencyProperty IsErrorProperty = DependencyProperty.Register(
        nameof(IsError),
        typeof(bool),
        typeof(Shortcut),
        new PropertyMetadata(false)
    );

    public string? ErrorTitle
    {
        get => (string?)GetValue(ErrorTitleProperty);
        set => SetValue(ErrorTitleProperty, value);
    }

    public static readonly DependencyProperty ErrorTitleProperty = DependencyProperty.Register(
        nameof(ErrorTitle),
        typeof(string),
        typeof(Shortcut),
        new PropertyMetadata(Strings.Resources.BaseShortcutErrorTitle)
    );

    public string? ErrorToolTip
    {
        get => (string?)GetValue(ErrorToolTipProperty);
        set => SetValue(ErrorToolTipProperty, value);
    }

    public static readonly DependencyProperty ErrorToolTipProperty = DependencyProperty.Register(
        nameof(ErrorToolTip),
        typeof(string),
        typeof(Shortcut),
        new PropertyMetadata(null)
    );

    public bool IsWarning
    {
        get => (bool)GetValue(IsWarningProperty);
        set => SetValue(IsWarningProperty, value);
    }

    public static readonly DependencyProperty IsWarningProperty = DependencyProperty.Register(
        nameof(IsWarning),
        typeof(bool),
        typeof(Shortcut),
        new PropertyMetadata(false)
    );

    public string? WarningTitle
    {
        get => (string?)GetValue(WarningTitleProperty);
        set => SetValue(WarningTitleProperty, value);
    }

    public static readonly DependencyProperty WarningTitleProperty = DependencyProperty.Register(
        nameof(WarningTitle),
        typeof(string),
        typeof(Shortcut),
        new PropertyMetadata(Strings.Resources.ShortcutWarningTitle)
    );

    public string? WarningToolTip
    {
        get => (string?)GetValue(WarningToolTipProperty);
        set => SetValue(WarningToolTipProperty, value);
    }

    public static readonly DependencyProperty WarningToolTipProperty = DependencyProperty.Register(
        nameof(WarningToolTip),
        typeof(string),
        typeof(Shortcut),
        new PropertyMetadata(Strings.Resources.ShortcutWarningToolTip)
    );

    public bool IsInfo
    {
        get => (bool)GetValue(IsInfoProperty);
        set => SetValue(IsInfoProperty, value);
    }

    public static readonly DependencyProperty IsInfoProperty = DependencyProperty.Register(
        nameof(IsInfo),
        typeof(bool),
        typeof(Shortcut),
        new PropertyMetadata(true)
    );

    public string? InfoTitle
    {
        get => (string?)GetValue(InfoTitleProperty);
        set => SetValue(InfoTitleProperty, value);
    }

    public static readonly DependencyProperty InfoTitleProperty = DependencyProperty.Register(
        nameof(InfoTitle),
        typeof(string),
        typeof(Shortcut),
        new PropertyMetadata(Strings.Resources.BaseShortcutInfoTitle)
    );

    public string? InfoToolTip
    {
        get => (string?)GetValue(InfoToolTipProperty);
        set => SetValue(InfoToolTipProperty, value);
    }

    public static readonly DependencyProperty InfoToolTipProperty = DependencyProperty.Register(
        nameof(InfoToolTip),
        typeof(string),
        typeof(Shortcut),
        new PropertyMetadata(null)
    );

    public object? Footer
    {
        get => GetValue(FooterProperty);
        set => SetValue(FooterProperty, value);
    }

    public static readonly DependencyProperty FooterProperty = DependencyProperty.Register(
        nameof(Footer),
        typeof(object),
        typeof(Shortcut),
        new PropertyMetadata(null)
    );

    public DataTemplate? FooterTemplate
    {
        get => (DataTemplate?)GetValue(FooterTemplateProperty);
        set => SetValue(FooterTemplateProperty, value);
    }

    public static readonly DependencyProperty FooterTemplateProperty = DependencyProperty.Register(
        nameof(FooterTemplate),
        typeof(DataTemplate),
        typeof(Shortcut),
        new PropertyMetadata(null)
    );

    public bool UseAutoValidation
    {
        get => (bool)GetValue(UseAutoValidationProperty);
        set => SetValue(UseAutoValidationProperty, value);
    }

    public static readonly DependencyProperty UseAutoValidationProperty =
        DependencyProperty.Register(
            nameof(UseAutoValidation),
            typeof(bool),
            typeof(Shortcut),
            new PropertyMetadata(true)
        );

    public IconElement Icon
    {
        get => (IconElement)GetValue(IconProperty);
        set => SetValue(IconProperty, value);
    }

    public static readonly DependencyProperty IconProperty = DependencyProperty.Register(
        nameof(Icon),
        typeof(IconElement),
        typeof(Shortcut),
        new PropertyMetadata(null)
    );

    public new bool IsEnabled
    {
        get => (bool)GetValue(IsEnabledProperty);
        set => SetValue(IsEnabledProperty, value);
    }

    public static new readonly DependencyProperty IsEnabledProperty = DependencyProperty.Register(
        nameof(IsEnabled),
        typeof(bool),
        typeof(Shortcut),
        new PropertyMetadata(true, (d, e) =>
        {
            if (((Shortcut)d)._openDialog is { } btn)
            {
                btn.IsEnabled = (bool)e.NewValue;
            }
        })
    );

    public string ContentDialogTitle
    {
        get => (string)GetValue(ContentDialogTitleProperty);
        set => SetValue(ContentDialogTitleProperty, value);
    }

    public static readonly DependencyProperty ContentDialogTitleProperty =
        DependencyProperty.Register(
            nameof(ContentDialogTitle),
            typeof(string),
            typeof(Shortcut),
            new PropertyMetadata(Strings.Resources.ShortcutContentDialogTitle)
        );

    public string PrimaryButtonText
    {
        get => (string)GetValue(PrimaryButtonTextProperty);
        set => SetValue(PrimaryButtonTextProperty, value);
    }

    public static readonly DependencyProperty PrimaryButtonTextProperty =
        DependencyProperty.Register(
            nameof(PrimaryButtonText),
            typeof(string),
            typeof(Shortcut),
            new PropertyMetadata(Strings.Resources.Save)
        );

    public string SecondaryButtonText
    {
        get => (string)GetValue(SecondaryButtonTextProperty);
        set => SetValue(SecondaryButtonTextProperty, value);
    }

    public static readonly DependencyProperty SecondaryButtonTextProperty =
        DependencyProperty.Register(
            nameof(SecondaryButtonText),
            typeof(string),
            typeof(Shortcut),
            new PropertyMetadata(Strings.Resources.Reset)
        );

    public string CloseButtonText
    {
        get => (string)GetValue(CloseButtonTextProperty);
        set => SetValue(CloseButtonTextProperty, value);
    }

    public static readonly DependencyProperty CloseButtonTextProperty = DependencyProperty.Register(
        nameof(CloseButtonText),
        typeof(string),
        typeof(Shortcut),
        new PropertyMetadata(Strings.Resources.Cancel)
    );

    public Shortcut()
    {
        DefaultStyleKey = typeof(Shortcut);
        Icon ??= new FluentIcons.WinUI.SymbolIcon { Symbol = Symbol.Edit, FontSize = 16 };
    }

    protected override void OnApplyTemplate()
    {
        base.OnApplyTemplate();
        _openDialog?.Click -= OpenDialog_Click;

        _openDialog = GetTemplateChild(PART_OpenDialog) as Button;
        if (_openDialog is not null)
        {
            _openDialog.IsEnabled = IsEnabled;
            _openDialog.Click += OpenDialog_Click;
        }
    }

    public void UpdatePreviewKeys()
    {
        if (_dialog is not null)
        {
            Keys = _dialog.PreviewKeys;
        }
    }

    public void CanCloseContentDialog(bool canClose)
    {
        _dialog?.AllowClose(canClose);
    }

    public void CloseContentDialog()
    {
        _dialog?.CloseDialog();
    }

    private async void OpenDialog_Click(object sender, RoutedEventArgs e)
    {
        ShortcutDialog dialog = new()
        {
            XamlRoot = XamlRoot,
            RequestedTheme = ActualTheme,
            Title = string.IsNullOrEmpty(ContentDialogTitle) ? null : ContentDialogTitle,
            PrimaryButtonText = PrimaryButtonText,
            SecondaryButtonText = SecondaryButtonText,
            CloseButtonText = CloseButtonText,
            Header = Title,
            HeaderTemplate = TitleTemplate,
            PreviewKeys = Keys,
            KeysMargin = KeysMargin,
            IsInfo = IsInfo,
            InfoTitle = InfoTitle,
            InfoToolTip = InfoToolTip,
            IsWarning = IsWarning,
            WarningTitle = WarningTitle,
            WarningToolTip = WarningToolTip,
            IsError = IsError,
            ErrorTitle = ErrorTitle,
            ErrorToolTip = ErrorToolTip,
            Footer = Footer,
            FooterTemplate = FooterTemplate,
            UseAutoValidation = UseAutoValidation,
            KeyNameProvider = KeyNameProvider,
        };

        dialog.DialogOpened += (_, args) => OpenedContentDialog?.Invoke(this, args);
        dialog.DialogClosed += (_, args) =>
        {
            _dialog = null;
            ClosedContentDialog?.Invoke(this, args);
        };
        dialog.DialogClosing += (_, args) => ClosingContentDialog?.Invoke(this, args);
        dialog.DialogPrimaryButtonClick += (_, args) => PrimaryButtonClick?.Invoke(this, args);
        dialog.DialogSecondaryButtonClick += (_, args) => SecondaryButtonClick?.Invoke(this, args);
        dialog.DialogCloseButtonClick += (_, args) => CloseButtonClick?.Invoke(this, args);
        dialog.ValidateShortcut += (_, args) => ValidateShortcut?.Invoke(this, args);

        _dialog = dialog;
        await dialog.ShowAsync();
    }
}
