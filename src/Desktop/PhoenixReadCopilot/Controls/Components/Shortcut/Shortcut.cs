using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Windows.System;
using Symbol = FluentIcons.Common.Symbol;
using SymbolIcon = FluentIcons.WinUI.SymbolIcon;

namespace PhoenixReadCopilot.Controls.Components;

[TemplatePart(Name = nameof(PART_OpenDialog), Type = typeof(Button))]
public partial class Shortcut : BaseShortcut
{
    private const string PART_OpenDialog = "PART_OpenDialog";
    private Button openDialog = null!;

    private ShortcutPreview shortcut = null!;
    private ContentDialog contentDialog = null!;
    private bool canCloseDialog = false;
    private List<object> defaultKeys = null!;
    private readonly HashSet<VirtualKey> _pressedKeys = [];
    private readonly List<VirtualKey> _keyOrder = [];
    private bool _windowsKeyPressed = false;

    public event EventHandler<ContentDialogButtonClickEventArgs>? CloseButtonClick;
    public event EventHandler<ContentDialogButtonClickEventArgs>? PrimaryButtonClick;
    public event EventHandler<ContentDialogButtonClickEventArgs>? SecondaryButtonClick;
    public event EventHandler<ContentDialogOpenedEventArgs>? OpenedContentDialog;
    public event EventHandler<ContentDialogClosedEventArgs>? ClosedContentDialog;
    public event EventHandler<ContentDialogClosingEventArgs>? ClosingContentDialog;
    public event EventHandler<ShortcutValidationEventArgs>? ValidateShortcut;

