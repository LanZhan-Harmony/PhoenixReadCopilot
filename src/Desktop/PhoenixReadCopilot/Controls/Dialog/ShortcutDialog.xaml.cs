using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using PhoenixReadCopilot.Controls.Components;
using Windows.System;

namespace PhoenixReadCopilot.Controls.Dialog;

/// <summary>
/// 快捷键录制对话框.
/// </summary>
internal sealed partial class ShortcutDialog : ContentDialog
{
    private readonly HashSet<VirtualKey> _pressedKeys = [];
    private readonly List<VirtualKey> _keyOrder = [];
    private List<object> _defaultKeys = [];
    private bool _windowsKeyPressed;
    private bool _canCloseDialog;

    public event EventHandler<ContentDialogButtonClickEventArgs>? DialogCloseButtonClick;
    public event EventHandler<ContentDialogButtonClickEventArgs>? DialogPrimaryButtonClick;
    public event EventHandler<ContentDialogButtonClickEventArgs>? DialogSecondaryButtonClick;
    public event EventHandler<ContentDialogOpenedEventArgs>? DialogOpened;
    public event EventHandler<ContentDialogClosedEventArgs>? DialogClosed;
    public event EventHandler<ContentDialogClosingEventArgs>? DialogClosing;
    public event EventHandler<ShortcutValidationEventArgs>? ValidateShortcut;

    public Func<VirtualKey, string>? KeyNameProvider { get; set; }

    public bool UseAutoValidation { get; set; } = true;

    /// <summary>
    /// 弹窗内按键区域上方的提示内容.
    /// </summary>
    public object? Header
    {
        get => GetValue(HeaderProperty);
        set => SetValue(HeaderProperty, value);
    }

    public static readonly DependencyProperty HeaderProperty = DependencyProperty.Register(
        nameof(Header),
        typeof(object),
        typeof(ShortcutDialog),
        new PropertyMetadata(Strings.Resources.BaseShortcutTitle)
    );

    public DataTemplate? HeaderTemplate
    {
        get => (DataTemplate?)GetValue(HeaderTemplateProperty);
        set => SetValue(HeaderTemplateProperty, value);
    }

    public static readonly DependencyProperty HeaderTemplateProperty = DependencyProperty.Register(
        nameof(HeaderTemplate),
        typeof(DataTemplate),
        typeof(ShortcutDialog),
        new PropertyMetadata(null)
    );

    public Thickness KeysMargin
    {
        get => (Thickness)GetValue(KeysMarginProperty);
        set => SetValue(KeysMarginProperty, value);
    }

    public static readonly DependencyProperty KeysMarginProperty = DependencyProperty.Register(
        nameof(KeysMargin),
        typeof(Thickness),
        typeof(ShortcutDialog),
        new PropertyMetadata(new Thickness(0, 24, 0, 24))
    );

    public List<object> PreviewKeys
    {
        get => (List<object>)GetValue(PreviewKeysProperty);
        set => SetValue(PreviewKeysProperty, value);
    }

    public static readonly DependencyProperty PreviewKeysProperty = DependencyProperty.Register(
        nameof(PreviewKeys),
        typeof(List<object>),
        typeof(ShortcutDialog),
        new PropertyMetadata(null, (d, _) => ((ShortcutDialog)d).ScheduleUpdateKeyVisualErrors())
    );

    public bool IsError
    {
        get => (bool)GetValue(IsErrorProperty);
        set => SetValue(IsErrorProperty, value);
    }

    public static readonly DependencyProperty IsErrorProperty = DependencyProperty.Register(
        nameof(IsError),
        typeof(bool),
        typeof(ShortcutDialog),
        new PropertyMetadata(false, (d, _) => ((ShortcutDialog)d).ScheduleUpdateKeyVisualErrors())
    );

    public string? ErrorTitle
    {
        get => (string?)GetValue(ErrorTitleProperty);
        set => SetValue(ErrorTitleProperty, value);
    }

    public static readonly DependencyProperty ErrorTitleProperty = DependencyProperty.Register(
        nameof(ErrorTitle),
        typeof(string),
        typeof(ShortcutDialog),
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
        typeof(ShortcutDialog),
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
        typeof(ShortcutDialog),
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
        typeof(ShortcutDialog),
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
        typeof(ShortcutDialog),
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
        typeof(ShortcutDialog),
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
        typeof(ShortcutDialog),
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
        typeof(ShortcutDialog),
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
        typeof(ShortcutDialog),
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
        typeof(ShortcutDialog),
        new PropertyMetadata(null)
    );

    public ShortcutDialog()
    {
        InitializeComponent();
    }

    public void AllowClose(bool canClose)
    {
        _canCloseDialog = canClose;
    }

    public void CloseDialog()
    {
        _canCloseDialog = true;
        Hide();
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        _defaultKeys = PreviewKeys;
        ScheduleUpdateKeyVisualErrors();
    }

    private void OnOpened(ContentDialog sender, ContentDialogOpenedEventArgs args)
    {
        KeyCaptureHost.Focus(FocusState.Programmatic);
        DialogOpened?.Invoke(this, args);
    }

