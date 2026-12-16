using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using Avalonia;
using Avalonia.Media;
using Avalonia.Styling;
using SkillUp.Controls;
using SukiUI;
using SukiUI.Models;

namespace SkillUp.Services;

/// <summary>
/// Настройки приложения. Локально в %AppData%\SkillUp\settings.json (System.Text.Json, без пакетов).
/// НЕ меняет схему БД. Тема + размер текста + другие рабочие функции.
/// </summary>
public sealed class SettingsService
{
    public static SettingsService Instance { get; } = new();

    private readonly string _path;
    private bool _themeHooked;

    public AppSettings Settings { get; private set; } = new();

    /// <summary>Какая тема реально отображается сейчас (с учётом режима «Системная»).</summary>
    public bool IsEffectiveDark
    {
        get
        {
            var variant = Application.Current?.ActualThemeVariant;
            if (variant == ThemeVariant.Dark) return true;
            if (variant == ThemeVariant.Light) return false;
            return Settings.ThemeMode != "Light";
        }
    }

    /// <summary>Переключить светлую тему на тёмную и наоборот.</summary>
    public void ToggleLightDark()
        => Update(s => s.ThemeMode = IsEffectiveDark ? "Light" : "Dark");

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
        ApplyEnvironmentOverrides();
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

    /// <summary>Применить тему + акцент (включая градиенты, свечения и тени).</summary>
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

        if (!_themeHooked)
        {
            _themeHooked = true;
            // Если выбрана системная тема и ОС переключает Dark/Light — пересчитываем палитру
            // и уведомляем подписчиков (например, кнопку темы на экране входа).
            app.ActualThemeVariantChanged += (_, _) =>
            {
                ApplyAccentResources(app);
                Changed?.Invoke();
            };
        }

