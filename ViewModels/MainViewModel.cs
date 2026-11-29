using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SkillUp.Models;
using SkillUp.Services;

namespace SkillUp.ViewModels;

/// <summary>
/// ViewModel оболочки приложения: единая система навигации.
/// </summary>
public partial class MainViewModel : ViewModelBase
{
    public ObservableCollection<NavItem> NavItems { get; }

    [ObservableProperty]
    private ViewModelBase _currentPage;

    [ObservableProperty]
    private NavItem? _selectedNav;

    [ObservableProperty]
    private string _pageTitle = "Главная";

    [ObservableProperty]
    private bool _isAuthenticated;

    public string LoginButtonText => IsAuthenticated ? "Выйти" : "Войти";

    // Страницы, доступные вне бокового меню (открываются из контента).
    public CourseDetailViewModel CourseDetail => NavigationService.Instance.CourseDetail;
    public LessonViewModel Lesson { get; } = new();

    public MainViewModel()
    {
        NavItems = new ObservableCollection<NavItem>
        {
            new("Главная", "\u2302", new DashboardViewModel()),        // house
            new("Каталог курсов", "\u25A4", new CatalogViewModel()),   // grid
            new("Предметы", "\u25A6", new SubjectsViewModel()),        // blocks
            new("Моё обучение", "\u25B6", new MyLearningViewModel()),  // play
            new("Тесты и задания", "\u2713", new TestsViewModel()),    // check
            new("Результаты", "\u25F4", new TestResultsViewModel()),   // chart
            new("Достижения", "\u2605", new AchievementsViewModel()),  // star
            new("Профиль", "\u263A", new ProfileViewModel()),          // user
            new("Преподаватель", "\u270E", new TeacherDashboardViewModel()), // teacher
        };

        SelectedNav = NavItems[0];
        _currentPage = NavItems[0].Page;
        _pageTitle = NavItems[0].Title;

        IsAuthenticated = AuthService.Instance.IsAuthenticated;
        AuthService.Instance.Changed += OnAuthChanged;

        // Единая навигация из любого места (например, «Открыть курс» из каталога).
        NavigationService.Instance.NavigateRequested += OnNavigateRequested;
    }

    private void OnNavigateRequested(ViewModelBase page, string title)
    {
        SelectedNav = null;
        NavigateTo(page, title);
    }

    partial void OnIsAuthenticatedChanged(bool value) => OnPropertyChanged(nameof(LoginButtonText));

    private void OnAuthChanged()
    {
        IsAuthenticated = AuthService.Instance.IsAuthenticated;

        if (IsAuthenticated)
        {
            // Успешный вход/регистрация → на главную.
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
        }

        SelectedNav = null;
        NavigateTo(new LoginViewModel(), "Авторизация");
    }
}
