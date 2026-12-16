using System.Collections.ObjectModel;
using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SkillUp.Controls;
using SkillUp.Models;
using SkillUp.Services;

namespace SkillUp.ViewModels;

/// <summary>
/// Профиль пользователя: красивый личный кабинет с аватаром, уровнем/опытом,
/// статистикой, достижениями, курсами, редактированием данных и безопасностью.
/// Все данные читаются из локальной SQLite; изменения сохраняются туда же.
/// </summary>
public partial class ProfileViewModel : ViewModelBase
{
    public string Heading => "Профиль пользователя";

    private const int XpPerLevel = 250;

    private readonly DashboardService _dashboard = new(DatabaseService.Instance);
    private readonly AchievementService _achievements = new(DatabaseService.Instance);

    // ---- Просмотр ----
    [ObservableProperty] private bool _isAuthenticated;
    [ObservableProperty] private string _name = string.Empty;
    [ObservableProperty] private string _email = string.Empty;
    [ObservableProperty] private string _role = string.Empty;
    [ObservableProperty] private string _gradeLabel = string.Empty;
    [ObservableProperty] private string _createdAtLabel = string.Empty;
    [ObservableProperty] private string _userIdLabel = string.Empty;

    /// <summary>Где сейчас хранится аккаунт: центральный сервер или локальная база.</summary>
    public string AccountModeLabel => AuthService.Instance.SessionModeLabel;
    public IBrush AccountModeBrush => AuthService.Instance.IsRemoteSession
        ? new SolidColorBrush(Color.Parse("#22C55E"))
        : new SolidColorBrush(Color.Parse("#F59E0B"));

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
    [ObservableProperty] private bool _securityIsError;
    [ObservableProperty] private bool _showPasswords;

    // ---- Аватар ----
    [ObservableProperty] private string _avatarKey = string.Empty;
    [ObservableProperty] private bool _isAvatarPickerOpen;

    // ---- Геймификация и статистика ----
    [ObservableProperty] private int _level = 1;
    [ObservableProperty] private int _xp;
    [ObservableProperty] private double _levelProgress;
    [ObservableProperty] private int _enrolledCourses;
    [ObservableProperty] private int _completedLessons;
    [ObservableProperty] private int _totalLessons;
    [ObservableProperty] private int _testsTaken;
    [ObservableProperty] private int _testsPassed;
    [ObservableProperty] private int _achievementsEarned;
    [ObservableProperty] private int _achievementsTotal;

    /// <summary>Пресеты аватара для галереи.</summary>
    public ObservableCollection<AvatarOption> AvatarOptions { get; } = new();

    /// <summary>Полученные достижения для витрины (не больше 4).</summary>
    public ObservableCollection<AchievementItem> FeaturedAchievements { get; } = new();

    /// <summary>Курсы пользователя для блока «Продолжить обучение» (не больше 3).</summary>
    public ObservableCollection<DashboardCourse> Courses { get; } = new();

    public string[] GradeOptions { get; } = Enumerable.Range(1, 11).Select(i => i.ToString()).ToArray();

    // ---- Вычисляемые свойства профиля ----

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

    public bool HasStatusMessage => !string.IsNullOrWhiteSpace(StatusMessage);
    public bool HasErrorMessage => !string.IsNullOrWhiteSpace(ErrorMessage);

    public bool HasSecurityMessage => !string.IsNullOrWhiteSpace(SecurityMessage);
    public bool SecurityIsSuccess => HasSecurityMessage && !SecurityIsError;

    // ---- Аватар ----
    private AvatarPreset CurrentAvatar => AvatarCatalog.For(AvatarKey);
    public IBrush AvatarBrush => CurrentAvatar.Brush;
    public Geometry? AvatarIcon => CurrentAvatar.Icon;
    public bool HasAvatarIcon => CurrentAvatar.HasIcon;
    public bool IsInitialsAvatar => !CurrentAvatar.HasIcon;

    // ---- Уровень / опыт ----
    public string LevelLabel => $"Уровень {Level}";
    public string XpLabel => $"{Xp} XP";
    public string RankTitle => Level switch
    {
        <= 1 => "Новичок",
        2 => "Ученик",
        3 => "Практик",
        4 => "Знаток",
        5 => "Эксперт",
        _ => "Мастер",
    };
    public string LevelXpLabel => $"{Xp % XpPerLevel} / {XpPerLevel} XP";
    public string LevelHint => Xp <= 0
        ? "Пройдите первый урок, чтобы получить опыт"
        : $"До уровня {Level + 1} — {XpPerLevel - (Xp % XpPerLevel)} XP";

