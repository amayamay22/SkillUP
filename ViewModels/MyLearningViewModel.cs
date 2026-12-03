using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SkillUp.Services;

namespace SkillUp.ViewModels;

/// <summary>
/// Этап 4.5 — «Моё обучение»: записанные курсы + прогресс.
/// Данные из существующей SQLite через DashboardService. Без перехода к другим этапам.
/// </summary>
public partial class MyLearningViewModel : ViewModelBase
{
    public string Heading => "Моё обучение";

    private readonly DashboardService _dashboard = new(DatabaseService.Instance);
    private readonly EnrollmentService _enrollments = new(DatabaseService.Instance);

    [ObservableProperty] private bool _isAuthenticated;
    [ObservableProperty] private string _statusMessage = string.Empty;
    [ObservableProperty] private int _enrolledCourses;
    [ObservableProperty] private int _completedLessons;
    [ObservableProperty] private int _totalLessons;
    [ObservableProperty] private double _progressPercent;

    /// <summary>Записанные курсы с прогрессом.</summary>
    public ObservableCollection<DashboardCourse> Courses { get; } = new();

    public bool HasCourses => Courses.Count > 0;
    public bool IsEmpty => IsAuthenticated && Courses.Count == 0;

    public MyLearningViewModel()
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

    /// <summary>Перечитать записанные курсы и прогресс. Без падений.</summary>
    public void Load()
    {
        try
        {
            IsAuthenticated = AuthService.Instance.IsAuthenticated;
            StatusMessage = string.Empty;
            Courses.Clear();

            var userId = AuthService.Instance.CurrentUser?.Id;
            if (userId is null)
            {
                Reset();
                RaiseDerived();
                return;
            }

            var list = _dashboard.GetEnrolledCourses(userId.Value);
            foreach (var c in list)
                Courses.Add(c);

            EnrolledCourses = list.Count;
            CompletedLessons = 0;
            TotalLessons = 0;
            foreach (var c in list)
            {
                CompletedLessons += c.CompletedLessons;
                TotalLessons += c.TotalLessons;
            }
            ProgressPercent = TotalLessons <= 0 ? 0 : Math.Round(100.0 * CompletedLessons / TotalLessons, 0);

            RaiseDerived();
        }
        catch (Exception ex)
        {
            StatusMessage = $"Не удалось загрузить «Моё обучение»: {ex.Message}";
            Courses.Clear();
            Reset();
            RaiseDerived();
        }
    }

    [RelayCommand]
    private void OpenCourse(int courseId)
    {
        if (courseId > 0)
            NavigationService.Instance.OpenCourse(courseId);
    }

    [RelayCommand]
    private void OpenCatalog()
    {
        NavigationService.Instance.Request(new CatalogViewModel(), "Каталог курсов");
    }

    /// <summary>Отписка от курса.</summary>
    [RelayCommand]
    private void Unenroll(int courseId)
    {
        var user = AuthService.Instance.CurrentUser;
        if (user is null || courseId <= 0) return;

        _enrollments.Unenroll(user.Id, courseId);
        Load();
    }

    [RelayCommand]
    private void Refresh() => Load();

    private void Reset()
    {
        EnrolledCourses = 0;
        CompletedLessons = 0;
        TotalLessons = 0;
        ProgressPercent = 0;
    }

    private void RaiseDerived()
    {
        OnPropertyChanged(nameof(HasCourses));
        OnPropertyChanged(nameof(IsEmpty));
    }
}
