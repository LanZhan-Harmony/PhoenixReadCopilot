using System.ComponentModel;
using System.Drawing.Text;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PhoenixReadCopilot.Core.Contracts.Services;
using PhoenixReadCopilot.Core.Enums;
using PhoenixReadCopilot.Core.Helpers;
using PhoenixReadCopilot.Core.Models.Reading;
using PhoenixReadCopilot.Strings;
using Windows.UI;

namespace PhoenixReadCopilot.ViewModels.View;

/// <summary>
/// 小说预设纸张主题配色项.
/// </summary>
internal sealed class NovelThemeOption(
    NovelThemePreset preset,
    Color backgroundColor,
    Color foregroundColor
)
{
    public NovelThemePreset Preset { get; } = preset;
    public Color BackgroundColor { get; } = backgroundColor;
    public Color ForegroundColor { get; } = foregroundColor;
    public string Name => Converters.Converter.NovelThemePresetToText(Preset);
}

/// <summary>
/// 小说阅读设置视图模型（支持全局默认与单书覆盖）.
/// </summary>
internal sealed partial class NovelSettingsViewModel : ViewModelBase, IDisposable
{
    private readonly ISettingsService _settingsService;
    private readonly INovelStoreService _novelStoreService;
    private readonly Debouncer _saveBookDebouncer;

    private string _novelId = string.Empty;
    private NovelReaderSettings? _bookSettings;
    private bool _isSwitchingSource;

    public static List<NovelReaderMode> ReaderModes { get; } =
    [NovelReaderMode.Paged, NovelReaderMode.Scroll];

    public static List<NovelColumnLayout> ColumnLayouts { get; } =
    [NovelColumnLayout.Auto, NovelColumnLayout.Single, NovelColumnLayout.Double];

    public static List<NovelPageTransition> PageTransitions { get; } =
    [NovelPageTransition.Slide, NovelPageTransition.Fade, NovelPageTransition.None];

    public static List<NovelTextAlignment> TextAlignments { get; } =
    [NovelTextAlignment.Justify, NovelTextAlignment.Left];

    public static List<NovelThemeOption> ThemePresets { get; } =
    [
        new(
            NovelThemePreset.System,
            Color.FromArgb(0, 0, 0, 0),
            Color.FromArgb(255, 128, 128, 128)
        ),
        new(
            NovelThemePreset.Parchment,
            Color.FromArgb(255, 244, 236, 216),
            Color.FromArgb(255, 46, 38, 28)
        ),
        new(
            NovelThemePreset.Mint,
            Color.FromArgb(255, 204, 232, 207),
            Color.FromArgb(255, 31, 46, 34)
        ),
        new(
            NovelThemePreset.Sepia,
            Color.FromArgb(255, 233, 216, 189),
            Color.FromArgb(255, 58, 43, 28)
        ),
        new(
            NovelThemePreset.White,
            Color.FromArgb(255, 255, 255, 255),
            Color.FromArgb(255, 26, 26, 26)
        ),
        new(
            NovelThemePreset.Dark,
            Color.FromArgb(255, 30, 32, 34),
            Color.FromArgb(255, 208, 211, 214)
        ),
    ];

    public List<string> AvailableFonts { get; } = LoadAvailableFonts();

    [ObservableProperty]
    public partial bool UseGlobalSettings { get; set; } = true;

    [ObservableProperty]
    public partial NovelReaderSettings ActiveSettings { get; set; }

    [ObservableProperty]
    public partial Color CustomBackgroundColor { get; set; }

    [ObservableProperty]
    public partial Color CustomForegroundColor { get; set; }

    [ObservableProperty]
    public partial string SelectedFontOption { get; set; } = Resources.NovelFontDefault;

    public event EventHandler? LayoutChanged;
    public event EventHandler? ThemeChanged;
    public event EventHandler? BehaviorChanged;

