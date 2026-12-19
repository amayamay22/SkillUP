using System.Collections.ObjectModel;
using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SkillUp.Controls;
using SkillUp.Models;
using SkillUp.Services;

namespace SkillUp.ViewModels;

/// <summary>
/// ViewModel оболочки приложения: единая система навигации.
/// </summary>
public partial class MainViewModel : ViewModelBase
{
    /// <summary>Запрос вернуться на окно приветствия (после выхода из аккаунта).</summary>
    public event Action? EnterWelcomeRequested;

    public ObservableCollection<NavItem> NavItems { get; }

    [ObservableProperty]
    private ViewModelBase _currentPage;

    [ObservableProperty]
    private NavItem? _selectedNav;

    [ObservableProperty]
    private string _pageTitle = "Главная";

    // ---- Настройки (этап: тема/текст/др.) ----
    [ObservableProperty] private double _fontScale = 1.0;
    [ObservableProperty] private bool _showSidebar = true;
    [ObservableProperty] private bool _reduceMotion;
    [ObservableProperty] private string _sidebarGridColumns = "240,*";

    [ObservableProperty]
    private bool _isAuthenticated;

    private bool _wasAuthenticated;

    public string LoginButtonText => IsAuthenticated ? "Выйти" : "Войти";

    // ---- Данные пользователя для шапки и боковой панели ----
    public string CurrentUserName => AuthService.Instance.CurrentUser?.Name ?? string.Empty;

    public string CurrentUserInitials => BuildInitials(CurrentUserName);

    public string CurrentUserRoleLabel =>
        AuthService.Instance.CurrentUser?.Role == UserRole.Teacher ? "Преподаватель" : "Ученик";

    public string CurrentUserSubtitle
    {
        get
        {
            var user = AuthService.Instance.CurrentUser;
            if (user is null) return string.Empty;
            var role = user.Role == UserRole.Teacher ? "Преподаватель" : "Ученик";
            return user.Grade is int grade ? $"{role} · {grade} класс" : role;
        }
    }

    // ---- Аватар текущего пользователя (для боковой панели и шапки) ----
    private AvatarPreset CurrentAvatar => AvatarCatalog.For(AuthService.Instance.CurrentUser?.AvatarKey);
    public IBrush CurrentUserAvatarBrush => CurrentAvatar.Brush;
    public Geometry? CurrentUserAvatarIcon => CurrentAvatar.Icon;
    public bool CurrentUserHasAvatarIcon => CurrentAvatar.HasIcon;
    public bool CurrentUserIsInitialsAvatar => !CurrentAvatar.HasIcon;