    // ---- Подсказки статистики ----
    public string CoursesHint => EnrolledCourses == 0 ? "пока нет курсов" : "в обучении";
    public string LessonsHint => TotalLessons == 0 ? "пока нет уроков" : $"{CompletedLessons} из {TotalLessons}";
    public string TestsHint => TestsTaken == 0 ? "пока нет попыток" : $"сдано {TestsPassed} из {TestsTaken}";
    public string AchievementsHint => AchievementsTotal == 0 ? "пока нет" : $"{AchievementsEarned} из {AchievementsTotal}";

    public bool HasEarnedAchievements => FeaturedAchievements.Count > 0;
    public bool IsAchievementsEmpty => IsAuthenticated && FeaturedAchievements.Count == 0;
    public bool HasMoreAchievements => AchievementsEarned > FeaturedAchievements.Count;
    public string MoreAchievementsLabel => HasMoreAchievements
        ? $"+{AchievementsEarned - FeaturedAchievements.Count}"
        : string.Empty;

    public bool HasCourses => Courses.Count > 0;
    public bool IsCoursesEmpty => IsAuthenticated && Courses.Count == 0;

    // ---- Пароли ----
    public char PasswordChar => ShowPasswords ? '\0' : '●';
    public string PasswordVisibilityLabel => ShowPasswords ? "Скрыть" : "Показать";
    public bool HasNewPassword => !string.IsNullOrEmpty(NewPassword);
    public int PasswordStrength => EvaluatePasswordStrength(NewPassword);
    public string PasswordStrengthLabel => PasswordStrength switch
    {
        <= 0 => "Минимум 4 символа",
        1 => "Слабая",
        2 => "Средняя",
        3 => "Хорошая",
        _ => "Надёжная",
    };

    // ---- Тема (быстрое действие) ----
    private SettingsService Settings => SettingsService.Instance;
    public string ThemeToggleLabel => Settings.IsEffectiveDark ? "Светлая тема" : "Тёмная тема";
    public Geometry ThemeToggleIcon => Settings.IsEffectiveDark ? VectorIcons.Sun : VectorIcons.Moon;

    public ProfileViewModel()
    {
        _isAuthenticated = AuthService.Instance.IsAuthenticated;
        AuthService.Instance.Changed += OnAuthChanged;
        SettingsService.Instance.Changed += OnSettingsChanged;
        Load();
    }

    private void OnAuthChanged()
    {
        IsAuthenticated = AuthService.Instance.IsAuthenticated;
        Load();
    }

    private void OnSettingsChanged()
    {
        OnPropertyChanged(nameof(ThemeToggleLabel));
        OnPropertyChanged(nameof(ThemeToggleIcon));
    }

    /// <summary>Прочитать текущего пользователя, статистику, достижения и курсы. Без падений.</summary>
    public void Load()
    {
        IsAuthenticated = AuthService.Instance.IsAuthenticated;
        StatusMessage = string.Empty;
        ErrorMessage = string.Empty;
        SetSecurityMessage(string.Empty, false);

        var u = AuthService.Instance.CurrentUser;
        if (u is null)
        {
            Name = Email = Role = GradeLabel = CreatedAtLabel = UserIdLabel = string.Empty;
            EditName = EditGradeText = EditEmail = string.Empty;
            AvatarKey = string.Empty;
            IsAvatarPickerOpen = false;
            ShowPasswords = false;
            AvatarOptions.Clear();
            FeaturedAchievements.Clear();
            Courses.Clear();
            ResetStats();
            RaiseDerived();
            RaiseStatsDerived();
            return;
        }

        Name = u.Name;
        Email = u.Email;
        Role = RoleLabel(u.Role);
        GradeLabel = u.Grade is null ? "не указан" : $"{u.Grade} класс";
        CreatedAtLabel = u.CreatedAt.ToLocalTime().ToString("d MMMM yyyy");
        UserIdLabel = $"#{u.Id:D4}";
        AvatarKey = AvatarCatalog.For(u.AvatarKey).Key;
        IsAvatarPickerOpen = false;
        ShowPasswords = false;

        EditName = u.Name;
        EditGradeText = u.Grade?.ToString() ?? string.Empty;
        EditEmail = u.Email;

        SyncAvatarOptions();
        LoadStats(u.Id);
        RaiseDerived();
        RaiseStatsDerived();
    }