    private void OnClosed(ContentDialog sender, ContentDialogClosedEventArgs args)
    {
        _pressedKeys.Clear();
        _keyOrder.Clear();
        _windowsKeyPressed = false;
        // UIElement 只能有一个父级，关闭时释放以便下次打开复用
        Header = null;
        Footer = null;
        DialogClosed?.Invoke(this, args);
    }

    private void OnClosing(ContentDialog sender, ContentDialogClosingEventArgs args)
    {
        args.Cancel = !_canCloseDialog;
        _canCloseDialog = false;
        DialogClosing?.Invoke(this, args);
    }

    private void OnPrimaryButtonClick(ContentDialog sender, ContentDialogButtonClickEventArgs args)
    {
        DialogPrimaryButtonClick?.Invoke(this, args);
    }

    private void OnSecondaryButtonClick(
        ContentDialog sender,
        ContentDialogButtonClickEventArgs args
    )
    {
        PreviewKeys = _defaultKeys;
        DialogSecondaryButtonClick?.Invoke(this, args);
    }

    private void OnCloseButtonClick(ContentDialog sender, ContentDialogButtonClickEventArgs args)
    {
        _canCloseDialog = true;
        DialogCloseButtonClick?.Invoke(this, args);
    }

    private void OnLostFocus(object sender, RoutedEventArgs e)
    {
        if (_windowsKeyPressed)
        {
            _pressedKeys.Clear();
            _keyOrder.Clear();
            _windowsKeyPressed = false;
        }
    }

    private void OnPreviewKeyDown(object sender, KeyRoutedEventArgs e)
    {
        VirtualKey key = e.Key;

        if (key is VirtualKey.LeftWindows or VirtualKey.RightWindows)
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
                .Select(k => new KeyVisualInfo { Key = k, KeyName = GetKeyName(k) }),
        ];
        PreviewKeys = [.. keyNames.Cast<object>()];

        if (UseAutoValidation)
        {
            int modifierCount = _pressedKeys.Count(IsModifierKey);
            int nonModifierCount = _pressedKeys.Count(k => !IsModifierKey(k));

            if (modifierCount is >= 1 and <= 4 && nonModifierCount == 1)
            {
                IsError = false;
                IsWarning = false;
                IsInfo = true;
                IsPrimaryButtonEnabled = true;
            }
            else if (modifierCount == 0 && nonModifierCount == 1)
            {
                IsInfo = false;
                IsError = false;
                IsWarning = true;
                IsPrimaryButtonEnabled = true;
            }
            else
            {
                IsError = true;
                IsInfo = false;
                IsWarning = false;
                IsPrimaryButtonEnabled = false;
            }
        }
        else
        {
            ValidateShortcut?.Invoke(
                this,
                new ShortcutValidationEventArgs
                {
                    KeysInfo = keyNames.AsReadOnly(),
                    ContentDialog = this,
                }
            );
        }

        // 禁用 PrimaryButton 时焦点可能丢失，延后到布局/禁用完成后将焦点拉回录制容器
        if (!IsPrimaryButtonEnabled)
        {
            DispatcherQueue?.TryEnqueue(() => KeyCaptureHost.Focus(FocusState.Programmatic));
        }

        e.Handled = true;
    }

    private void OnPreviewKeyUp(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key is VirtualKey.LeftWindows or VirtualKey.RightWindows)
        {
            _windowsKeyPressed = false;
        }

        _pressedKeys.Remove(e.Key);
        _keyOrder.Remove(e.Key);
        e.Handled = true;
    }

    private void ScheduleUpdateKeyVisualErrors()
    {
        if (KeysItemsControl is null)
        {
            return;
        }

        UpdateKeyVisualErrors();
        DispatcherQueue?.TryEnqueue(UpdateKeyVisualErrors);
    }

    private void UpdateKeyVisualErrors()
    {
        if (KeysItemsControl is null)
        {
            return;
        }

        int count = KeysItemsControl.Items.Count;
        for (int i = 0; i < count; i++)
        {
            DependencyObject? container = KeysItemsControl.ContainerFromIndex(i);
            if (FindKeyVisual(container) is KeyVisual keyVisual)
            {
                keyVisual.IsError = IsError;
            }
        }
    }

    private static KeyVisual? FindKeyVisual(DependencyObject? root)
    {
        if (root is null)
        {
            return null;
        }

        if (root is KeyVisual keyVisual)
        {
            return keyVisual;
        }

        int childCount = VisualTreeHelper.GetChildrenCount(root);
        for (int i = 0; i < childCount; i++)
        {
            if (FindKeyVisual(VisualTreeHelper.GetChild(root, i)) is KeyVisual found)
            {
                return found;
            }
        }

        return null;
    }

    private static bool IsModifierKey(VirtualKey key) =>
        key
            is VirtualKey.Control
                or VirtualKey.Shift
                or VirtualKey.Menu
                or VirtualKey.LeftWindows
                or VirtualKey.RightWindows;

    private string GetKeyName(VirtualKey key)
    {
        if (KeyNameProvider is not null)
        {
            return KeyNameProvider(key);
        }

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
