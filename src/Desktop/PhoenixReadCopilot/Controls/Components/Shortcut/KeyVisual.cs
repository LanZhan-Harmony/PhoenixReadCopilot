using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Markup;
using Microsoft.UI.Xaml.Media;
using Windows.System;
using Symbol = FluentIcons.Common.Symbol;

namespace PhoenixReadCopilot.Controls.Components;

[TemplatePart(Name = KeyPresenter, Type = typeof(ContentPresenter))]
[TemplateVisualState(Name = "Normal", GroupName = "CommonStates")]
[TemplateVisualState(Name = "Disabled", GroupName = "CommonStates")]
[TemplateVisualState(Name = "Default", GroupName = "StateStates")]
[TemplateVisualState(Name = "Error", GroupName = "StateStates")]
public sealed partial class KeyVisual : Control
{
    private const string KeyPresenter = "KeyPresenter";
    private const double SmallIconSize = 12;

    private ContentPresenter? _keyPresenter;

    public object? Content
    {
        get => GetValue(ContentProperty);
        set => SetValue(ContentProperty, value);
    }

    public static readonly DependencyProperty ContentProperty = DependencyProperty.Register(
        nameof(Content),
        typeof(object),
        typeof(KeyVisual),
        new PropertyMetadata(null, OnContentChanged)
    );

    public bool IsError
    {
        get => (bool)GetValue(IsErrorProperty);
        set => SetValue(IsErrorProperty, value);
    }

    public static readonly DependencyProperty IsErrorProperty = DependencyProperty.Register(
        nameof(IsError),
        typeof(bool),
        typeof(KeyVisual),
        new PropertyMetadata(false, OnIsErrorChanged)
    );

    public KeyVisual()
    {
        DefaultStyleKey = typeof(KeyVisual);
        Style = GetSmallStyle("SmallTextKeyVisualStyle");
    }

    protected override void OnApplyTemplate()
    {
        IsEnabledChanged -= KeyVisual_IsEnabledChanged;
        _keyPresenter = GetTemplateChild(KeyPresenter) as ContentPresenter;
        Update();
        SetEnabledState();
        SetErrorState();
        IsEnabledChanged += KeyVisual_IsEnabledChanged;
        base.OnApplyTemplate();
    }

    private static void OnContentChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        ((KeyVisual)d).Update();
    }

    private static void OnIsErrorChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        ((KeyVisual)d).SetErrorState();
    }

    private void Update()
    {
        if (_keyPresenter is null || Content is null)
        {
            return;
        }

        VirtualKey key = VirtualKey.None;
        string? keyName = null;

        if (Content is string strContent)
        {
            key = GetVirtualKeyFromString(strContent);
            keyName = strContent;
        }
        else if (Content is KeyVisualInfo keyVisualInfo)
        {
            key = keyVisualInfo.Key ?? VirtualKey.None;
            keyName = keyVisualInfo.KeyName;
        }

        if (TryGetIconForKey((int)key, out object? iconContent))
        {
            Style = GetSmallStyle("SmallIconKeyVisualStyle");
            _keyPresenter.Content = iconContent;
        }
        else
        {
            Style = GetSmallStyle("SmallTextKeyVisualStyle");
            _keyPresenter.Content = keyName;
        }
    }

    private static bool TryGetIconForKey(int keyCode, out object? content)
    {
        content = null;

        switch (keyCode)
        {
            case 13: // Enter
                content = CreateSymbolIcon(Symbol.ArrowEnterLeft);
                return true;
            case 8: // Backspace
                content = CreateSymbolIcon(Symbol.Backspace);
                return true;
            case 16:
            case 160:
            case 161: // Shift
                content = CreateSymbolIcon(Symbol.KeyboardShift);
                return true;
            case 38: // Up
                content = CreateSymbolIcon(Symbol.ChevronUp);
                return true;
            case 40: // Down
                content = CreateSymbolIcon(Symbol.ChevronDown);
                return true;
            case 37: // Left
                content = CreateSymbolIcon(Symbol.ChevronLeft);
                return true;
            case 39: // Right
                content = CreateSymbolIcon(Symbol.ChevronRight);
                return true;
            case 91:
            case 92: // Windows
                Geometry geometry = (Geometry)
                    XamlBindingHelper.ConvertValue(
                        typeof(Geometry),
                        "M683 1229H0V546h683v683zm819 0H819V546h683v683zm-819 819H0v-683h683v683zm819 0H819v-683h683v683z"
                    );
                content = new Viewbox
                {
                    Child = new PathIcon { Data = geometry },
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center,
                    Width = SmallIconSize,
                    Height = SmallIconSize,
                };
                return true;
            default:
                return false;
        }
    }

    private static FluentIcons.WinUI.SymbolIcon CreateSymbolIcon(Symbol symbol)
    {
        return new FluentIcons.WinUI.SymbolIcon { Symbol = symbol, FontSize = SmallIconSize };
    }

    private static VirtualKey GetVirtualKeyFromString(string keyName)
    {
        return keyName switch
        {
            "Ctrl" => VirtualKey.Control,
            "Alt" => VirtualKey.Menu,
            "Shift" => VirtualKey.Shift,
            "Win" => VirtualKey.LeftWindows,
            _ => Enum.TryParse<VirtualKey>(keyName, out VirtualKey vk) ? vk : VirtualKey.None,
        };
    }

    private static Style? GetSmallStyle(string resourceKey)
    {
        return Application.Current.Resources.TryGetValue(resourceKey, out object? value)
            ? value as Style
            : null;
    }

    private void KeyVisual_IsEnabledChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        SetEnabledState();
    }

    private void SetErrorState()
    {
        VisualStateManager.GoToState(this, IsError ? "Error" : "Default", true);
    }

    private void SetEnabledState()
    {
        VisualStateManager.GoToState(this, IsEnabled ? "Normal" : "Disabled", true);
    }
}