    private void SyncAvatarOptions()
    {
        AvatarOptions.Clear();
        var initials = Initials;
        foreach (var preset in AvatarCatalog.All)
            AvatarOptions.Add(new AvatarOption(preset, initials, string.Equals(preset.Key, AvatarKey, StringComparison.Ordinal)));
    }

    private void LoadStats(int userId)
    {
        try
        {
            var stats = _dashboard.GetStats(userId);
            EnrolledCourses = stats.EnrolledCourses;
            CompletedLessons = stats.CompletedLessons;
            TotalLessons = stats.TotalLessons;
            TestsTaken = stats.TestsTaken;
            TestsPassed = stats.TestsPassed;
            AchievementsEarned = stats.AchievementsEarned;
            AchievementsTotal = stats.AchievementsTotal;

            Xp = stats.EnrolledCourses * 20
                 + stats.CompletedLessons * 40
                 + stats.TestsPassed * 60
                 + stats.TestsTaken * 10
                 + stats.AchievementsEarned * 50;
            Level = Xp / XpPerLevel + 1;
            LevelProgress = (Xp % XpPerLevel) * 100.0 / XpPerLevel;

            FeaturedAchievements.Clear();
            foreach (var a in _achievements.GetAchievements(userId)
                         .Where(a => a.IsEarned)
                         .OrderByDescending(a => a.EarnedAt ?? DateTime.MinValue)
                         .Take(4))
            {
                FeaturedAchievements.Add(a);
            }

            Courses.Clear();
            foreach (var c in _dashboard.GetEnrolledCourses(userId).Take(3))
                Courses.Add(c);
        }
        catch (Exception ex)
        {
            ResetStats();
            FeaturedAchievements.Clear();
            Courses.Clear();
            ErrorMessage = $"Не удалось загрузить статистику профиля: {ex.Message}";
        }
    }

    private void ResetStats()
    {
        EnrolledCourses = 0;
        CompletedLessons = 0;
        TotalLessons = 0;
        TestsTaken = 0;
        TestsPassed = 0;
        AchievementsEarned = 0;
        AchievementsTotal = 0;
        Xp = 0;
        Level = 1;
        LevelProgress = 0;
    }

