using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SkillUp.Services;

namespace SkillUp.ViewModels;

/// <summary>
/// Этап 4.4 — главная панель ученика: статистика, быстрые действия,
/// продолжение обучения, ближайшие тесты, достижения и карточки курсов.
/// Данные из существующей SQLite через DashboardService/CatalogService/TestService/AchievementService.
/// </summary>
public partial class DashboardViewModel : ViewModelBase
{
    public string Heading => "Главная";

    private readonly DashboardService _dashboard = new(DatabaseService.Instance);
    private readonly TestService _tests = new(DatabaseService.Instance);
    private readonly AchievementService _achievements = new(DatabaseService.Instance);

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
    [ObservableProperty] private int _lessonsLast7Days;
    [ObservableProperty] private int _testsLast7Days;

    // ---- Блок «Продолжить обучение» ----
    [ObservableProperty] private string _continueTitle = "Начать обучение";
    [ObservableProperty] private string _continueHint = "Выберите курс в каталоге";

    // ---- Ближайшая цель по достижениям ----
    [ObservableProperty] private string _nextAchievementTitle = string.Empty;
    [ObservableProperty] private string _nextAchievementDescription = string.Empty;

    /// <summary>Карточки записанных курсов.</summary>
    public ObservableCollection<DashboardCourse> Courses { get; } = new();

    /// <summary>Тесты по записанным курсам, которые ещё не сданы.</summary>
    public ObservableCollection<TestListItem> UpcomingTests { get; } = new();

    /// <summary>Последние полученные достижения (до 3).</summary>
    public ObservableCollection<AchievementItem> RecentAchievements { get; } = new();

    public bool HasCourses => Courses.Count > 0;
    public bool IsEmpty => IsAuthenticated && Courses.Count == 0;
    public bool HasUpcomingTests => UpcomingTests.Count > 0;
    public bool HasRecentAchievements => RecentAchievements.Count > 0;
    public bool HasNextAchievement => !string.IsNullOrWhiteSpace(NextAchievementTitle);
    public string Greeting => string.IsNullOrWhiteSpace(UserName)
        ? "Добро пожаловать в SKILLUP"
        : $"Добро пожаловать, {UserName}!";

    public string ProgressHint => TotalLessons <= 0
        ? "Уроки ещё не начаты"
        : $"{CompletedLessons} из {TotalLessons} уроков пройдено";

    public string TestsHint => TestsTaken == 0
        ? "пока нет попыток"
        : $"сдано {TestsPassed} из {TestsTaken} · ср. балл {AverageScore:0}%";

    public string AchievementsHint => AchievementsTotal == 0
        ? "пока нет достижений"
        : $"получено {AchievementsEarned} из {AchievementsTotal} возможных";

    public string ActivityHint => $"За 7 дней: уроков — {LessonsLast7Days}, тестов — {TestsLast7Days}";
    public bool HasActivity => LessonsLast7Days > 0 || TestsLast7Days > 0;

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

