using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SkillUp.Models;
using SkillUp.Services;

namespace SkillUp.ViewModels;

public partial class CatalogViewModel : ViewModelBase
{
    public string Heading => "Каталог курсов";

    private readonly CatalogService _catalog = new(DatabaseService.Instance);
    private readonly EnrollmentService _enrollments = new(DatabaseService.Instance);

    public ObservableCollection<Subject> Subjects { get; } = new();
    public ObservableCollection<CourseListItem> Courses { get; } = new();

    [ObservableProperty]
    private Subject? _selectedSubject; // null = все предметы

    [ObservableProperty]
    private string _searchText = string.Empty; // поиск по названию/описанию/теме/предмету

    [ObservableProperty]
    private int _selectedGrade = -1; // -1 = все классы

    public int[] Grades { get; } = new[] { -1, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11 };

    [ObservableProperty]
    private string _statusMessage = string.Empty;

    public int FoundCount => Courses.Count;
    public bool HasCourses => Courses.Count > 0;
    public bool IsEmpty => Courses.Count == 0;

    public CatalogViewModel()
    {
        Reload();
    }

    public void Reload()
    {
        if (Subjects.Count == 0)
        {
            Subjects.Clear();
            Subjects.Add(new Subject { Id = -1, Name = "Все предметы" });
            foreach (var s in _catalog.GetSubjects())
                Subjects.Add(s);
        }

        var subjectId = SelectedSubject is null || SelectedSubject.Id == -1 ? (int?)null : SelectedSubject.Id;
        var userId = AuthService.Instance.CurrentUser?.Id;
        int? grade = SelectedGrade < 0 ? null : SelectedGrade;

        Courses.Clear();
        foreach (var c in _catalog.GetCourses(subjectId, userId, grade, SearchText))
            Courses.Add(c);

        OnPropertyChanged(nameof(FoundCount));
        OnPropertyChanged(nameof(HasCourses));
        OnPropertyChanged(nameof(IsEmpty));
    }

    partial void OnSelectedSubjectChanged(Subject? value) => Reload();
    partial void OnSelectedGradeChanged(int value) => Reload();
    partial void OnSearchTextChanged(string value) => Reload();

    [RelayCommand]
    private void OpenCourse(CourseListItem? item)
    {
        if (item is null) return;
        NavigationService.Instance.OpenCourse(item.Course.Id);
    }

    [RelayCommand]
    private void Enroll(CourseListItem? item)
    {
        if (item is null) return;

        var user = AuthService.Instance.CurrentUser;
        if (user is null)
        {
            StatusMessage = "Войдите в аккаунт, чтобы записаться на курс.";
            return;
        }

        _enrollments.Enroll(user.Id, item.Course.Id);
        StatusMessage = $"Вы записаны на курс «{item.Course.Title}».";
        Reload();
    }

    /// <summary>Отписка от курса.</summary>
    [RelayCommand]
    private void Unenroll(CourseListItem? item)
    {
        if (item is null) return;

        var user = AuthService.Instance.CurrentUser;
        if (user is null)
        {
            StatusMessage = "Войдите в аккаунт.";
            return;
        }

        _enrollments.Unenroll(user.Id, item.Course.Id);
        StatusMessage = $"Вы отписались от курса «{item.Course.Title}».";
        Reload();
    }
}
