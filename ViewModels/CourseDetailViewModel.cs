using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SkillUp.Models;
using SkillUp.Services;

namespace SkillUp.ViewModels;

public partial class CourseDetailViewModel : ViewModelBase
{
    public string Heading => "Страница курса";

    private readonly CatalogService _catalog = new(DatabaseService.Instance);
    private readonly EnrollmentService _enrollments = new(DatabaseService.Instance);
    private readonly ProgressService _progress = new(DatabaseService.Instance);
    private readonly TestService _tests = new(DatabaseService.Instance);

    [ObservableProperty] private CourseListItem? _course;
    [ObservableProperty] private bool _isEnrolled;
    [ObservableProperty] private int _totalLessons;
    [ObservableProperty] private int _completedLessons;
    [ObservableProperty] private int _nextLessonId;
    [ObservableProperty] private string _nextLessonTitle = string.Empty;
    [ObservableProperty] private string _statusMessage = string.Empty;

    public ObservableCollection<Lesson> Lessons { get; } = new();
    public ObservableCollection<TestListItem> CourseTests { get; } = new();

    public double ProgressPercent => TotalLessons == 0 ? 0 : Math.Round(100.0 * CompletedLessons / TotalLessons, 0);

    public string Title => Course?.Course.Title ?? string.Empty;
    public string SubjectName => Course?.SubjectName ?? string.Empty;
    public string Description => Course?.Course.Description ?? string.Empty;
    public string GradeLabel => Course is null ? string.Empty : $"{Course.Course.Grade} класс";
    public string Topic => Course?.Course.Topic ?? string.Empty;

    public bool HasCourse => Course is not null;
    public bool HasLessons => Lessons.Count > 0;
    public bool ShowNoLessons => HasCourse && !HasLessons;
    public bool HasTests => CourseTests.Count > 0;
    public bool HasNextLesson => NextLessonId > 0;
    public bool IsFullyCompleted => TotalLessons > 0 && CompletedLessons >= TotalLessons;
    public string LessonsProgressLabel => $"{CompletedLessons} из {TotalLessons} уроков пройдено";
    public string ContinueLabel => TotalLessons == 0
        ? "Уроков пока нет"
        : IsFullyCompleted
            ? "Пройти курс заново"
            : CompletedLessons == 0
                ? "Начать первый урок"
                : "Продолжить обучение";
    public string NextLessonLabel => HasNextLesson
        ? $"Следующий урок: {NextLessonTitle}"
        : IsFullyCompleted
            ? "Все уроки курса пройдены — можно повторить материал или пройти тесты."
            : "В курсе пока нет уроков.";
    public string CourseMetaLabel => Course is null
        ? string.Empty
        : $"{Course.LessonsCount} уроков · {Course.TestsCount} тестов · {Course.LearnersCount} записано";

    public void Load(int courseId)
    {
        try
        {
            StatusMessage = string.Empty;
            var userId = AuthService.Instance.CurrentUser?.Id;
            Course = _catalog.GetCourse(courseId, userId);
            if (Course is null)
            {
                StatusMessage = "Курс не найден.";
                Lessons.Clear();
                CourseTests.Clear();
                TotalLessons = 0;
                CompletedLessons = 0;
                NextLessonId = 0;
                NextLessonTitle = string.Empty;
                IsEnrolled = false;
                RaiseDerived();
                return;
            }

            IsEnrolled = Course.IsEnrolled;

            var completedIds = userId is null
                ? new HashSet<int>()
                : _progress.GetCompletedLessonIds(userId.Value, courseId);

            Lessons.Clear();
            foreach (var l in _catalog.GetLessons(courseId))
            {
                l.IsCompleted = completedIds.Contains(l.Id);
                Lessons.Add(l);
            }

            TotalLessons = Lessons.Count;
            CompletedLessons = Lessons.Count(l => l.IsCompleted);

            var next = Lessons.FirstOrDefault(l => !l.IsCompleted);
            NextLessonId = next?.Id ?? 0;
            NextLessonTitle = next?.Title ?? string.Empty;

            CourseTests.Clear();
            foreach (var t in _tests.GetTests(userId, courseId))
                CourseTests.Add(t);

            RaiseDerived();
        }
        catch (Exception ex)
        {
            StatusMessage = $"Не удалось загрузить курс: {ex.Message}";
            Course = null;
            IsEnrolled = false;
            Lessons.Clear();
            CourseTests.Clear();
            TotalLessons = 0;
            CompletedLessons = 0;
            NextLessonId = 0;
            NextLessonTitle = string.Empty;
            RaiseDerived();
        }
    }

