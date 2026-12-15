using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SkillUp.Controls;
using SkillUp.Services;

namespace SkillUp.ViewModels;

/// <summary>
/// Настройки. Тема (тёмная/светлая/системная), размер текста, боковая панель, уменьшить анимации, акцент.
/// Сохраняется локально; схему БД не меняет. Всё рабочее (нет кнопок «в никуда»).
/// </summary>
public partial class SettingsViewModel : ViewModelBase
{
    public string Heading => "Настройки";

    private readonly SettingsService _settings = SettingsService.Instance;

    [ObservableProperty] private string _themeMode;
    [ObservableProperty] private double _fontScale;
    [ObservableProperty] private bool _showSidebar;
    [ObservableProperty] private bool _reduceMotion;
    [ObservableProperty] private string _accentColor;
    [ObservableProperty] private Color _accentColorValue;

    private bool _syncingAccent;

    public string[] ThemeModes { get; } = { "Dark", "Light", "System" };

    public bool IsDarkTheme => ThemeMode == "Dark";
    public bool IsLightTheme => ThemeMode == "Light";
    public bool IsSystemTheme => ThemeMode == "System";
    public string ThemeModeLabel => ThemeMode switch
    {
        "Dark" => "Тёмная",
        "Light" => "Светлая",
        _ => "Системная",
    };

    /// <summary>Куда переключит кнопка темы (подпись и иконка).</summary>
    public string ThemeToggleLabel => _settings.IsEffectiveDark ? "Светлая тема" : "Тёмная тема";
    public Geometry ThemeToggleIcon => _settings.IsEffectiveDark ? VectorIcons.Sun : VectorIcons.Moon;

    /// <summary>Пресеты размера текста.</summary>
    public double[] FontPresets { get; } = { 0.9, 1.0, 1.15, 1.3 };

    public string FontScaleLabel => $"{FontScale * 100:0}%";

    public SettingsViewModel()
    {
        _themeMode = _settings.Settings.ThemeMode;
        _fontScale = _settings.Settings.FontScale;
        _showSidebar = _settings.Settings.ShowSidebar;
        _reduceMotion = _settings.Settings.ReduceMotion;
        _accentColor = _settings.Settings.AccentColor;
        _accentColorValue = ParseColor(_accentColor, Color.Parse("#6366F1"));
        _settings.Changed += OnSettingsChanged;
    }

    private static Color ParseColor(string? value, Color fallback)
    {
        if (!string.IsNullOrWhiteSpace(value))
        {
            try { return Color.Parse(value); } catch { /* invalid */ }
        }
        return fallback;
    }

    private void OnSettingsChanged()
    {
        var s = _settings.Settings;
        ThemeMode = s.ThemeMode;
        FontScale = s.FontScale;
        ShowSidebar = s.ShowSidebar;
        ReduceMotion = s.ReduceMotion;
        AccentColor = s.AccentColor;
        SyncAccentValueFromString(s.AccentColor);
        RaiseThemeStateChanged();
    }

    private void RaiseThemeStateChanged()
    {
        OnPropertyChanged(nameof(IsDarkTheme));
        OnPropertyChanged(nameof(IsLightTheme));
        OnPropertyChanged(nameof(IsSystemTheme));
        OnPropertyChanged(nameof(ThemeModeLabel));
        OnPropertyChanged(nameof(ThemeToggleLabel));
        OnPropertyChanged(nameof(ThemeToggleIcon));
    }

    partial void OnThemeModeChanged(string value) => RaiseThemeStateChanged();

    private void SyncAccentValueFromString(string? accent)
    {
        if (_syncingAccent) return;
        _syncingAccent = true;
        try { AccentColorValue = ParseColor(accent, Color.Parse("#6366F1")); }
        finally { _syncingAccent = false; }
    }

    // ---- тема ----
    [RelayCommand] private void SetTheme(string mode) => _settings.Update(s => s.ThemeMode = mode);
    [RelayCommand] private void DarkTheme() => SetTheme("Dark");
    [RelayCommand] private void LightTheme() => SetTheme("Light");
    [RelayCommand] private void SystemTheme() => SetTheme("System");
    [RelayCommand] private void ToggleTheme() => _settings.ToggleLightDark();

    // ---- размер текста ----
    // Принимаем object: XAML передаёт CommandParameter как строку ("0.9"), не double. Парсим культурно-независимо.
    [RelayCommand] private void SetFontScale(object? value)
    {
        double scale = value switch
        {
            double d => d,
            float f => f,
            int i => i,
            string s when System.Double.TryParse(s.Replace(',', '.'), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var p) => p,
            _ => 1.0,
        };
        _settings.Update(s => s.FontScale = scale);
    }
    [RelayCommand] private void FontSmaller() => _settings.Update(s => s.FontScale = System.Math.Max(0.8, s.FontScale - 0.1));
    [RelayCommand] private void FontBigger() => _settings.Update(s => s.FontScale = System.Math.Min(1.6, s.FontScale + 0.1));
    [RelayCommand] private void FontReset() => SetFontScale(1.0);

    // ---- другие функции ----
    [RelayCommand] private void ToggleSidebar() => _settings.Update(s => s.ShowSidebar = !s.ShowSidebar);
    [RelayCommand] private void ToggleReduceMotion() => _settings.Update(s => s.ReduceMotion = !s.ReduceMotion);
    [RelayCommand] private void SetAccent(string color) => _settings.Update(s => s.AccentColor = color?.Trim() ?? string.Empty);
    [RelayCommand] private void ResetAccent() => SetAccent(string.Empty);

    /// <summary>Выбор любого цвета в палитре (ColorPicker) -> сохранить как hex-акцент.</summary>
    partial void OnAccentColorValueChanged(Color value)
    {
        if (_syncingAccent) return;

        var hex = value.ToString(); // #AARRGGBB / #RRGGBB, Color.Parse это понимает
        _settings.Update(s => s.AccentColor = hex);
    }

    /// <summary>Сбросить все настройки к значениям по умолчанию.</summary>
    [RelayCommand]
    private void ResetAll() => _settings.Update(s =>
    {
        s.ThemeMode = "Dark";
        s.FontScale = 1.0;
        s.ShowSidebar = true;
        s.ReduceMotion = false;
        s.AccentColor = string.Empty;
    });

    partial void OnFontScaleChanged(double value) => OnPropertyChanged(nameof(FontScaleLabel));
}