        ApplyAccentResources(app);
    }

    /// <summary>
    /// Пересчитать все производные акцента и записать их в ресурсы приложения.
    /// DynamicResource на градиенты/свечения/тени обновится автоматически.
    /// </summary>
    private void ApplyAccentResources(Application app)
    {
        var isDark = IsEffectiveDark;

        // Если пользовательский акцент не задан (или некорректен) — берём акцент текущей темы.
        var accent = isDark ? Color.Parse("#6366F1") : Color.Parse("#5457EE");
        if (!string.IsNullOrWhiteSpace(Settings.AccentColor))
        {
            try
            {
                var parsed = Color.Parse(Settings.AccentColor.Trim());
                accent = Color.FromArgb(255, parsed.R, parsed.G, parsed.B);
            }
            catch { /* неверный цвет — оставляем акцент темы */ }
        }

        var p = AccentPalette.Derive(accent, isDark);

        // Базовые цвета.
        app.Resources["Accent"] = new SolidColorBrush(p.Base);
        app.Resources["AccentText"] = new SolidColorBrush(p.Text);
        app.Resources["AccentHover"] = new SolidColorBrush(p.Hover);
        app.Resources["AccentPressed"] = new SolidColorBrush(p.Pressed);
        app.Resources["Accent2"] = new SolidColorBrush(p.Secondary);
        app.Resources["AccentSoft"] = new SolidColorBrush(AccentPalette.WithAlpha(p.Base, 0x26));
        app.Resources["AccentLine"] = new SolidColorBrush(AccentPalette.WithAlpha(p.Base, 0x59));
        app.Resources["AccentGlow"] = new SolidColorBrush(AccentPalette.WithAlpha(p.Base, 0x4D));
        app.Resources["TextOnAccent"] = new SolidColorBrush(p.OnAccent);

        // Градиенты: аватар, логотип, акцентные кнопки, прогресс, плитки тестов и т.д.
        app.Resources["AccentGradient"] = AccentPalette.Linear(p.Base, p.GradientEnd);
        app.Resources["AccentGradient2"] = AccentPalette.Linear(p.Secondary, p.Base);

        // Радиальные свечения в hero-блоках и на экране приветствия.
        app.Resources["AccentSpotBrush"] = AccentPalette.RadialGlow(p.Base, 0x4F);
        app.Resources["AccentGradientSpotBrush"] = AccentPalette.RadialGlow(p.GradientEnd, 0x4F);
        app.Resources["Accent2SpotBrush"] = AccentPalette.RadialGlow(p.Secondary, 0x4F);

        // Фон hero-блоков мягко тонируется под выбранный акцент.
        app.Resources["HeroGradient"] = AccentPalette.HeroGradient(p.Base, p.GradientEnd, isDark);

        // Акцентные тени/свечения (BoxShadow).
        app.Resources["AccentButtonShadow"] = BoxShadows.Parse($"0 6 18 0 {AccentPalette.ToHex(p.Base, 0x59)}");
        app.Resources["AccentButtonHoverShadow"] = BoxShadows.Parse($"0 8 24 0 {AccentPalette.ToHex(p.Base, 0x77)}");
        app.Resources["AccentHeroShadow"] = BoxShadows.Parse(
            $"0 16 44 0 #44000000, 0 0 40 0 {AccentPalette.ToHex(p.Base, 0x29)}");
        app.Resources["AccentCardHoverShadow"] = BoxShadows.Parse(
            $"0 10 30 0 #40000000, 0 0 22 0 {AccentPalette.ToHex(p.Base, 0x29)}, 0 1 0 0 #14FFFFFF");
        app.Resources["AccentInteractiveShadow"] = BoxShadows.Parse(
            $"0 12 34 0 #48000000, 0 0 26 0 {AccentPalette.ToHex(p.Base, 0x33)}, 0 1 0 0 #1FFFFFFF");

        // Иконки, чекбоксы, выделение в списках и прочие элементы SukiUI берут цвета
        // из собственных ресурсов SukiPrimaryColor* — синхронизируем их с акцентом.
        var suki = app.Styles.OfType<SukiTheme>().FirstOrDefault();
        if (suki is not null)
        {
            suki.ChangeColorTheme(new SukiColorTheme("SkillUp", p.Base, p.Secondary));
        }

        // Обложки предметов/наград, использующие «фирменный» градиент, тоже следуют акценту.
        ArtPalette.SetAccent(p.Base, p.GradientEnd);

        // Аватар-инициалы в профиле и шапке следует за акцентом.
        AvatarCatalog.SetAccent(p.Base, p.GradientEnd);
    }

    private void Sanitize()
    {
        if (Settings.FontScale < 0.8) Settings.FontScale = 0.8;
        if (Settings.FontScale > 1.6) Settings.FontScale = 1.6;
        if (string.IsNullOrWhiteSpace(Settings.ThemeMode)) Settings.ThemeMode = "Dark";
        else if (Settings.ThemeMode is not ("Dark" or "Light" or "System")) Settings.ThemeMode = "Dark";

        // Акцент: пусто — из темы; корректный цвет нормализуем в #RRGGBB, мусор сбрасываем.
        if (!string.IsNullOrWhiteSpace(Settings.AccentColor))
        {
            try
            {
                var c = Color.Parse(Settings.AccentColor.Trim());
                Settings.AccentColor = $"#{c.R:X2}{c.G:X2}{c.B:X2}";
            }
            catch
            {
                Settings.AccentColor = string.Empty;
            }
        }
        else
        {
            Settings.AccentColor = string.Empty;
        }

        // Адрес центрального сервера. Должен быть абсолютным http/https URL.
        if (string.IsNullOrWhiteSpace(Settings.ApiUrl))
            Settings.ApiUrl = "http://localhost:5080";
        Settings.ApiUrl = Settings.ApiUrl.Trim().TrimEnd('/');
        if (!Uri.TryCreate(Settings.ApiUrl, UriKind.Absolute, out var apiUri)
            || (apiUri.Scheme != Uri.UriSchemeHttp && apiUri.Scheme != Uri.UriSchemeHttps))
        {
            Settings.ApiUrl = "http://localhost:5080";
        }

        // Ключ для синхронизации локальных пользователей (должен совпадать с серверным AdminKey).
        if (string.IsNullOrWhiteSpace(Settings.SyncKey))
            Settings.SyncKey = "skillup-admin-2026";
    }

    /// <summary>
    /// Переменные окружения удобны для запуска на другом компьютере без правки settings.json:
    /// SKILLUP_API_URL=http://192.168.0.110:5080
    /// SKILLUP_LOCAL_ONLY=1 — полностью отключить сервер.
    /// </summary>
    private void ApplyEnvironmentOverrides()
    {
        var envUrl = Environment.GetEnvironmentVariable("SKILLUP_API_URL");
        if (!string.IsNullOrWhiteSpace(envUrl))
            Settings.ApiUrl = envUrl.Trim().TrimEnd('/');

        if (Environment.GetEnvironmentVariable("SKILLUP_LOCAL_ONLY") == "1")
            Settings.UseServer = false;

        Sanitize();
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

    /// <summary>Адрес центрального API (например, http://192.168.0.110:5080).</summary>
    [JsonPropertyName("apiUrl")]
    public string ApiUrl { get; set; } = "http://localhost:5080";

    /// <summary>Использовать центральный сервер. false = только локальная SQLite.</summary>
    [JsonPropertyName("useServer")]
    public bool UseServer { get; set; } = true;

    /// <summary>Ключ администратора для импорта локальных пользователей на сервер.</summary>
    [JsonPropertyName("syncKey")]
    public string SyncKey { get; set; } = "skillup-admin-2026";
}