    /// <summary>Сохранить изменения профиля в SQLite. Без падений.</summary>
    [RelayCommand(CanExecute = nameof(CanSave))]
    private void Save()
    {
        if (!IsAuthenticated) { SetErrorMessage("Войдите в аккаунт."); return; }

        var name = EditName.Trim();
        if (string.IsNullOrWhiteSpace(name)) { SetErrorMessage("Введите имя."); return; }
        if (!System.Text.RegularExpressions.Regex.IsMatch(name,
                @"^[a-zA-Zа-яА-ЯёЁ]+(?:[ \-][a-zA-Zа-яА-ЯёЁ]+)*$"))
        {
            SetErrorMessage("Имя может содержать только буквы, пробел и дефис.");
            return;
        }

        int? grade = null;
        var gradeText = EditGradeText.Trim();
        if (!string.IsNullOrWhiteSpace(gradeText))
        {
            if (!int.TryParse(gradeText, out var g)) { SetErrorMessage("Класс должен быть числом."); return; }
            if (g < 1 || g > 11) { SetErrorMessage("Класс должен быть от 1 до 11."); return; }
            grade = g;
        }

        try
        {
            IsSaving = true;
            ErrorMessage = string.Empty;
            StatusMessage = string.Empty;

            var (ok, error) = AuthService.Instance.UpdateProfile(name, grade);
            if (!ok) { SetErrorMessage(error ?? "Не удалось сохранить."); return; }

            Load();
            StatusMessage = "Профиль сохранён.";
        }
        catch (Exception ex)
        {
            SetErrorMessage($"Не удалось сохранить профиль: {ex.Message}");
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

    /// <summary>Обновить данные профиля из БД.</summary>
    [RelayCommand]
    private void Refresh()
    {
        Load();
        if (IsAuthenticated && !HasErrorMessage)
            StatusMessage = "Данные профиля обновлены.";
    }

    // ==================== Аватар ====================

    /// <summary>Открыть/закрыть галерею аватаров.</summary>
    [RelayCommand]
    private void ToggleAvatarPicker()
    {
        if (!IsAuthenticated) return;
        IsAvatarPickerOpen = !IsAvatarPickerOpen;
        if (IsAvatarPickerOpen)
        {
            StatusMessage = string.Empty;
            ErrorMessage = string.Empty;
        }
    }

    /// <summary>Установить выбранный аватар и сохранить в профиле.</summary>
    [RelayCommand]
    private void SelectAvatar(string? key)
    {
        if (!IsAuthenticated) return;

        var normalized = key ?? string.Empty;
        if (!AvatarCatalog.IsValidKey(normalized))
        {
            ErrorMessage = "Такой аватар недоступен.";
            return;
        }

        try
        {
            ErrorMessage = string.Empty;
            var (ok, error) = AuthService.Instance.UpdateAvatar(normalized);
            if (!ok)
            {
                ErrorMessage = error ?? "Не удалось обновить аватар.";
                return;
            }

            // AuthService.Changed уже перечитал профиль; закрываем галерею и показываем уведомление.
            IsAvatarPickerOpen = false;
            StatusMessage = normalized.Length == 0
                ? "Аватар сброшен к инициалам."
                : $"Аватар «{AvatarCatalog.For(normalized).Name}» установлен.";
        }
        catch (Exception ex)
        {
            ErrorMessage = $"Не удалось обновить аватар: {ex.Message}";
        }
    }

    // ==================== Безопасность ====================

    /// <summary>Показать/скрыть вводимые пароли.</summary>
    [RelayCommand]
    private void ToggleShowPasswords() => ShowPasswords = !ShowPasswords;

    /// <summary>Сменить email (валидация + уникальность). Без падений.</summary>
    [RelayCommand]
    private void ChangeEmail()
    {
        if (!IsAuthenticated) { SetSecurityMessage("Войдите в аккаунт.", true); return; }
        SetSecurityMessage(string.Empty, false);
        try
        {
            var (ok, error) = AuthService.Instance.ChangeEmail(EditEmail.Trim());
            if (ok)
            {
                var u = AuthService.Instance.CurrentUser;
                if (u is not null)
                {
                    Email = u.Email;
                    EditEmail = u.Email;
                }
                SetSecurityMessage("Email изменён.", false);
            }
            else
            {
                SetSecurityMessage(error ?? "Не удалось изменить email.", true);
            }
        }
        catch (Exception ex) { SetSecurityMessage($"Не удалось изменить email: {ex.Message}", true); }
    }

    /// <summary>Сменить пароль (проверка текущего + повтор + PBKDF2). Без падений.</summary>
    [RelayCommand]
    private void ChangePassword()
    {
        if (!IsAuthenticated) { SetSecurityMessage("Войдите в аккаунт.", true); return; }

        if (string.IsNullOrEmpty(CurrentPassword) || string.IsNullOrEmpty(NewPassword))
        {
            SetSecurityMessage("Введите текущий и новый пароль.", true);
            return;
        }
        if (NewPassword != ConfirmPassword)
        {
            SetSecurityMessage("Пароли не совпадают.", true);
            return;
        }

        SetSecurityMessage(string.Empty, false);
        try
        {
            var (ok, error) = AuthService.Instance.ChangePassword(CurrentPassword, NewPassword);
            if (ok)
            {
                CurrentPassword = string.Empty;
                NewPassword = string.Empty;
                ConfirmPassword = string.Empty;
                SetSecurityMessage("Пароль изменён.", false);
            }
            else
            {
                SetSecurityMessage(error ?? "Не удалось изменить пароль.", true);
            }
        }
        catch (Exception ex) { SetSecurityMessage($"Не удалось изменить пароль: {ex.Message}", true); }
    }

    private void SetSecurityMessage(string message, bool isError)
    {
        SecurityIsError = isError && !string.IsNullOrWhiteSpace(message);
        SecurityMessage = message;
        OnPropertyChanged(nameof(HasSecurityMessage));
        OnPropertyChanged(nameof(SecurityIsSuccess));
    }

    // ==================== Быстрые действия ====================

    [RelayCommand]
    private void ToggleTheme() => Settings.ToggleLightDark();

    [RelayCommand]
    private void OpenAchievements()
        => NavigationService.Instance.Request(new AchievementsViewModel(), "Достижения");

    [RelayCommand]
    private void OpenLearning()
        => NavigationService.Instance.Request(new MyLearningViewModel(), "Моё обучение");

    [RelayCommand]
    private void OpenCatalog()
        => NavigationService.Instance.Request(new CatalogViewModel(), "Каталог курсов");

    [RelayCommand]
    private void OpenSettings()
        => NavigationService.Instance.Request(new SettingsViewModel(), "Настройки");

    [RelayCommand]
    private void OpenCourse(int courseId)
    {
        if (courseId > 0)
            NavigationService.Instance.OpenCourse(courseId);
    }

    private void SetErrorMessage(string message)
    {
        StatusMessage = string.Empty;
        ErrorMessage = message;
    }

    private static int EvaluatePasswordStrength(string? password)
    {
        var p = password ?? string.Empty;
        if (p.Length == 0) return 0;

        var score = 0;
        if (p.Length >= 4) score++;
        if (p.Length >= 8) score++;
        if (p.Any(char.IsLetter) && p.Any(char.IsDigit)) score++;
        if (p.Any(ch => !char.IsLetterOrDigit(ch))) score++;
        return Math.Clamp(score, 1, 4);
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
        OnPropertyChanged(nameof(AccountModeLabel));
        OnPropertyChanged(nameof(AccountModeBrush));
    }

    private void RaiseStatsDerived()
    {
        OnPropertyChanged(nameof(LevelLabel));
        OnPropertyChanged(nameof(XpLabel));
        OnPropertyChanged(nameof(RankTitle));
        OnPropertyChanged(nameof(LevelXpLabel));
        OnPropertyChanged(nameof(LevelHint));
        OnPropertyChanged(nameof(CoursesHint));
        OnPropertyChanged(nameof(LessonsHint));
        OnPropertyChanged(nameof(TestsHint));
        OnPropertyChanged(nameof(AchievementsHint));
        OnPropertyChanged(nameof(HasEarnedAchievements));
        OnPropertyChanged(nameof(IsAchievementsEmpty));
        OnPropertyChanged(nameof(HasMoreAchievements));
        OnPropertyChanged(nameof(MoreAchievementsLabel));
        OnPropertyChanged(nameof(HasCourses));
        OnPropertyChanged(nameof(IsCoursesEmpty));
    }

    partial void OnNameChanged(string value) => OnPropertyChanged(nameof(Initials));

    partial void OnStatusMessageChanged(string value) => OnPropertyChanged(nameof(HasStatusMessage));
    partial void OnErrorMessageChanged(string value) => OnPropertyChanged(nameof(HasErrorMessage));

    partial void OnEditNameChanged(string value)
    {
        OnPropertyChanged(nameof(CanSave));
        SaveCommand.NotifyCanExecuteChanged();
    }

    partial void OnIsAuthenticatedChanged(bool value)
    {
        OnPropertyChanged(nameof(CanSave));
        OnPropertyChanged(nameof(IsAchievementsEmpty));
        OnPropertyChanged(nameof(IsCoursesEmpty));
        SaveCommand.NotifyCanExecuteChanged();
    }

    partial void OnIsSavingChanged(bool value)
    {
        OnPropertyChanged(nameof(CanSave));
        SaveCommand.NotifyCanExecuteChanged();
    }

    partial void OnAvatarKeyChanged(string value)
    {
        OnPropertyChanged(nameof(AvatarBrush));
        OnPropertyChanged(nameof(AvatarIcon));
        OnPropertyChanged(nameof(HasAvatarIcon));
        OnPropertyChanged(nameof(IsInitialsAvatar));
    }

    partial void OnShowPasswordsChanged(bool value)
    {
        OnPropertyChanged(nameof(PasswordChar));
        OnPropertyChanged(nameof(PasswordVisibilityLabel));
    }

    partial void OnNewPasswordChanged(string value)
    {
        OnPropertyChanged(nameof(HasNewPassword));
        OnPropertyChanged(nameof(PasswordStrength));
        OnPropertyChanged(nameof(PasswordStrengthLabel));
    }
}

/// <summary>Элемент галереи аватаров: пресет + выбран ли он сейчас.</summary>
public sealed partial class AvatarOption : ObservableObject
{
    public AvatarPreset Preset { get; }

    public AvatarOption(AvatarPreset preset, string initials, bool isSelected)
    {
        Preset = preset;
        Initials = initials;
        _isSelected = isSelected;
    }

    public string Key => Preset.Key;
    public string Name => Preset.Name;
    public Geometry? Icon => Preset.Icon;
    public IBrush Brush => Preset.Brush;
    public bool HasIcon => Preset.HasIcon;
    public bool ShowInitials => !Preset.HasIcon;
    public string Initials { get; }

    [ObservableProperty] private bool _isSelected;
}