    /// <summary>Перечитать статистику, курсы, тесты и достижения из БД. Без падений.</summary>
    public void Load()
    {
        try
        {
            IsAuthenticated = AuthService.Instance.IsAuthenticated;
            UserName = AuthService.Instance.CurrentUser?.Name ?? string.Empty;
            StatusMessage = string.Empty;

            Courses.Clear();
            UpcomingTests.Clear();
            RecentAchievements.Clear();

            var userId = AuthService.Instance.CurrentUser?.Id;
            if (userId is null)
            {
                ResetStats();
                ResetContinue();
                ResetGoal();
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
            LessonsLast7Days = stats.LessonsLast7Days;
            TestsLast7Days = stats.TestsLast7Days;

            foreach (var c in _dashboard.GetEnrolledCourses(userId.Value))
                Courses.Add(c);

            UpdateContinue();

            // Тесты по записанным курсам, которые ещё не сданы (или не начаты).
            try
            {
                var enrolledIds = Courses.Select(c => c.CourseId).ToHashSet();
                var upcoming = _tests.GetTests(userId.Value)
                    .Where(t => enrolledIds.Contains(t.Test.CourseId))
                    .Where(t => !t.IsPassed)
                    .OrderBy(t => t.Attempts > 0 ? 1 : 0)
                    .ThenBy(t => t.Test.Title)
                    .Take(3);
                foreach (var t in upcoming)
                    UpcomingTests.Add(t);
            }
            catch
            {
                // блок тестов не должен ломать главную
            }

            // Достижения: последние полученные + ближайшая цель.
            try
            {
                var all = _achievements.GetAchievements(userId.Value);
                foreach (var a in all.Where(a => a.IsEarned).Take(3))
                    RecentAchievements.Add(a);
                var next = all.FirstOrDefault(a => !a.IsEarned);
                if (next is not null)
                {
                    NextAchievementTitle = next.Achievement.Title;
                    NextAchievementDescription = next.Achievement.Description;
                }
                else
                {
                    NextAchievementTitle = string.Empty;
                    NextAchievementDescription = string.Empty;
                }
            }
            catch
            {
                NextAchievementTitle = string.Empty;
                NextAchievementDescription = string.Empty;
            }

            RaiseDerived();
        }
        catch (Exception ex)
        {
            StatusMessage = $"Не удалось загрузить статистику: {ex.Message}";
            ResetStats();
            ResetContinue();
            ResetGoal();
            Courses.Clear();
            UpcomingTests.Clear();
            RecentAchievements.Clear();
            RaiseDerived();
        }
    }

    private DashboardCourse? PickContinueCourse()
        => Courses.FirstOrDefault(c => c.ProgressPercent > 0 && c.ProgressPercent < 100 && c.HasNextLesson)
           ?? Courses.FirstOrDefault(c => c.ProgressPercent < 100 && c.HasNextLesson)
           ?? Courses.FirstOrDefault();

    private void UpdateContinue()
    {
        var target = PickContinueCourse();
        if (target is null)
        {
            ResetContinue();
            return;
        }

        ContinueTitle = target.IsFinished ? "Повторить курс" : "Продолжить обучение";
        ContinueHint = target.IsFinished
            ? $"{target.Title} · курс пройден"
            : $"{target.Title} · {target.NextLessonLabel}";
    }

    private void ResetContinue()
    {
        ContinueTitle = "Начать обучение";
        ContinueHint = "Выберите курс в каталоге";
    }

    private void ResetGoal()
    {
        NextAchievementTitle = string.Empty;
        NextAchievementDescription = string.Empty;
    }

    /// <summary>Открыть страницу курса.</summary>
    [RelayCommand]
    private void OpenCourse(int courseId)
    {
        if (courseId > 0)
            NavigationService.Instance.OpenCourse(courseId);
    }

    /// <summary>Продолжить обучение: следующий непройденный урок выбранного курса.</summary>
    [RelayCommand]
    private void ContinueCourse(DashboardCourse? course)
    {
        if (course is null) return;
        if (course.HasNextLesson)
            NavigationService.Instance.OpenLesson(course.NextLessonId);
        else
            NavigationService.Instance.OpenCourse(course.CourseId);
    }

    /// <summary>Продолжить обучение с главной: самый подходящий курс.</summary>
    [RelayCommand]
    private void ContinueLearning()
    {
        var target = PickContinueCourse();
        if (target is null)
        {
            OpenCatalog();
            return;
        }

        if (target.HasNextLesson)
            NavigationService.Instance.OpenLesson(target.NextLessonId);
        else
            NavigationService.Instance.OpenCourse(target.CourseId);
    }

    /// <summary>Перейти в каталог курсов (например, если пока нет записанных).</summary>
    [RelayCommand]
    private void OpenCatalog()
    {
        NavigationService.Instance.Request(new CatalogViewModel(), "Каталог курсов");
    }

    [RelayCommand]
    private void OpenTests()
        => NavigationService.Instance.Request(new TestsViewModel(), "Тесты и задания");

    [RelayCommand]
    private void OpenAchievements()
        => NavigationService.Instance.Request(new AchievementsViewModel(), "Достижения");

    [RelayCommand]
    private void OpenReview()
        => NavigationService.Instance.Request(new ReviewViewModel(), "Повторение");

    [RelayCommand]
    private void OpenSettings()
        => NavigationService.Instance.Request(new SettingsViewModel(), "Настройки");

    [RelayCommand]
    private void OpenProfile()
        => NavigationService.Instance.Request(new ProfileViewModel(), "Профиль");

    /// <summary>Начать тест со страницы главной.</summary>
    [RelayCommand]
    private void OpenTest(int testId)
    {
        if (testId <= 0) return;
        var vm = new TestTakingViewModel();
        vm.Load(testId);
        NavigationService.Instance.Request(vm, "Прохождение теста");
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
        LessonsLast7Days = 0;
        TestsLast7Days = 0;
    }

    private void RaiseDerived()
    {
        OnPropertyChanged(nameof(HasCourses));
        OnPropertyChanged(nameof(IsEmpty));
        OnPropertyChanged(nameof(HasUpcomingTests));
        OnPropertyChanged(nameof(HasRecentAchievements));
        OnPropertyChanged(nameof(HasNextAchievement));
        OnPropertyChanged(nameof(Greeting));
        OnPropertyChanged(nameof(ProgressHint));
        OnPropertyChanged(nameof(TestsHint));
        OnPropertyChanged(nameof(AchievementsHint));
        OnPropertyChanged(nameof(ActivityHint));
        OnPropertyChanged(nameof(HasActivity));
    }
}
