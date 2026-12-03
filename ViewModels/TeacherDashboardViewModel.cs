using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SkillUp.Models;
using SkillUp.Services;

namespace SkillUp.ViewModels;

/// <summary>
/// Этап 7 — демонстрационная панель преподавателя (локально).
/// Роль Teacher. CRUD курсов/уроков/тестов/вопросов (создание/редактирование),
/// управление материалами, просмотр результатов учеников и списка записанных.
/// Без удаления (безопасность; v1 демо). Без изменений схемы.
/// </summary>
public partial class TeacherDashboardViewModel : ViewModelBase
{
    public string Heading => "Панель преподавателя";

    private readonly TeacherService _teacher = new(DatabaseService.Instance);

    [ObservableProperty] private bool _isAuthenticated;
    [ObservableProperty] private bool _isTeacher;
    [ObservableProperty] private string _statusMessage = string.Empty;
    [ObservableProperty] private string _errorMessage = string.Empty;

    [ObservableProperty] private Course? _selectedCourse;
    [ObservableProperty] private int _selectedTestId;

    // ---- новый курс ----
    [ObservableProperty] private string _newCourseTitle = string.Empty;
    [ObservableProperty] private string _newCourseDescription = string.Empty;
    [ObservableProperty] private int _newCourseGrade = 8;
    [ObservableProperty] private string _newCourseTopic = string.Empty;
    [ObservableProperty] private int _newCourseSubjectId;

    // ---- новый урок ----
    [ObservableProperty] private string _newLessonTitle = string.Empty;
    [ObservableProperty] private string _newLessonContent = string.Empty;

    // ---- новый тест ----
    [ObservableProperty] private string _newTestTitle = string.Empty;
    [ObservableProperty] private int _newTestPassing = 60;
    [ObservableProperty] private int _newTestTimeLimit;

    // ---- новый вопрос ----
    [ObservableProperty] private string _newQuestionText = string.Empty;
    [ObservableProperty] private QuestionType _newQuestionType = QuestionType.SingleChoice;
    [ObservableProperty] private string _newQuestionOptions = "[\"вариант 1\",\"вариант 2\"]";
    [ObservableProperty] private string _newQuestionCorrect = "0";
    [ObservableProperty] private int _newQuestionPoints = 1;

    public ObservableCollection<Course> Courses { get; } = new();
    public ObservableCollection<Subject> Subjects { get; } = new();
    public ObservableCollection<Lesson> Lessons { get; } = new();
    public ObservableCollection<TestListItem> Tests { get; } = new();
    public ObservableCollection<Question> Questions { get; } = new();
    public ObservableCollection<StudentResult> Results { get; } = new();
    public ObservableCollection<EnrolledStudent> EnrolledStudents { get; } = new();

    public QuestionType[] QuestionTypes { get; } = { QuestionType.SingleChoice, QuestionType.MultipleChoice, QuestionType.Text };

    public bool HasSelectedCourse => SelectedCourse is not null;
    public bool HasSelectedTest => SelectedTestId != 0;

    public TeacherDashboardViewModel()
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

    /// <summary>Перечитать всё. Без падений.</summary>
    public void Load()
    {
        try
        {
            IsAuthenticated = AuthService.Instance.IsAuthenticated;
            ErrorMessage = string.Empty;

            var userId = AuthService.Instance.CurrentUser?.Id;
            IsTeacher = userId is not null && _teacher.IsTeacher(userId.Value);

            Subjects.Clear();
            foreach (var s in _teacher.GetSubjects()) Subjects.Add(s);
            if (NewCourseSubjectId == 0 && Subjects.Count > 0) NewCourseSubjectId = Subjects[0].Id;

            Courses.Clear();
            if (IsTeacher)
                foreach (var c in _teacher.GetCourses()) Courses.Add(c);

            ReloadSelected();
        }
        catch (Exception ex)
        {
            ErrorMessage = $"Не удалось загрузить панель преподавателя: {ex.Message}";
        }
    }

    private void ReloadSelected()
    {
        Lessons.Clear(); Tests.Clear(); Questions.Clear(); Results.Clear(); EnrolledStudents.Clear();

        if (SelectedCourse is null) { SelectedTestId = 0; return; }

        foreach (var l in _teacher.GetLessons(SelectedCourse.Id)) Lessons.Add(l);
        foreach (var t in _teacher.GetTests(SelectedCourse.Id)) Tests.Add(t);
        foreach (var s in _teacher.GetEnrolledStudents(SelectedCourse.Id)) EnrolledStudents.Add(s);

        if (SelectedTestId != 0)
        {
            foreach (var q in _teacher.GetQuestions(SelectedTestId)) Questions.Add(q);
            foreach (var r in _teacher.GetResultsForTest(SelectedTestId)) Results.Add(r);
        }
    }

    // ---------- курсы ----------

    [RelayCommand]
    private void SelectCourse(Course course)
    {
        SelectedCourse = course;
        SelectedTestId = 0;
        ReloadSelected();
    }

