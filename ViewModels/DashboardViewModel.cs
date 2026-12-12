using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SkillUp.Services;

namespace SkillUp.ViewModels;

/// <summary>
/// Этап 4.4 — главная панель ученика: статистика + карточки курсов.
/// Данные из существующей SQLite через DashboardService/CatalogService/ProgressService.
/// </summary>
public partial class DashboardViewModel : ViewModelBase
{
    public string Heading => "Главная";

    private readonly DashboardService _dashboard = new(DatabaseService.Instance);

    [ObservableProperty] private bool _isAuthenticated;
    [ObservableProperty] private string _userName = string.Empty;
    [ObservableProperty] private string _statusMessage = string.Empty;

    // ---- Статистика ----
    [ObservableProperty] private int _enrolledCourses;
    [ObservableProperty] private int _completedLessons;
    [ObservableProperty] private int _totalLessons;
    [ObservableProperty] private double _progressPercent;
    [ObservableProperty] private int _testsTaken;
    [ObservableProperty] private int _testsPassed;
    [ObservableProperty] private double _averageScore;
    [ObservableProperty] private int _achievementsEarned;
    [ObservableProperty] private int _achievementsTotal;

    /// <summary>Карточки записанных курсов.</summary>
    public ObservableCollection<DashboardCourse> Courses { get; } = new();

    public bool HasCourses => Courses.Count > 0;
    public bool IsEmpty => IsAuthenticated && Courses.Count == 0;
    public string Greeting => string.IsNullOrWhiteSpace(UserName)
        ? "Добро пожаловать в SKILLUP"
        : $"Добро пожаловать, {UserName}!";

    public string ProgressHint => TotalLessons <= 0
        ? "Уроки ещё не начаты"
        : $"{CompletedLessons} из {TotalLessons} уроков пройдено";

    public string TestsHint => TestsTaken == 0
        ? "пока нет попыток"
        : $"сдано {TestsPassed} из {TestsTaken}";

    public string AchievementsHint => AchievementsTotal == 0
        ? "пока нет достижений"
        : $"из {AchievementsTotal} возможных";

    public DashboardViewModel()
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

    /// <summary>Перечитать статистику и курсы из БД. Без падений.</summary>
    public void Load()
    {
        try
        {
            IsAuthenticated = AuthService.Instance.IsAuthenticated;
            UserName = AuthService.Instance.CurrentUser?.Name ?? string.Empty;
            StatusMessage = string.Empty;

            Courses.Clear();

            var userId = AuthService.Instance.CurrentUser?.Id;
            if (userId is null)
            {
                ResetStats();
                RaiseDerived();
                return;
            }

            var stats = _dashboard.GetStats(userId.Value);
            EnrolledCourses = stats.EnrolledCourses;
            CompletedLessons = stats.CompletedLessons;
            TotalLessons = stats.TotalLessons;
            ProgressPercent = stats.ProgressPercent;
            TestsTaken = stats.TestsTaken;
            TestsPassed = stats.TestsPassed;
            AverageScore = stats.AverageScore;
            AchievementsEarned = stats.AchievementsEarned;
            AchievementsTotal = stats.AchievementsTotal;

            foreach (var c in _dashboard.GetEnrolledCourses(userId.Value))
                Courses.Add(c);

            RaiseDerived();
        }
        catch (Exception ex)
        {
            StatusMessage = $"Не удалось загрузить статистику: {ex.Message}";
            ResetStats();
            Courses.Clear();
            RaiseDerived();
        }
    }

    /// <summary>Открыть страницу курса.</summary>
    [RelayCommand]
    private void OpenCourse(int courseId)
    {
        if (courseId > 0)
            NavigationService.Instance.OpenCourse(courseId);
    }

    /// <summary>Перейти в каталог курсов (например, если пока нет записанных).</summary>
    [RelayCommand]
    private void OpenCatalog()
    {
        NavigationService.Instance.Request(new CatalogViewModel(), "Каталог курсов");
    }

    /// <summary>Обновить данные.</summary>
    [RelayCommand]
    private void Refresh() => Load();

    private void ResetStats()
    {
        EnrolledCourses = 0;
        CompletedLessons = 0;
        TotalLessons = 0;
        ProgressPercent = 0;
        TestsTaken = 0;
        TestsPassed = 0;
        AverageScore = 0;
        AchievementsEarned = 0;
        AchievementsTotal = 0;
    }

    private void RaiseDerived()
    {
        OnPropertyChanged(nameof(HasCourses));
        OnPropertyChanged(nameof(IsEmpty));
        OnPropertyChanged(nameof(Greeting));
        OnPropertyChanged(nameof(ProgressHint));
        OnPropertyChanged(nameof(TestsHint));
        OnPropertyChanged(nameof(AchievementsHint));
    }
}