    public NovelSettingsViewModel(
        ISettingsService settingsService,
        INovelStoreService novelStoreService
    )
    {
        _settingsService = settingsService;
        _novelStoreService = novelStoreService;
        _saveBookDebouncer = new Debouncer(TimeSpan.FromMilliseconds(400));

        ActiveSettings = _settingsService.Settings.GlobalNovelReaderSettings;
        SyncHelperPropertiesFromActive();
        Subscribe(ActiveSettings);
    }

    public async Task LoadForNovelAsync(
        string novelId,
        CancellationToken cancellationToken = default
    )
    {
        _novelId = novelId;
        _bookSettings = await _novelStoreService.GetBookSettingsAsync(novelId, cancellationToken);

        _isSwitchingSource = true;
        try
        {
            if (_bookSettings is { UseGlobalSettings: false })
            {
                UseGlobalSettings = false;
                SwitchActiveSettings(_bookSettings);
            }
            else
            {
                UseGlobalSettings = true;
                SwitchActiveSettings(_settingsService.Settings.GlobalNovelReaderSettings);
            }
        }
        finally
        {
            _isSwitchingSource = false;
        }

        LayoutChanged?.Invoke(this, EventArgs.Empty);
        ThemeChanged?.Invoke(this, EventArgs.Empty);
    }

    partial void OnUseGlobalSettingsChanged(bool value)
    {
        if (_isSwitchingSource)
        {
            return;
        }

        if (value)
        {
            if (_bookSettings is not null)
            {
                _bookSettings.UseGlobalSettings = true;
                _ = SaveBookSettingsAsync();
            }

            SwitchActiveSettings(_settingsService.Settings.GlobalNovelReaderSettings);
        }
        else
        {
            _bookSettings = _settingsService.Settings.GlobalNovelReaderSettings.Clone();
            _bookSettings.UseGlobalSettings = false;
            SwitchActiveSettings(_bookSettings);
            _ = SaveBookSettingsAsync();
        }

        LayoutChanged?.Invoke(this, EventArgs.Empty);
        ThemeChanged?.Invoke(this, EventArgs.Empty);
        BehaviorChanged?.Invoke(this, EventArgs.Empty);
    }

    partial void OnSelectedFontOptionChanged(string value)
    {
        if (_isSwitchingSource)
        {
            return;
        }

        string mapped =
            string.IsNullOrWhiteSpace(value) || value == Resources.NovelFontDefault
                ? string.Empty
                : value;
        if (!string.Equals(ActiveSettings.FontFamily, mapped, StringComparison.Ordinal))
        {
            ActiveSettings.FontFamily = mapped;
        }
    }

    partial void OnCustomBackgroundColorChanged(Color value)
    {
        if (_isSwitchingSource)
        {
            return;
        }

        uint argb = ToArgb(value);
        if (ActiveSettings.CustomBackgroundColor != argb)
        {
            ActiveSettings.ThemePreset = NovelThemePreset.Custom;
            ActiveSettings.UseCustomTheme = true;
            ActiveSettings.CustomBackgroundColor = argb;
        }
    }

    partial void OnCustomForegroundColorChanged(Color value)
    {
        if (_isSwitchingSource)
        {
            return;
        }

        uint argb = ToArgb(value);
        if (ActiveSettings.CustomForegroundColor != argb)
        {
            ActiveSettings.ThemePreset = NovelThemePreset.Custom;
            ActiveSettings.UseCustomTheme = true;
            ActiveSettings.CustomForegroundColor = argb;
        }
    }

