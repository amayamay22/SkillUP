using System.Text.Json;
using System.Text.Json.Serialization;
using Avalonia;
using Avalonia.Styling;

namespace SkillUp.Services;

/// <summary>
/// Настройки приложения. Локально в %AppData%\SkillUp\settings.json (System.Text.Json, без пакетов).
/// НЕ меняет схему БД. Тема + размер текста + другие рабочие функции.
/// </summary>
public sealed class SettingsService
{
    public static SettingsService Instance { get; } = new();

    private readonly string _path;

    public AppSettings Settings { get; private set; } = new();

    /// <summary>Событие изменения настроек.</summary>
    public event Action? Changed;

    private SettingsService()
    {
        var folder = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "SkillUp");
        Directory.CreateDirectory(folder);
        _path = Path.Combine(folder, "settings.json");
        Load();
    }

    public void Load()
    {
        try
        {
            if (File.Exists(_path))
            {
                var json = File.ReadAllText(_path);
                Settings = JsonSerializer.Deserialize<AppSettings>(json) ?? new AppSettings();
            }
        }
        catch
        {
            // повреждённый файл не ломает приложение — используем значения по умолчанию
            Settings = new AppSettings();
        }
        Sanitize();
    }

    public void Save()
    {
        try
        {
            var json = JsonSerializer.Serialize(Settings, new JsonSerializerOptions { WriteIndented = true });
            File.WriteAllText(_path, json);
        }
        catch { /* сохранение настроек не критично */ }
    }

    /// <summary>Изменить настройку, сохранить, применить, уведомить.</summary>
    public void Update(Action<AppSettings> mutate)
    {
        mutate(Settings);
        Sanitize();
        Save();
        Apply();
        Changed?.Invoke();
    }

    /// <summary>Применить тему + акцент.</summary>
    public void Apply()
    {
        var app = Application.Current;
        if (app is null) return;

        app.RequestedThemeVariant = Settings.ThemeMode switch
        {
            "Light" => ThemeVariant.Light,
            "Dark" => ThemeVariant.Dark,
            _ => ThemeVariant.Default, // "System"
        };

        // Акцент (если задан пользователем)
        if (!string.IsNullOrWhiteSpace(Settings.AccentColor))
        {
            try
            {
                var color = Avalonia.Media.Color.Parse(Settings.AccentColor);
                var brush = new Avalonia.Media.SolidColorBrush(color);
                app.Resources["Accent"] = brush;
                app.Resources["AccentHover"] = brush;
                // Полупрозрачные оттенки акцента (формат Avalonia — #AARRGGBB).
                app.Resources["AccentSoft"] = new Avalonia.Media.SolidColorBrush(
                    Avalonia.Media.Color.FromArgb(0x26, color.R, color.G, color.B));
                app.Resources["AccentLine"] = new Avalonia.Media.SolidColorBrush(
                    Avalonia.Media.Color.FromArgb(0x59, color.R, color.G, color.B));
            }
            catch { /* неверный цвет — оставляем тему */ }
        }
    }

    private void Sanitize()
    {
        if (Settings.FontScale < 0.8) Settings.FontScale = 0.8;
        if (Settings.FontScale > 1.6) Settings.FontScale = 1.6;
        if (string.IsNullOrWhiteSpace(Settings.ThemeMode)) Settings.ThemeMode = "Dark";
    }
}

/// <summary>Параметры приложения (сохраняются локально).</summary>
public sealed class AppSettings
{
    /// <summary>"Dark" | "Light" | "System".</summary>
    [JsonPropertyName("themeMode")]
    public string ThemeMode { get; set; } = "Dark";

    /// <summary>Множитель размера текста (0.8–1.6).</summary>
    [JsonPropertyName("fontScale")]
    public double FontScale { get; set; } = 1.0;

    /// <summary>Показывать боковую панель.</summary>
    [JsonPropertyName("showSidebar")]
    public bool ShowSidebar { get; set; } = true;

    /// <summary>Уменьшить анимации (длительность переходов = 0).</summary>
    [JsonPropertyName("reduceMotion")]
    public bool ReduceMotion { get; set; } = false;

    /// <summary>Пользовательский акцентный цвет (hex, напр. #6366F1). Пусто = из темы.</summary>
    [JsonPropertyName("accentColor")]
    public string AccentColor { get; set; } = string.Empty;
}