    private static string BuildInitials(string? name)
    {
        if (string.IsNullOrWhiteSpace(name)) return "?";
        var parts = name.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 1)
            return parts[0].Substring(0, 1).ToUpperInvariant();
        return string.Concat(parts[0].Substring(0, 1), parts[1].Substring(0, 1)).ToUpperInvariant();
    }

    private void RaiseUserInfo()
    {
        OnPropertyChanged(nameof(CurrentUserName));
        OnPropertyChanged(nameof(CurrentUserInitials));
        OnPropertyChanged(nameof(CurrentUserRoleLabel));
        OnPropertyChanged(nameof(CurrentUserSubtitle));
        OnPropertyChanged(nameof(CurrentUserAvatarBrush));
        OnPropertyChanged(nameof(CurrentUserAvatarIcon));
        OnPropertyChanged(nameof(CurrentUserHasAvatarIcon));
        OnPropertyChanged(nameof(CurrentUserIsInitialsAvatar));
    }

    /// <summary>Размер текста окна (базовый 14 * FontScale).</summary>
    public double FontSize => 14.0 * FontScale;

    /// <summary>Длительность перехода между страницами (0 если ReduceMotion).</summary>
    public TimeSpan PageTransitionDuration => ReduceMotion ? TimeSpan.Zero : TimeSpan.FromMilliseconds(250);

    partial void OnFontScaleChanged(double value) => OnPropertyChanged(nameof(FontSize));
    partial void OnShowSidebarChanged(bool value) => SidebarGridColumns = value ? "240,*" : "0,*";
    partial void OnReduceMotionChanged(bool value) => OnPropertyChanged(nameof(PageTransitionDuration));

    // Страницы, доступные вне бокового меню (открываются из контента).
    public CourseDetailViewModel CourseDetail => NavigationService.Instance.CourseDetail;
    public LessonViewModel Lesson => NavigationService.Instance.Lesson;

    public MainViewModel()
    {
        NavItems = new ObservableCollection<NavItem>
        {
            new("Главная", VectorIcons.Home, new DashboardViewModel()),
            new("Каталог курсов", VectorIcons.Catalog, new CatalogViewModel()),
            new("Предметы", VectorIcons.Subjects, new SubjectsViewModel()),
            new("Моё обучение", VectorIcons.Learning, new MyLearningViewModel()),
            new("Тесты и задания", VectorIcons.Tests, new TestsViewModel()),
            new("Результаты", VectorIcons.Results, new TestResultsViewModel()),
            new("Достижения", VectorIcons.Achievements, new AchievementsViewModel()),
            new("Профиль", VectorIcons.Profile, new ProfileViewModel()),
            new("Повторение", VectorIcons.Review, new ReviewViewModel()),
            new("Настройки", VectorIcons.Settings, new SettingsViewModel()),
            new("Преподаватель", VectorIcons.Teacher, new TeacherDashboardViewModel()),
        };

        SelectedNav = NavItems[0];
        _currentPage = NavItems[0].Page;
        _pageTitle = NavItems[0].Title;

        IsAuthenticated = AuthService.Instance.IsAuthenticated;
        _wasAuthenticated = IsAuthenticated;
        AuthService.Instance.Changed += OnAuthChanged;

        // Единая навигация из любого места (например, «Открыть курс» из каталога).
        NavigationService.Instance.NavigateRequested += OnNavigateRequested;

        // Настройки темы/текста/др.
        var settings = SettingsService.Instance;
        _fontScale = settings.Settings.FontScale;
        _showSidebar = settings.Settings.ShowSidebar;
        _reduceMotion = settings.Settings.ReduceMotion;
        _sidebarGridColumns = settings.Settings.ShowSidebar ? "240,*" : "0,*";
        settings.Changed += OnSettingsChanged;
    }

    private void OnNavigateRequested(ViewModelBase page, string title)
    {
        SelectedNav = null;
        NavigateTo(page, title);
    }

    partial void OnIsAuthenticatedChanged(bool value)
    {
        OnPropertyChanged(nameof(LoginButtonText));
        RaiseUserInfo();
    }

    private void OnSettingsChanged()
    {
        var s = SettingsService.Instance.Settings;
        FontScale = s.FontScale;
        ShowSidebar = s.ShowSidebar;
        ReduceMotion = s.ReduceMotion;
    }

    private void OnAuthChanged()
    {
        var wasAuthenticated = _wasAuthenticated;
        IsAuthenticated = AuthService.Instance.IsAuthenticated;
        _wasAuthenticated = IsAuthenticated;
        RaiseUserInfo();

        // На главную переходим только при входе. Обновление профиля/аватара/пароля
        // не должно выбрасывать пользователя с текущей страницы.
        if (!wasAuthenticated && IsAuthenticated)
        {
            SelectedNav = NavItems[0];
            CurrentPage = NavItems[0].Page;
            PageTitle = NavItems[0].Title;
        }
    }

    partial void OnSelectedNavChanged(NavItem? value)
    {
        if (value is null)
            return;

        CurrentPage = value.Page;
        PageTitle = value.Title;

        // При возврате на страницу перечитываем данные из БД.
        // Этап 4.4 — главная; Этап 4.5 — «Моё обучение» + профиль.
        switch (value.Page)
        {
            case DashboardViewModel dashboard: dashboard.Load(); break;
            case CatalogViewModel catalog: catalog.Load(); break;
            case MyLearningViewModel myLearning: myLearning.Load(); break;
            case ProfileViewModel profile: profile.Load(); break;
            case SubjectsViewModel subjects: subjects.Load(); break;
            case TestsViewModel tests: tests.Load(); break;
            case TestResultsViewModel results: results.Load(); break;
            case AchievementsViewModel achievements: achievements.Load(); break;
            case ReviewViewModel review: review.Load(); break;
            case TeacherDashboardViewModel teacher: teacher.Load(); break;
            case SettingsViewModel settings: settings.RefreshServerStatus(); break;
        }
    }

    /// <summary>
    /// Единая точка навигации: открыть произвольную страницу.
    /// </summary>
    public void NavigateTo(ViewModelBase page, string title)
    {
        CurrentPage = page;
        PageTitle = title;
    }

    /// <summary>
    /// Кнопка сверху: «Войти» → страница авторизации; «Выйти» → очистка сессии + страница логина.
    /// </summary>
    [RelayCommand]
    private void ToggleAuth()
    {
        if (AuthService.Instance.IsAuthenticated)
        {
            AuthService.Instance.Logout();
            // При выходе из аккаунта возвращаемся на окно приветствия.
            EnterWelcomeRequested?.Invoke();
            return;
        }

        SelectedNav = null;
        NavigateTo(new LoginViewModel(), "Авторизация");
    }

    /// <summary>Открыть страницу регистрации.</summary>
    /// <summary>Показать окно приветствия и закрыть основное окно.</summary>
    [RelayCommand]
    private void OpenRegister()
    {
        SelectedNav = null;
        NavigationService.Instance.OpenRegister();
    }

    /// <summary>Перейти в профиль (клик по аватару/имени).</summary>
    [RelayCommand]
    private void OpenProfile()
    {
        var item = System.Linq.Enumerable.FirstOrDefault(NavItems, n => n.Page is ProfileViewModel);
        if (item is not null)
            SelectedNav = item;
    }
}
