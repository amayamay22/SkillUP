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

    [ObservableProperty] private CourseListItem? _course;
    [ObservableProperty] private bool _isEnrolled;
    [ObservableProperty] private int _totalLessons;
    [ObservableProperty] private int _completedLessons;
    [ObservableProperty] private string _statusMessage = string.Empty;

    public ObservableCollection<Lesson> Lessons { get; } = new();

    public double ProgressPercent => TotalLessons == 0 ? 0 : Math.Round(100.0 * CompletedLessons / TotalLessons, 0);

    public string Title => Course?.Course.Title ?? string.Empty;
    public string SubjectName => Course?.SubjectName ?? string.Empty;
    public string Description => Course?.Course.Description ?? string.Empty;
    public string GradeLabel => Course is null ? string.Empty : $"{Course.Course.Grade} класс";
    public string Topic => Course?.Course.Topic ?? string.Empty;

    public void Load(int courseId)
    {
        var userId = AuthService.Instance.CurrentUser?.Id;
        Course = _catalog.GetCourse(courseId, userId);
        IsEnrolled = Course?.IsEnrolled ?? false;

        Lessons.Clear();
        foreach (var l in _catalog.GetLessons(courseId))
            Lessons.Add(l);

        TotalLessons = Lessons.Count;
        CompletedLessons = userId is null ? 0 : _catalog.CountCompletedLessons(userId.Value, courseId);
        RaiseDerived();
    }

    private void RaiseDerived()
    {
        OnPropertyChanged(nameof(Title));
        OnPropertyChanged(nameof(SubjectName));
        OnPropertyChanged(nameof(Description));
        OnPropertyChanged(nameof(GradeLabel));
        OnPropertyChanged(nameof(Topic));
        OnPropertyChanged(nameof(ProgressPercent));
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

    /// <summary>Этап 4.3 — открыть урок на странице урока.</summary>
    [RelayCommand]
    private void OpenLesson(Lesson lesson)
    {
        if (lesson is null) return;
        NavigationService.Instance.OpenLesson(lesson.Id);
    }
}