    public Func<VirtualKey, string>? KeyNameProvider { get; set; }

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
        new PropertyMetadata(true, OnIsEnabledChanged)
    );

    private static void OnIsEnabledChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        Shortcut ctl = (Shortcut)d;
        ctl?.openDialog?.IsEnabled = (bool)e.NewValue;
    }

    public new List<object> Keys
    {
        get => (List<object>)GetValue(KeysProperty);
        set => SetValue(KeysProperty, value);
    }

    public static new readonly DependencyProperty KeysProperty = DependencyProperty.Register(
        nameof(Keys),
        typeof(List<object>),
        typeof(Shortcut),
        new PropertyMetadata(null, OnKeysChanged)
    );

    private static void OnKeysChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        Shortcut ctl = (Shortcut)d;
        ctl?.UpdateItemsSource((List<object>)e.NewValue);
    }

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
            new PropertyMetadata(Strings.Resources.ShortcutContentDialogTitle, OnUpdateProperties)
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
            new PropertyMetadata(Strings.Resources.Save, OnUpdateProperties)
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
            new PropertyMetadata(Strings.Resources.Reset, OnUpdateProperties)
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
        new PropertyMetadata(Strings.Resources.Cancel, OnUpdateProperties)
    );

    protected override void OnBasePropertyChanged(
        DependencyProperty property,
        object oldValue,
        object newValue
    )
    {
        base.OnBasePropertyChanged(property, oldValue, newValue);
        UpdateProperties();
    }

    private static void OnUpdateProperties(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        Shortcut ctl = (Shortcut)d;
        ctl?.UpdateProperties();
    }

    private void UpdateItemsSource(List<object> keys)
    {
        shortcut?.Keys = keys;
    }

    private void UpdateProperties()
    {
        if (shortcut is not null && contentDialog is not null)
        {
            contentDialog.Title = GetContentDialogTitle();
            contentDialog.PrimaryButtonText = PrimaryButtonText;
            contentDialog.SecondaryButtonText = SecondaryButtonText;
            contentDialog.CloseButtonText = CloseButtonText;
            shortcut.Title = Title;
            shortcut.TitleTemplate = TitleTemplate;
            shortcut.IsInfo = IsInfo;
            shortcut.InfoTitle = InfoTitle;
            shortcut.InfoToolTip = InfoToolTip;
            shortcut.IsWarning = IsWarning;
            shortcut.WarningTitle = WarningTitle;
            shortcut.WarningToolTip = WarningToolTip;
            shortcut.IsError = IsError;
            shortcut.ErrorTitle = ErrorTitle;
            shortcut.ErrorToolTip = ErrorToolTip;
            shortcut.KeysMargin = KeysMargin;
            shortcut.Footer = Footer;
            shortcut.FooterTemplate = FooterTemplate;
        }
    }

    private string? GetContentDialogTitle()
    {
        return string.IsNullOrEmpty(ContentDialogTitle) ? null : ContentDialogTitle;
    }

    public Shortcut()
    {
        DefaultStyleKey = typeof(Shortcut);
        WarningTitle = Strings.Resources.ShortcutWarningTitle;
        WarningToolTip = Strings.Resources.ShortcutWarningToolTip;

        Icon ??= CreateDefaultIcon();
    }

    protected override void OnApplyTemplate()
    {
        base.OnApplyTemplate();
        openDialog = (GetTemplateChild(PART_OpenDialog) as Button)!;

        openDialog?.Click -= OpenDialog_Click;
        openDialog?.Click += OpenDialog_Click;
    }

    private async void OpenDialog_Click(object sender, RoutedEventArgs e)
    {
        shortcut = new ShortcutPreview();
        shortcut.Loaded -= OnShortcutDialogLoaded;
        shortcut.Loaded += OnShortcutDialogLoaded;
        shortcut.KeyDown -= OnKeyDown;
        shortcut.KeyDown += OnKeyDown;
        shortcut.KeyUp -= OnKeyUp;
        shortcut.KeyUp += OnKeyUp;
        shortcut.LostFocus -= OnLostFocus;
        shortcut.LostFocus += OnLostFocus;

        shortcut.Keys = null!;
        shortcut.Keys = Keys;
        shortcut.KeysMargin = KeysMargin;

        shortcut.InfoTitle = InfoTitle;
        shortcut.InfoToolTip = InfoToolTip;
        shortcut.IsInfo = IsInfo;

        shortcut.WarningTitle = WarningTitle;
        shortcut.WarningToolTip = WarningToolTip;
        shortcut.IsWarning = IsWarning;

        shortcut.ErrorTitle = ErrorTitle;
        shortcut.ErrorToolTip = ErrorToolTip;
        shortcut.IsError = IsError;

        shortcut.Title = Title;
        shortcut.TitleTemplate = TitleTemplate;

        shortcut.Footer = Footer;
        shortcut.FooterTemplate = FooterTemplate;

        contentDialog = new ContentDialog
        {
            XamlRoot = XamlRoot,
            Title = GetContentDialogTitle(),
            Content = shortcut,
            PrimaryButtonText = PrimaryButtonText,
            SecondaryButtonText = SecondaryButtonText,
            CloseButtonText = CloseButtonText,
            DefaultButton = ContentDialogButton.Primary,
            RequestedTheme = ActualTheme,
            Style = Application.Current.Resources["DefaultContentDialogStyle"] as Style,
        };

        contentDialog.Opened -= OnOpenedContentDialog;
        contentDialog.Opened += OnOpenedContentDialog;
        contentDialog.Closed -= OnClosedContentDialog;
        contentDialog.Closed += OnClosedContentDialog;
        contentDialog.Closing -= OnClosingContentDialog;
        contentDialog.Closing += OnClosingContentDialog;
        contentDialog.PrimaryButtonClick -= OnSaveContentDialog;
        contentDialog.PrimaryButtonClick += OnSaveContentDialog;
        contentDialog.SecondaryButtonClick -= OnResetContentDialog;
        contentDialog.SecondaryButtonClick += OnResetContentDialog;
        contentDialog.CloseButtonClick -= OnCancelContentDialog;
        contentDialog.CloseButtonClick += OnCancelContentDialog;
        await contentDialog.ShowAsync();
    }

    private void OnLostFocus(object sender, RoutedEventArgs e)
    {
        if (_windowsKeyPressed)
        {
            _pressedKeys?.Clear();
            _keyOrder?.Clear();
            UpdatePreviewKeys();
            _windowsKeyPressed = false;
        }
    }

    private static SymbolIcon CreateDefaultIcon()
    {
        return new SymbolIcon { Symbol = Symbol.Edit, FontSize = 16 };
    }

    private void OnShortcutDialogLoaded(object sender, RoutedEventArgs e)
    {
        defaultKeys = Keys;
        shortcut.Unloaded -= OnShortcutDialogUnloaded;
        shortcut.Unloaded += OnShortcutDialogUnloaded;
    }

    private void OnShortcutDialogUnloaded(object sender, RoutedEventArgs e)
    {
        shortcut?.KeyDown -= OnKeyDown;
        shortcut?.KeyUp -= OnKeyUp;
    }

    private void OnCancelContentDialog(ContentDialog sender, ContentDialogButtonClickEventArgs args)
    {
        canCloseDialog = true;
        CloseButtonClick?.Invoke(this, args);
    }

    private void OnOpenedContentDialog(ContentDialog sender, ContentDialogOpenedEventArgs args)
    {
        OpenedContentDialog?.Invoke(this, args);
    }

    private void OnClosedContentDialog(ContentDialog sender, ContentDialogClosedEventArgs args)
    {
        // A UIElement title or footer can only have one parent, so release it before the next dialog creates a new preview
        if (sender.Content is ShortcutPreview preview)
        {
            preview.Title = null!;
            preview.Footer = null!;
        }

        ClosedContentDialog?.Invoke(this, args);
    }

    private void OnClosingContentDialog(ContentDialog sender, ContentDialogClosingEventArgs args)
    {
        args.Cancel = !canCloseDialog;
        canCloseDialog = false;
        ClosingContentDialog?.Invoke(this, args);
    }

    private void OnSaveContentDialog(ContentDialog sender, ContentDialogButtonClickEventArgs args)
    {
        PrimaryButtonClick?.Invoke(this, args);
    }

    private void OnResetContentDialog(ContentDialog sender, ContentDialogButtonClickEventArgs args)
    {
        shortcut?.Keys = defaultKeys;

        SecondaryButtonClick?.Invoke(this, args);
    }

    private void OnKeyDown(object sender, KeyRoutedEventArgs e)
    {
        VirtualKey key = e.Key;

        if (e.Key == VirtualKey.LeftWindows || e.Key == VirtualKey.RightWindows)
        {
            _windowsKeyPressed = true;
        }

        if (_pressedKeys.Contains(key))
        {
            return;
        }

        if (IsModifierKey(key))
        {
            _pressedKeys.Add(key);
            _keyOrder.Add(key);
        }
        else
        {
            // Remove existing non-modifier keys
            List<VirtualKey> nonModifiers = [.. _pressedKeys.Where(k => !IsModifierKey(k))];
            foreach (VirtualKey k in nonModifiers)
            {
                _pressedKeys.Remove(k);
                _keyOrder.Remove(k);
            }

            _pressedKeys.Add(key);
            _keyOrder.Add(key);
        }

        List<KeyVisualInfo> keyNames =
        [
            .. _keyOrder
                .Where(_pressedKeys.Contains)
                .Select(key => new KeyVisualInfo { Key = key, KeyName = GetKeyName(key) }),
        ];
        shortcut.Keys = [.. keyNames.Cast<object>()];

        if (UseAutoValidation)
        {
            int modifierCount = _pressedKeys.Count(IsModifierKey);
            int nonModifierCount = _pressedKeys.Count(k => !IsModifierKey(k));

            if (modifierCount >= 1 && modifierCount <= 4 && nonModifierCount == 1)
            {
                shortcut.IsError = false;
                shortcut.IsWarning = false;
                shortcut.IsInfo = true;
                contentDialog.IsPrimaryButtonEnabled = true;
            }
            else if (modifierCount == 0 && nonModifierCount == 1)
            {
                shortcut.IsInfo = false;
                shortcut.IsError = false;
                shortcut.IsWarning = true;
                contentDialog.IsPrimaryButtonEnabled = true;
            }
            else
            {
                shortcut.IsError = true;
                shortcut.IsInfo = false;
                shortcut.IsWarning = false;
                contentDialog.IsPrimaryButtonEnabled = false;
            }
        }
        else
        {
            ValidateShortcut?.Invoke(
                this,
                new ShortcutValidationEventArgs
                {
                    KeysInfo = keyNames.AsReadOnly(),
                    ContentDialog = contentDialog,
                }
            );
        }

        e.Handled = true;
    }

    public void UpdatePreviewKeys()
    {
        Keys = shortcut?.Keys!;
    }

    public void CanCloseContentDialog(bool canClose)
    {
        canCloseDialog = canClose;
    }

    public void CloseContentDialog()
    {
        canCloseDialog = true;
        contentDialog?.Hide();
    }

    private void OnKeyUp(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key == VirtualKey.LeftWindows || e.Key == VirtualKey.RightWindows)
        {
            _windowsKeyPressed = false;
        }

        _pressedKeys.Remove(e.Key);
        _keyOrder.Remove(e.Key); // also remove from ordered list
        e.Handled = true;
    }

    private bool IsModifierKey(VirtualKey key)
    {
        return key
            is VirtualKey.Control
                or VirtualKey.Shift
                or VirtualKey.Menu
                or VirtualKey.LeftWindows
                or VirtualKey.RightWindows;
    }

    private string GetKeyName(VirtualKey key)
    {
        // Use user-provided function if available
        if (KeyNameProvider is not null)
        {
            return KeyNameProvider(key);
        }

        // fallback to default
        return key switch
        {
            VirtualKey.Control => "Ctrl",
            VirtualKey.LeftControl => "Left Ctrl",
            VirtualKey.RightControl => "Right Ctrl",
            VirtualKey.Shift => "Shift",
            VirtualKey.LeftShift => "Left Shift",
            VirtualKey.RightShift => "Right Shift",
            VirtualKey.Menu => "Alt",
            VirtualKey.LeftMenu => "Left Alt",
            VirtualKey.RightMenu => "Right Alt",
            VirtualKey.LeftWindows or VirtualKey.RightWindows => "Win",
            VirtualKey.CapitalLock => "CapsLock",
            VirtualKey.NumberKeyLock => "NumLock",
            VirtualKey.Decimal => ".",
            VirtualKey.Scroll => "ScrollLock",
            VirtualKey.NumberPad0 => "Num0",
            VirtualKey.NumberPad1 => "Num1",
            VirtualKey.NumberPad2 => "Num2",
            VirtualKey.NumberPad3 => "Num3",
            VirtualKey.NumberPad4 => "Num4",
            VirtualKey.NumberPad5 => "Num5",
            VirtualKey.NumberPad6 => "Num6",
            VirtualKey.NumberPad7 => "Num7",
            VirtualKey.NumberPad8 => "Num8",
            VirtualKey.NumberPad9 => "Num9",
            VirtualKey.Number0 => "0",
            VirtualKey.Number1 => "1",
            VirtualKey.Number2 => "2",
            VirtualKey.Number3 => "3",
            VirtualKey.Number4 => "4",
            VirtualKey.Number5 => "5",
            VirtualKey.Number6 => "6",
            VirtualKey.Number7 => "7",
            VirtualKey.Number8 => "8",
            VirtualKey.Number9 => "9",
            (VirtualKey)191 => "/",
            (VirtualKey)192 => "`",
            (VirtualKey)189 => "-",
            (VirtualKey)187 => "=",
            (VirtualKey)219 => "[",
            (VirtualKey)221 => "]",
            (VirtualKey)220 => "\\",
            (VirtualKey)222 => "'",
            (VirtualKey)186 => ";",
            (VirtualKey)188 => ",",
            (VirtualKey)190 => ".",
            (VirtualKey)226 => "\\",
            (VirtualKey)173 => "Volume Mute",
            (VirtualKey)174 => "Volume Down",
            (VirtualKey)175 => "Volume Up",
            _ => key.ToString(),
        };
    }
}
