using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SkillUp.Models;
using SkillUp.Services;

namespace SkillUp.ViewModels;

/// <summary>
/// Каталог курсов: фильтры по предмету/классу/поиску, сортировка,
/// «только мои курсы», запись и отписка.
/// </summary>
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

    [ObservableProperty]
    private string _selectedSort = "По названию";

    [ObservableProperty]
    private bool _onlyEnrolled;

    public CatalogGradeOption[] GradeOptions { get; } = BuildGradeOptions();

    private static CatalogGradeOption[] BuildGradeOptions()
    {
        var list = new List<CatalogGradeOption> { new() { Value = -1, Label = "Все классы" } };
        for (var i = 1; i <= 11; i++)
            list.Add(new CatalogGradeOption { Value = i, Label = $"{i} класс" });
        return list.ToArray();
    }

    public string[] SortOptions { get; } =
    {
        "По названию",
        "По предмету",
        "Класс: по возрастанию",
        "Класс: по убыванию",
        "Сначала новые",
        "Популярные",
        "Больше уроков",
    };

    [ObservableProperty]
    private string _statusMessage = string.Empty;

    private bool _suppressReload;

    public int FoundCount => Courses.Count;
    public bool HasCourses => Courses.Count > 0;
    public bool IsEmpty => Courses.Count == 0;
    public bool HasActiveFilters =>
        (SelectedSubject is not null && SelectedSubject.Id != -1)
        || SelectedGrade >= 0
        || !string.IsNullOrWhiteSpace(SearchText)
        || OnlyEnrolled;

    public CatalogViewModel()
    {
        LoadSubjects();
        _selectedSubject = Subjects.FirstOrDefault();
        Reload();
    }

    private void LoadSubjects()
    {
        if (Subjects.Count > 0) return;
        Subjects.Add(new Subject { Id = -1, Name = "Все предметы" });
        foreach (var s in _catalog.GetSubjects())
            Subjects.Add(s);
    }

    public void Reload()
    {
        if (_suppressReload) return;
        try
        {
            var subjectId = SelectedSubject is null || SelectedSubject.Id == -1 ? (int?)null : SelectedSubject.Id;
            var userId = AuthService.Instance.CurrentUser?.Id;
            int? grade = SelectedGrade < 0 ? null : SelectedGrade;

            IEnumerable<CourseListItem> query = _catalog.GetCourses(subjectId, userId, grade, SearchText);
            if (OnlyEnrolled)
                query = query.Where(c => c.IsEnrolled);

            query = ApplySort(query);

            Courses.Clear();
            foreach (var c in query)
                Courses.Add(c);
        }
        catch (Exception ex)
        {
            Courses.Clear();
            StatusMessage = $"Не удалось загрузить каталог: {ex.Message}";
        }

        OnPropertyChanged(nameof(FoundCount));
        OnPropertyChanged(nameof(HasCourses));
        OnPropertyChanged(nameof(IsEmpty));
        OnPropertyChanged(nameof(HasActiveFilters));
    }

    private IEnumerable<CourseListItem> ApplySort(IEnumerable<CourseListItem> source)
    {
        return SelectedSort switch
        {
            "По предмету" => source.OrderBy(c => c.SubjectName).ThenBy(c => c.Course.Grade).ThenBy(c => c.Course.Title),
            "Класс: по возрастанию" => source.OrderBy(c => c.Course.Grade).ThenBy(c => c.Course.Title),
            "Класс: по убыванию" => source.OrderByDescending(c => c.Course.Grade).ThenBy(c => c.Course.Title),
            "Сначала новые" => source.OrderByDescending(c => c.Course.CreatedAt).ThenBy(c => c.Course.Title),
            "Популярные" => source.OrderByDescending(c => c.LearnersCount).ThenByDescending(c => c.LessonsCount).ThenBy(c => c.Course.Title),
            "Больше уроков" => source.OrderByDescending(c => c.LessonsCount).ThenBy(c => c.Course.Title),
            _ => source.OrderBy(c => c.Course.Title),
        };
    }

    partial void OnSelectedSubjectChanged(Subject? value) => Reload();
    partial void OnSelectedGradeChanged(int value) => Reload();
    partial void OnSearchTextChanged(string value) => Reload();
    partial void OnSelectedSortChanged(string value) => Reload();
    partial void OnOnlyEnrolledChanged(bool value) => Reload();

    /// <summary>Перечитать каталог при возврате на страницу.</summary>
    public void Load() => Reload();

    [RelayCommand]
    private void ResetFilters()
    {
        _suppressReload = true;
        try
        {
            SelectedSubject = Subjects.FirstOrDefault();
            SelectedGrade = -1;
            SearchText = string.Empty;
            OnlyEnrolled = false;
            StatusMessage = string.Empty;
        }
        finally
        {
            _suppressReload = false;
        }
        Reload();
    }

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

/// <summary>Пункт фильтра «Класс» в каталоге.</summary>
public sealed class CatalogGradeOption
{
    public int Value { get; init; }
    public string Label { get; init; } = string.Empty;
}
