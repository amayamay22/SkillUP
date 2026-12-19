using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SkillUp.Models;
using SkillUp.Services;

namespace SkillUp.ViewModels;

/// <summary>
/// Этап 7 — демонстрационная панель преподавателя (локально).
/// Роль Teacher. CRUD курсов/уроков/тестов/вопросов,
/// управление материалами, просмотр результатов учеников и списка записанных.
/// Без изменений схемы.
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

    // ---- редактирование теста ----
    [ObservableProperty] private string _editTestTitle = string.Empty;
    [ObservableProperty] private string _editTestDescription = string.Empty;
    [ObservableProperty] private int _editTestTimeLimit;
    [ObservableProperty] private int _editTestPassingScore = 60;
    [ObservableProperty] private int? _editTestLessonId;

    // ---- новый вопрос ----
    [ObservableProperty] private string _newQuestionText = string.Empty;
    [ObservableProperty] private QuestionType _newQuestionType = QuestionType.SingleChoice;
    [ObservableProperty] private string _newQuestionOptions = "[\"вариант 1\",\"вариант 2\"]";
    [ObservableProperty] private string _newQuestionCorrect = "0";
    [ObservableProperty] private int _newQuestionPoints = 1;

    public ObservableCollection<Course> Courses { get; } = new();
    public ObservableCollection<Subject> Subjects { get; } = new();
    public ObservableCollection<Lesson> Lessons { get; } = new();
    public ObservableCollection<LessonChoice> LessonChoices { get; } = new();
    public ObservableCollection<TestListItem> Tests { get; } = new();
    public ObservableCollection<Question> Questions { get; } = new();
    public ObservableCollection<StudentResult> Results { get; } = new();
    public ObservableCollection<EnrolledStudent> EnrolledStudents { get; } = new();

    public QuestionType[] QuestionTypes { get; } = { QuestionType.SingleChoice, QuestionType.MultipleChoice, QuestionType.Text };

    [ObservableProperty] private CourseStats _courseStats = new();
    [ObservableProperty] private string _courseAnalyticsSummary = "Выберите курс, чтобы увидеть аналитику.";

    public bool HasSelectedCourse => SelectedCourse is not null;
    public bool HasSelectedTest => SelectedTestId != 0;
    public bool HasLessons => Lessons.Count > 0;
    public bool HasTests => Tests.Count > 0;
    public bool HasEnrolledStudents => EnrolledStudents.Count > 0;
    public bool HasResults => Results.Count > 0;
    public bool HasCourseStats => HasSelectedCourse && CourseStats is not null;

    public int TestAttemptsCount => Results.Count;
    public int TestPassedCount => Results.Count(r => r.Passed);
    public int TestFailedCount => Results.Count(r => !r.Passed);
    public string TestAverageLabel => Results.Count == 0 ? "—" : $"{Results.Average(r => r.Percent):0}%";
    public string TestBestLabel => Results.Count == 0 ? "—" : $"{Results.Max(r => r.Percent):0}%";
    public string TestResultsSummary => Results.Count == 0
        ? "Пока никто не проходил этот тест."
        : $"Попыток: {TestAttemptsCount} · сдано: {TestPassedCount} · не сдано: {TestFailedCount} · средний результат: {TestAverageLabel} · лучший: {TestBestLabel}";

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

            int? selectedCourseId = SelectedCourse?.Id;
            Courses.Clear();
            if (IsTeacher)
                foreach (var c in _teacher.GetCourses()) Courses.Add(c);

            SelectedCourse = selectedCourseId is null
                ? null
                : Courses.FirstOrDefault(c => c.Id == selectedCourseId.Value);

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
        LessonChoices.Clear();

        if (SelectedCourse is null)
        {
            SelectedTestId = 0;
            ClearTestEditor();
            UpdateAnalytics();
            return;
        }

        foreach (var l in _teacher.GetLessons(SelectedCourse.Id)) Lessons.Add(l);
        foreach (var t in _teacher.GetTests(SelectedCourse.Id)) Tests.Add(t);
        foreach (var s in _teacher.GetEnrolledStudents(SelectedCourse.Id)) EnrolledStudents.Add(s);

        LessonChoices.Add(new LessonChoice(null, "Без урока"));
        foreach (var l in Lessons) LessonChoices.Add(new LessonChoice(l.Id, l.Title));

        if (SelectedTestId != 0)
        {
            foreach (var q in _teacher.GetQuestions(SelectedTestId)) Questions.Add(q);
            foreach (var r in _teacher.GetResultsForTest(SelectedTestId)) Results.Add(r);
        }

        LoadSelectedTestEditor();
        UpdateAnalytics();
    }

    /// <summary>Пересчитать сводку по выбранному курсу и тесту.</summary>
    private void UpdateAnalytics()
    {
        if (SelectedCourse is null)
        {
            CourseStats = new CourseStats();
            CourseAnalyticsSummary = "Выберите курс, чтобы увидеть аналитику.";
        }
        else
        {
            try
            {
                CourseStats = _teacher.GetCourseStats(SelectedCourse.Id);
                CourseAnalyticsSummary = $"«{SelectedCourse.Title}» · {CourseStats.ContentLabel}";
            }
            catch
            {
                CourseStats = new CourseStats();
                CourseAnalyticsSummary = "Не удалось рассчитать аналитику курса.";
            }
        }

        RaiseDerived();
    }

    private void RaiseDerived()
    {
        OnPropertyChanged(nameof(HasLessons));
        OnPropertyChanged(nameof(HasTests));
        OnPropertyChanged(nameof(HasEnrolledStudents));
        OnPropertyChanged(nameof(HasResults));
        OnPropertyChanged(nameof(HasCourseStats));
        OnPropertyChanged(nameof(TestAttemptsCount));
        OnPropertyChanged(nameof(TestPassedCount));
        OnPropertyChanged(nameof(TestFailedCount));
        OnPropertyChanged(nameof(TestAverageLabel));
        OnPropertyChanged(nameof(TestBestLabel));
        OnPropertyChanged(nameof(TestResultsSummary));
    }

    private void ClearTestEditor()
    {
        EditTestTitle = string.Empty;
        EditTestDescription = string.Empty;
        EditTestTimeLimit = 0;
        EditTestPassingScore = 60;
        EditTestLessonId = null;
    }

    private void LoadSelectedTestEditor()
    {
        if (SelectedTestId == 0)
        {
            ClearTestEditor();
            return;
        }

        var test = _teacher.GetTest(SelectedTestId);
        if (test is null)
        {
            SelectedTestId = 0;
            ClearTestEditor();
            return;
        }

        EditTestTitle = test.Title;
        EditTestDescription = test.Description;
        EditTestTimeLimit = test.TimeLimitMinutes;
        EditTestPassingScore = test.PassingScore;
        EditTestLessonId = test.LessonId;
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

    [RelayCommand]
    private void DeleteCourse()
    {
        if (!RequireTeacher() || SelectedCourse is null) return;
        try
        {
            var id = SelectedCourse.Id;
            _teacher.DeleteCourse(id);
            SelectedCourse = null;
            SelectedTestId = 0;
            StatusMessage = "Курс и связанные материалы удалены.";
            Load();
        }
        catch (Exception ex) { ErrorMessage = ex.Message; }
    }

    /// <summary>Создать копию выбранного курса со всеми уроками, тестами и вопросами.</summary>
    [RelayCommand]
    private void DuplicateCourse()
    {
        if (!RequireTeacher() || SelectedCourse is null) return;
        try
        {
            var sourceId = SelectedCourse.Id;
            var newId = _teacher.DuplicateCourse(sourceId);
            if (newId == 0) { ErrorMessage = "Не удалось найти курс для копирования."; return; }
            StatusMessage = "Курс скопирован вместе с уроками, тестами и вопросами.";
            Load();
            var copy = Courses.FirstOrDefault(c => c.Id == newId);
            if (copy is not null)
            {
                SelectedCourse = copy;
                SelectedTestId = 0;
                ReloadSelected();
            }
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

    [RelayCommand]
    private void DeleteLesson(Lesson lesson)
    {
        if (!RequireTeacher() || lesson is null) return;
        try
        {
            _teacher.DeleteLesson(lesson.Id);
            if (EditTestLessonId == lesson.Id) EditTestLessonId = null;
            StatusMessage = "Урок удалён.";
            ReloadSelected();
        }
        catch (Exception ex) { ErrorMessage = ex.Message; }
    }

    [RelayCommand]
    private void DuplicateLesson(Lesson lesson)
    {
        if (!RequireTeacher() || lesson is null) return;
        try
        {
            _teacher.DuplicateLesson(lesson.Id);
            StatusMessage = "Урок скопирован.";
            ReloadSelected();
        }
        catch (Exception ex) { ErrorMessage = ex.Message; }
    }

    [RelayCommand]
    private void MoveLessonUp(Lesson lesson)
    {
        if (!RequireTeacher() || lesson is null) return;
        try
        {
            StatusMessage = _teacher.MoveLesson(lesson.Id, -1) ? "Урок перемещён выше." : "Урок уже первый.";
            ReloadSelected();
        }
        catch (Exception ex) { ErrorMessage = ex.Message; }
    }

    [RelayCommand]
    private void MoveLessonDown(Lesson lesson)
    {
        if (!RequireTeacher() || lesson is null) return;
        try
        {
            StatusMessage = _teacher.MoveLesson(lesson.Id, 1) ? "Урок перемещён ниже." : "Урок уже последний.";
            ReloadSelected();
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
    private void UpdateTest()
    {
        if (!RequireTeacher() || SelectedTestId == 0) return;
        if (string.IsNullOrWhiteSpace(EditTestTitle)) { ErrorMessage = "Введите название теста."; return; }
        try
        {
            _teacher.UpdateTest(
                SelectedTestId,
                EditTestTitle.Trim(),
                EditTestDescription.Trim(),
                EditTestTimeLimit,
                EditTestPassingScore,
                EditTestLessonId);
            StatusMessage = "Тест сохранён.";
            ReloadSelected();
        }
        catch (Exception ex) { ErrorMessage = ex.Message; }
    }

    [RelayCommand]
    private void DeleteTest()
    {
        if (!RequireTeacher() || SelectedTestId == 0) return;
        try
        {
            _teacher.DeleteTest(SelectedTestId);
            SelectedTestId = 0;
            StatusMessage = "Тест и его результаты удалены.";
            ReloadSelected();
        }
        catch (Exception ex) { ErrorMessage = ex.Message; }
    }

    /// <summary>Создать копию выбранного теста вместе с вопросами.</summary>
    [RelayCommand]
    private void DuplicateTest()
    {
        if (!RequireTeacher() || SelectedTestId == 0) return;
        try
        {
            var newId = _teacher.DuplicateTest(SelectedTestId);
            if (newId == 0) { ErrorMessage = "Не удалось найти тест для копирования."; return; }
            SelectedTestId = newId;
            StatusMessage = "Тест скопирован вместе с вопросами.";
            ReloadSelected();
        }
        catch (Exception ex) { ErrorMessage = ex.Message; }
    }

    [RelayCommand]
    private void SelectTest(int testId)
    {
        SelectedTestId = testId;
        ReloadSelected();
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

    [RelayCommand]
    private void UpdateQuestion(Question question)
    {
        if (!RequireTeacher() || question is null) return;
        if (string.IsNullOrWhiteSpace(question.Text)) { ErrorMessage = "Введите текст вопроса."; return; }
        if (question.Points <= 0) { ErrorMessage = "Количество баллов должно быть больше 0."; return; }
        try
        {
            _teacher.UpdateQuestion(
                question.Id,
                question.Text.Trim(),
                question.Type,
                question.OptionsJson,
                question.CorrectAnswer.Trim(),
                question.Points,
                question.Order);
            StatusMessage = "Вопрос сохранён.";
            ReloadSelected();
        }
        catch (Exception ex) { ErrorMessage = ex.Message; }
    }

    [RelayCommand]
    private void DeleteQuestion(Question question)
    {
        if (!RequireTeacher() || question is null) return;
        try
        {
            _teacher.DeleteQuestion(question.Id);
            StatusMessage = "Вопрос удалён.";
            ReloadSelected();
        }
        catch (Exception ex) { ErrorMessage = ex.Message; }
    }

    // ---------- общее ----------

    [RelayCommand] private void Refresh() => Load();

    partial void OnSelectedCourseChanged(Course? value)
    {
        OnPropertyChanged(nameof(HasSelectedCourse));
        OnPropertyChanged(nameof(HasCourseStats));
    }

    partial void OnSelectedTestIdChanged(int value)
    {
        OnPropertyChanged(nameof(HasSelectedTest));
        RaiseDerived();
    }

    partial void OnCourseStatsChanged(CourseStats value) => RaiseDerived();

    private bool RequireTeacher()
    {
        if (!IsAuthenticated) { ErrorMessage = "Войдите в аккаунт преподавателя."; return false; }
        if (!IsTeacher) { ErrorMessage = "Доступно только преподавателю (роль Teacher)."; return false; }
        ErrorMessage = string.Empty;
        return true;
    }
}

public class LessonChoice
{
    public int? Id { get; }
    public string Title { get; }

    public LessonChoice(int? id, string title)
    {
        Id = id;
        Title = title;
    }
}
