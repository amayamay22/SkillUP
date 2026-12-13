using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SkillUp.Models;
using SkillUp.Services;

namespace SkillUp.ViewModels;

/// <summary>
/// Этап 4.5 — профиль пользователя: просмотр + редактирование (имя + класс) с сохранением в SQLite.
/// Email/роль не редактируются здесь (безопасность); пароль не меняется.
/// </summary>
public partial class ProfileViewModel : ViewModelBase
{
    public string Heading => "Профиль пользователя";

    // ---- Просмотр ----
    [ObservableProperty] private bool _isAuthenticated;
    [ObservableProperty] private string _name = string.Empty;
    [ObservableProperty] private string _email = string.Empty;
    [ObservableProperty] private string _role = string.Empty;
    [ObservableProperty] private string _gradeLabel = string.Empty;
    [ObservableProperty] private string _createdAtLabel = string.Empty;

    // ---- Редактирование ----
    [ObservableProperty] private string _editName = string.Empty;
    [ObservableProperty] private string _editGradeText = string.Empty;
    [ObservableProperty] private bool _isSaving;
    [ObservableProperty] private string _statusMessage = string.Empty;
    [ObservableProperty] private string _errorMessage = string.Empty;

    // ---- Безопасность ----
    [ObservableProperty] private string _editEmail = string.Empty;
    [ObservableProperty] private string _currentPassword = string.Empty;
    [ObservableProperty] private string _newPassword = string.Empty;
    [ObservableProperty] private string _confirmPassword = string.Empty;
    [ObservableProperty] private string _securityMessage = string.Empty;

    public string[] GradeOptions { get; } = Enumerable.Range(1, 11).Select(i => i.ToString()).ToArray();