    private void RaiseDerived()
    {
        OnPropertyChanged(nameof(Title));
        OnPropertyChanged(nameof(SubjectName));
        OnPropertyChanged(nameof(Description));
        OnPropertyChanged(nameof(GradeLabel));
        OnPropertyChanged(nameof(Topic));
        OnPropertyChanged(nameof(ProgressPercent));
        OnPropertyChanged(nameof(HasCourse));
        OnPropertyChanged(nameof(HasLessons));
        OnPropertyChanged(nameof(ShowNoLessons));
        OnPropertyChanged(nameof(HasTests));
        OnPropertyChanged(nameof(HasNextLesson));
        OnPropertyChanged(nameof(IsFullyCompleted));
        OnPropertyChanged(nameof(LessonsProgressLabel));
        OnPropertyChanged(nameof(ContinueLabel));
        OnPropertyChanged(nameof(NextLessonLabel));
        OnPropertyChanged(nameof(CourseMetaLabel));
    }

    partial void OnCompletedLessonsChanged(int value) => OnPropertyChanged(nameof(ProgressPercent));
    partial void OnTotalLessonsChanged(int value) => OnPropertyChanged(nameof(ProgressPercent));

    [RelayCommand]
    private void Enroll()
    {
        if (Course is null) return;

        var user = AuthService.Instance.CurrentUser;
        if (user is null)
        {
            StatusMessage = "Войдите в аккаунт, чтобы записаться на курс.";
            return;
        }

        _enrollments.Enroll(user.Id, Course.Course.Id);
        IsEnrolled = true;
        StatusMessage = "Вы записаны на курс.";
    }

    /// <summary>Отписка от курса.</summary>
    [RelayCommand]
    private void Unenroll()
    {
        if (Course is null) return;

        var user = AuthService.Instance.CurrentUser;
        if (user is null)
        {
            StatusMessage = "Войдите в аккаунт.";
            return;
        }

        _enrollments.Unenroll(user.Id, Course.Course.Id);
        IsEnrolled = false;
        StatusMessage = "Вы отписались от курса.";
    }

    /// <summary>Открыть урок на странице урока.</summary>
    [RelayCommand]
    private void OpenLesson(Lesson lesson)
    {
        if (lesson is null) return;
        NavigationService.Instance.OpenLesson(lesson.Id);
    }

    /// <summary>Продолжить обучение: следующий непройденный урок (или первый, если всё пройдено).</summary>
    [RelayCommand]
    private void ContinueLearning()
    {
        if (NextLessonId > 0)
        {
            NavigationService.Instance.OpenLesson(NextLessonId);
            return;
        }

        if (Lessons.Count > 0)
            NavigationService.Instance.OpenLesson(Lessons[0].Id);
    }

    /// <summary>Открыть тест этого курса.</summary>
    [RelayCommand]
    private void OpenTest(int testId)
    {
        if (testId <= 0) return;
        var vm = new TestTakingViewModel();
        vm.Load(testId);
        NavigationService.Instance.Request(vm, "Прохождение теста");
    }

    [RelayCommand]
    private void BackToCatalog()
        => NavigationService.Instance.Request(new CatalogViewModel(), "Каталог курсов");
}
