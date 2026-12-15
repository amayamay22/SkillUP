using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SkillUp.Controls;
using SkillUp.Models;
using SkillUp.Services;

namespace SkillUp.ViewModels;

/// <summary>
/// ViewModel окна приветствия: вход / регистрация + выбор акцентного цвета + выбор класса.
/// </summary>
public partial class WelcomeViewModel : ViewModelBase
{
    private readonly SettingsService _settings = SettingsService.Instance;

    [ObservableProperty] private bool _isRegisterMode;
    [ObservableProperty] private bool _isBusy;

    // Поля входа
    [ObservableProperty] private string _email = string.Empty;
    [ObservableProperty] private string _password = string.Empty;

    // Поля регистрации
    [ObservableProperty] private string _name = string.Empty;
    [ObservableProperty] private string _confirmPassword = string.Empty;
    [ObservableProperty] private bool _isTeacher;
    [ObservableProperty] private int? _grade; // школьный класс (доп. возможность)

    [ObservableProperty] private string _errorMessage = string.Empty;

    // Акцентный цвет
    [ObservableProperty] private Color _accentColorValue;

    public int[] Grades { get; } = Enumerable.Range(1, 11).ToArray();

    /// <summary>Подпись и иконка кнопки переключения темы на экране входа/регистрации.</summary>
    public string ThemeToggleLabel => _settings.IsEffectiveDark ? "Светлая тема" : "Тёмная тема";
    public Geometry ThemeToggleIcon => _settings.IsEffectiveDark ? VectorIcons.Sun : VectorIcons.Moon;

    /// <summary>Запросить переход к основному окну (с анимацией выхода).</summary>
    public event Action? EnterMainRequested;

    private bool _syncingAccent;

    public WelcomeViewModel()
    {
        _accentColorValue = ParseColor(_settings.Settings.AccentColor, Color.Parse("#6366F1"));
        _settings.Changed += OnSettingsChanged;
    }

    private void OnSettingsChanged()
    {
        OnPropertyChanged(nameof(ThemeToggleLabel));
        OnPropertyChanged(nameof(ThemeToggleIcon));
    }

    // ---- Переключение вход/регистрация ----
    [RelayCommand] private void ShowLogin() => IsRegisterMode = false;
    [RelayCommand] private void ShowRegister() => IsRegisterMode = true;
    [RelayCommand] private void ToggleMode() => IsRegisterMode = !IsRegisterMode;
    [RelayCommand] private void ToggleTheme() => _settings.ToggleLightDark();

    // ---- Вход ----
    [RelayCommand]
    private void Login()
    {
        ErrorMessage = string.Empty;
        var result = AuthService.Instance.Login(Email, Password);
        if (result.Ok)
            EnterMainRequested?.Invoke();
        else
            ErrorMessage = result.Error ?? "Ошибка входа.";
    }

    // ---- Регистрация ----
    [RelayCommand]
    private void Register()
    {
        ErrorMessage = string.Empty;
        if (Password != ConfirmPassword)
        {
            ErrorMessage = "Пароли не совпадают.";
            return;
        }

        var role = IsTeacher ? UserRole.Teacher : UserRole.Student;
        var result = AuthService.Instance.Register(Name, Email, Password, role, Grade);
        if (result.Ok)
            EnterMainRequested?.Invoke();
        else
            ErrorMessage = result.Error ?? "Ошибка регистрации.";
    }

    // ---- Акцентный цвет ----
    [RelayCommand]
    private void SetAccent(string color)
    {
        if (string.IsNullOrWhiteSpace(color)) return;
        try { ApplyAccent(Color.Parse(color.Trim())); } catch { /* invalid */ }
    }

    partial void OnAccentColorValueChanged(Color value)
    {
        if (_syncingAccent) return;
        ApplyAccent(value);
    }

    private void ApplyAccent(Color value)
    {
        var hex = value.ToString();
        _settings.Update(s => s.AccentColor = hex);
        _syncingAccent = true;
        try { AccentColorValue = value; } finally { _syncingAccent = false; }
    }

    /// <summary>Сбросить форму при возврате на окно приветствия.</summary>
    public void Reset()
    {
        Email = string.Empty;
        Password = string.Empty;
        ConfirmPassword = string.Empty;
        ErrorMessage = string.Empty;
        IsRegisterMode = false;
        IsBusy = false;
    }

    private static Color ParseColor(string? value, Color fallback)
    {
        if (!string.IsNullOrWhiteSpace(value))
            try { return Color.Parse(value); } catch { /* invalid */ }
        return fallback;
    }
}