    /// <summary>Инициалы для аватара (до 2 букв).</summary>
    public string Initials
    {
        get
        {
            var parts = (Name ?? string.Empty)
                .Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 0) return "?";
            if (parts.Length == 1)
                return parts[0].Length >= 1 ? parts[0][..1].ToUpperInvariant() : "?";
            return string.Concat(parts[0][..1], parts[^1][..1]).ToUpperInvariant();
        }
    }

    public bool CanSave => IsAuthenticated && !IsSaving && !string.IsNullOrWhiteSpace(EditName);

    public ProfileViewModel()
    {
        _isAuthenticated = AuthService.Instance.IsAuthenticated;
        AuthService.Instance.Changed += OnAuthChanged;
        Load();
    }

    private void OnAuthChanged()
    {
        IsAuthenticated = AuthService.Instance.IsAuthenticated;
        Load();
    }

    /// <summary>Прочитать текущего пользователя в поля просмотра и редактирования.</summary>
    public void Load()
    {
        IsAuthenticated = AuthService.Instance.IsAuthenticated;
        StatusMessage = string.Empty;
        ErrorMessage = string.Empty;

        var u = AuthService.Instance.CurrentUser;
        if (u is null)
        {
            Name = Email = Role = GradeLabel = CreatedAtLabel = string.Empty;
            EditName = EditGradeText = string.Empty;
            RaiseDerived();
            return;
        }

        Name = u.Name;
        Email = u.Email;
        Role = RoleLabel(u.Role);
        GradeLabel = u.Grade is null ? "не указан" : $"{u.Grade} класс";
        CreatedAtLabel = u.CreatedAt.ToLocalTime().ToString("d MMMM yyyy");

        EditName = u.Name;
        EditGradeText = u.Grade?.ToString() ?? string.Empty;
        EditEmail = u.Email;

        RaiseDerived();
    }

    /// <summary>Сохранить изменения профиля в SQLite. Без падений.</summary>
    [RelayCommand(CanExecute = nameof(CanSave))]
    private void Save()
    {
        if (!IsAuthenticated) { StatusMessage = "Войдите в аккаунт."; return; }

        var name = EditName.Trim();
        if (string.IsNullOrWhiteSpace(name)) { ErrorMessage = "Введите имя."; return; }
        if (!System.Text.RegularExpressions.Regex.IsMatch(name,
                @"^[a-zA-Zа-яА-ЯёЁ]+(?:[ \-][a-zA-Zа-яА-ЯёЁ]+)*$"))
        {
            ErrorMessage = "Имя может содержать только буквы, пробел и дефис.";
            return;
        }

        int? grade = null;
        var gradeText = EditGradeText.Trim();
        if (!string.IsNullOrWhiteSpace(gradeText))
        {
            if (!int.TryParse(gradeText, out var g)) { ErrorMessage = "Класс должен быть числом."; return; }
            if (g < 1 || g > 11) { ErrorMessage = "Класс должен быть от 1 до 11."; return; }
            grade = g;
        }

        try
        {
            IsSaving = true;
            ErrorMessage = string.Empty;
            StatusMessage = string.Empty;

            var (ok, error) = AuthService.Instance.UpdateProfile(name, grade);
            if (!ok) { ErrorMessage = error ?? "Не удалось сохранить."; return; }

            Load(); // перечитать из сессии/БД
            StatusMessage = "Профиль сохранён.";
        }
        catch (Exception ex)
        {
            ErrorMessage = $"Не удалось сохранить профиль: {ex.Message}";
        }
        finally
        {
            IsSaving = false;
            OnPropertyChanged(nameof(CanSave));
            SaveCommand.NotifyCanExecuteChanged();
        }
    }

    /// <summary>Отменить правки — вернуть поля к сохранённым.</summary>
    [RelayCommand]
    private void Reset() => Load();

    /// <summary>Сменить email (валидация + уникальность). Без падений.</summary>
    [RelayCommand]
    private void ChangeEmail()
    {
        if (!IsAuthenticated) { SecurityMessage = "Войдите в аккаунт."; return; }
        SecurityMessage = string.Empty;
        try
        {
            var (ok, error) = AuthService.Instance.ChangeEmail(EditEmail.Trim());
            SecurityMessage = ok ? "Email изменён." : (error ?? "Не удалось изменить email.");
        }
        catch (Exception ex) { SecurityMessage = $"Не удалось изменить email: {ex.Message}"; }
    }

    /// <summary>Сменить пароль (проверка текущего + повтор + PBKDF2). Без падений.</summary>
    [RelayCommand]
    private void ChangePassword()
    {
        if (!IsAuthenticated) { SecurityMessage = "Войдите в аккаунт."; return; }

        if (NewPassword != ConfirmPassword) { SecurityMessage = "Пароли не совпадают."; return; }

        SecurityMessage = string.Empty;
        try
        {
            var (ok, error) = AuthService.Instance.ChangePassword(CurrentPassword, NewPassword);
            SecurityMessage = ok ? "Пароль изменён." : (error ?? "Не удалось изменить пароль.");
            if (ok) { CurrentPassword = string.Empty; NewPassword = string.Empty; ConfirmPassword = string.Empty; }
        }
        catch (Exception ex) { SecurityMessage = $"Не удалось изменить пароль: {ex.Message}"; }
    }

    private static string RoleLabel(UserRole role) => role switch
    {
        UserRole.Teacher => "Преподаватель",
        _ => "Ученик",
    };

    private void RaiseDerived()
    {
        OnPropertyChanged(nameof(CanSave));
        OnPropertyChanged(nameof(Initials));
    }

    partial void OnNameChanged(string value) => OnPropertyChanged(nameof(Initials));

    partial void OnEditNameChanged(string value)
    {
        OnPropertyChanged(nameof(CanSave));
        SaveCommand.NotifyCanExecuteChanged();
    }

    partial void OnIsAuthenticatedChanged(bool value)
    {
        OnPropertyChanged(nameof(CanSave));
        SaveCommand.NotifyCanExecuteChanged();
    }

    partial void OnIsSavingChanged(bool value)
    {
        OnPropertyChanged(nameof(CanSave));
        SaveCommand.NotifyCanExecuteChanged();
    }
}