    [RelayCommand]
    private void SelectThemePreset(NovelThemePreset preset)
    {
        if (preset == NovelThemePreset.System)
        {
            _isSwitchingSource = true;
            try
            {
                ActiveSettings.UseCustomTheme = false;
                ActiveSettings.ThemePreset = NovelThemePreset.System;
                ActiveSettings.CustomBackgroundColor = 0x00000000;
                CustomBackgroundColor = Color.FromArgb(0, 0, 0, 0);
            }
            finally
            {
                _isSwitchingSource = false;
            }

            PersistActiveSettings();
            ThemeChanged?.Invoke(this, EventArgs.Empty);
            return;
        }

        NovelThemeOption? option = ThemePresets.FirstOrDefault(p => p.Preset == preset);
        if (option is null)
        {
            return;
        }

        _isSwitchingSource = true;
        try
        {
            ActiveSettings.ThemePreset = preset;
            ActiveSettings.UseCustomTheme = true;
            ActiveSettings.CustomBackgroundColor = ToArgb(option.BackgroundColor);
            ActiveSettings.CustomForegroundColor = ToArgb(option.ForegroundColor);
            CustomBackgroundColor = option.BackgroundColor;
            CustomForegroundColor = option.ForegroundColor;
        }
        finally
        {
            _isSwitchingSource = false;
        }

        PersistActiveSettings();
        ThemeChanged?.Invoke(this, EventArgs.Empty);
    }

    [RelayCommand]
    private void ResetToDefaults()
    {
        NovelReaderSettings defaults = new();
        _isSwitchingSource = true;
        try
        {
            ActiveSettings.Mode = defaults.Mode;
            ActiveSettings.ColumnLayout = defaults.ColumnLayout;
            ActiveSettings.PageTransition = defaults.PageTransition;
            ActiveSettings.TextAlignment = defaults.TextAlignment;
            ActiveSettings.FontFamily = defaults.FontFamily;
            ActiveSettings.FontSize = defaults.FontSize;
            ActiveSettings.IsBold = defaults.IsBold;
            ActiveSettings.LineHeightMultiplier = defaults.LineHeightMultiplier;
            ActiveSettings.ParagraphSpacing = defaults.ParagraphSpacing;
            ActiveSettings.FirstLineIndentChars = defaults.FirstLineIndentChars;
            ActiveSettings.HorizontalPadding = defaults.HorizontalPadding;
            ActiveSettings.VerticalPadding = defaults.VerticalPadding;
            ActiveSettings.MaxColumnWidth = defaults.MaxColumnWidth;
            ActiveSettings.ColumnGap = defaults.ColumnGap;
            ActiveSettings.UseCustomTheme = defaults.UseCustomTheme;
            ActiveSettings.ThemePreset = defaults.ThemePreset;
            ActiveSettings.CustomBackgroundColor = defaults.CustomBackgroundColor;
            ActiveSettings.CustomForegroundColor = defaults.CustomForegroundColor;
            ActiveSettings.ClickToTurnPage = defaults.ClickToTurnPage;
            ActiveSettings.WheelToTurnPage = defaults.WheelToTurnPage;
            ActiveSettings.ShowBottomNavButtons = defaults.ShowBottomNavButtons;
            ActiveSettings.ShowBottomChapterTitle = defaults.ShowBottomChapterTitle;
            SyncHelperPropertiesFromActive();
        }
        finally
        {
            _isSwitchingSource = false;
        }

        PersistActiveSettings();
        LayoutChanged?.Invoke(this, EventArgs.Empty);
        ThemeChanged?.Invoke(this, EventArgs.Empty);
        BehaviorChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// 解析当前有效的前景与背景色（非自定义主题时返回 null，由控件回退 ThemeResource）.
    /// </summary>
    public (Color Background, Color Foreground)? ResolveCustomColors()
    {
        if (!ActiveSettings.UseCustomTheme || ActiveSettings.ThemePreset == NovelThemePreset.System)
        {
            return null;
        }

        if (
            ActiveSettings.ThemePreset != NovelThemePreset.Custom
            && ThemePresets.FirstOrDefault(p => p.Preset == ActiveSettings.ThemePreset)
                is { } preset
        )
        {
            return (preset.BackgroundColor, preset.ForegroundColor);
        }

        return (
            Converters.Converter.ArgbUintToColor(ActiveSettings.CustomBackgroundColor),
            Converters.Converter.ArgbUintToColor(ActiveSettings.CustomForegroundColor)
        );
    }

    private void SwitchActiveSettings(NovelReaderSettings next)
    {
        Unsubscribe(ActiveSettings);
        ActiveSettings = next;
        SyncHelperPropertiesFromActive();
        Subscribe(next);
    }

    private void SyncHelperPropertiesFromActive()
    {
        SelectedFontOption = string.IsNullOrWhiteSpace(ActiveSettings.FontFamily)
            ? Resources.NovelFontDefault
            : ActiveSettings.FontFamily;
        CustomBackgroundColor = Converters.Converter.ArgbUintToColor(
            ActiveSettings.CustomBackgroundColor
        );
        CustomForegroundColor = Converters.Converter.ArgbUintToColor(
            ActiveSettings.CustomForegroundColor
        );
    }

    private void Subscribe(NovelReaderSettings settings) =>
        settings.PropertyChanged += OnActiveSettingsPropertyChanged;

    private void Unsubscribe(NovelReaderSettings settings) =>
        settings.PropertyChanged -= OnActiveSettingsPropertyChanged;

    private void OnActiveSettingsPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (_isSwitchingSource)
        {
            return;
        }

        PersistActiveSettings();
        switch (e.PropertyName)
        {
            case nameof(NovelReaderSettings.UseCustomTheme):
            case nameof(NovelReaderSettings.ThemePreset):
            case nameof(NovelReaderSettings.CustomBackgroundColor):
            case nameof(NovelReaderSettings.CustomForegroundColor):
                ThemeChanged?.Invoke(this, EventArgs.Empty);
                break;
            case nameof(NovelReaderSettings.PageTransition):
            case nameof(NovelReaderSettings.ClickToTurnPage):
            case nameof(NovelReaderSettings.WheelToTurnPage):
            case nameof(NovelReaderSettings.ShowBottomNavButtons):
            case nameof(NovelReaderSettings.ShowBottomChapterTitle):
                BehaviorChanged?.Invoke(this, EventArgs.Empty);
                break;
            default:
                LayoutChanged?.Invoke(this, EventArgs.Empty);
                break;
        }
    }