    [RelayCommand]
    private void CreateCourse()
    {
        if (!RequireTeacher()) return;
        if (string.IsNullOrWhiteSpace(NewCourseTitle)) { ErrorMessage = "Введите название курса."; return; }
        try
        {
            _teacher.CreateCourse(AuthService.Instance.CurrentUser!.Id, NewCourseSubjectId,
                NewCourseTitle.Trim(), NewCourseDescription.Trim(), NewCourseGrade, NewCourseTopic.Trim());
            NewCourseTitle = string.Empty; NewCourseDescription = string.Empty; NewCourseTopic = string.Empty;
            StatusMessage = "Курс создан."; Load();
        }
        catch (Exception ex) { ErrorMessage = ex.Message; }
    }

    [RelayCommand]
    private void UpdateCourse()
    {
        if (!RequireTeacher() || SelectedCourse is null) return;
        try
        {
            _teacher.UpdateCourse(SelectedCourse.Id, SelectedCourse.SubjectId, SelectedCourse.Title.Trim(),
                SelectedCourse.Description.Trim(), SelectedCourse.Grade, SelectedCourse.Topic.Trim());
            StatusMessage = "Курс сохранён."; Load();
        }
        catch (Exception ex) { ErrorMessage = ex.Message; }
    }

    // ---------- уроки / материалы ----------

    [RelayCommand]
    private void CreateLesson()
    {
        if (!RequireTeacher() || SelectedCourse is null) return;
        if (string.IsNullOrWhiteSpace(NewLessonTitle)) { ErrorMessage = "Введите название урока."; return; }
        try
        {
            _teacher.CreateLesson(SelectedCourse.Id, NewLessonTitle.Trim(), NewLessonContent.Trim(), Lessons.Count);
            NewLessonTitle = string.Empty; NewLessonContent = string.Empty;
            StatusMessage = "Урок добавлен."; ReloadSelected();
        }
        catch (Exception ex) { ErrorMessage = ex.Message; }
    }

    /// <summary>Сохранить правки урока (название + материал). Учитывается защита seed в DatabaseService.</summary>
    [RelayCommand]
    private void UpdateLesson(Lesson lesson)
    {
        if (!RequireTeacher() || lesson is null) return;
        try
        {
            _teacher.UpdateLesson(lesson.Id, lesson.Title.Trim(), lesson.Content.Trim(), lesson.Order);
            StatusMessage = "Урок сохранён."; ReloadSelected();
        }
        catch (Exception ex) { ErrorMessage = ex.Message; }
    }

    // ---------- тесты / вопросы ----------

    [RelayCommand]
    private void CreateTest()
    {
        if (!RequireTeacher() || SelectedCourse is null) return;
        if (string.IsNullOrWhiteSpace(NewTestTitle)) { ErrorMessage = "Введите название теста."; return; }
        try
        {
            var id = _teacher.CreateTest(SelectedCourse.Id, null, NewTestTitle.Trim(), string.Empty,
                NewTestTimeLimit, NewTestPassing <= 0 ? 60 : NewTestPassing);
            NewTestTitle = string.Empty;
            SelectedTestId = id;
            StatusMessage = "Тест создан."; ReloadSelected();
        }
        catch (Exception ex) { ErrorMessage = ex.Message; }
    }

    [RelayCommand]
    private void SelectTest(int testId)
    {
        SelectedTestId = testId;
        Questions.Clear(); Results.Clear();
        foreach (var q in _teacher.GetQuestions(testId)) Questions.Add(q);
        foreach (var r in _teacher.GetResultsForTest(testId)) Results.Add(r);
    }

    [RelayCommand]
    private void CreateQuestion()
    {
        if (!RequireTeacher() || SelectedTestId == 0) return;
        if (string.IsNullOrWhiteSpace(NewQuestionText)) { ErrorMessage = "Введите текст вопроса."; return; }
        try
        {
            _teacher.CreateQuestion(SelectedTestId, NewQuestionText.Trim(), NewQuestionType,
                NewQuestionOptions, NewQuestionCorrect.Trim(), NewQuestionPoints, Questions.Count);
            NewQuestionText = string.Empty;
            StatusMessage = "Вопрос добавлен."; SelectTest(SelectedTestId);
        }
        catch (Exception ex) { ErrorMessage = ex.Message; }
    }

    // ---------- общее ----------

    [RelayCommand] private void Refresh() => Load();

    partial void OnSelectedCourseChanged(Course? value) => OnPropertyChanged(nameof(HasSelectedCourse));
    partial void OnSelectedTestIdChanged(int value) => OnPropertyChanged(nameof(HasSelectedTest));

    private bool RequireTeacher()
    {
        if (!IsAuthenticated) { ErrorMessage = "Войдите в аккаунт преподавателя."; return false; }
        if (!IsTeacher) { ErrorMessage = "Доступно только преподавателю (роль Teacher)."; return false; }
        ErrorMessage = string.Empty;
        return true;
    }
}