    private void PersistActiveSettings()
    {
        if (UseGlobalSettings)
        {
            _ = _settingsService.SaveToDiskAsync();
        }
        else if (!string.IsNullOrWhiteSpace(_novelId))
        {
            _ = SaveBookSettingsAsync();
        }
    }

    private Task SaveBookSettingsAsync()
    {
        if (string.IsNullOrWhiteSpace(_novelId) || _bookSettings is null)
        {
            return Task.CompletedTask;
        }

        string id = _novelId;
        NovelReaderSettings snapshot = _bookSettings.Clone();
        return _saveBookDebouncer.RunAsync(() =>
            _novelStoreService.SaveBookSettingsAsync(id, snapshot)
        );
    }

    private static uint ToArgb(Color c) =>
        ((uint)c.A << 24) | ((uint)c.R << 16) | ((uint)c.G << 8) | c.B;

    private static List<string> LoadAvailableFonts()
    {
        List<string> list = [Resources.NovelFontDefault];
        HashSet<string> seen = [with(StringComparer.OrdinalIgnoreCase)];
        seen.Add(Resources.NovelFontDefault);

        try
        {
            using InstalledFontCollection fonts = new();
            foreach (System.Drawing.FontFamily family in fonts.Families)
            {
                string name = family.Name?.Trim() ?? string.Empty;
                if (name.Length > 0 && seen.Add(name))
                {
                    list.Add(name);
                }
            }
        }
        catch
        {
            string[] fallback =
            [
                "Microsoft YaHei UI",
                "Microsoft YaHei",
                "SimSun",
                "KaiTi",
                "FangSong",
                "SimHei",
                "DengXian",
            ];
            foreach (string f in fallback)
            {
                if (seen.Add(f))
                {
                    list.Add(f);
                }
            }
        }

        return list;
    }

    public void Dispose()
    {
        Unsubscribe(ActiveSettings);
        _saveBookDebouncer.Dispose();
    }
}
