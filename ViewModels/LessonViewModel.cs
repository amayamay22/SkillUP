using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SkillUp.Models;
using SkillUp.Services;

namespace SkillUp.ViewModels;

/// <summary>
/// Этап 4.3 — просмотр урока + сохранение прогресса.
/// Показывает курс/предмет/урок/материал, навигацию между уроками курса,
/// кнопку «Отметить как пройденный» (запись в таблицу Progress без дублей),
/// обновляет прогресс курса. Только для авторизованного пользователя.
/// </summary>
public partial class LessonViewModel : ViewModelBase
{
    public string Heading => "Просмотр урока";

    // Те же сервисы и паттерны, что и в CourseDetailViewModel (без дублей логики).
    private readonly CatalogService _catalog = new(DatabaseService.Instance);
    private readonly ProgressService _progress = new(DatabaseService.Instance);

    [ObservableProperty] private Lesson? _lesson;
    [ObservableProperty] private int _courseId;
    [ObservableProperty] private string _courseTitle = string.Empty;
    [ObservableProperty] private string _subjectName = string.Empty;
    [ObservableProperty] private int _currentIndex;
    [ObservableProperty] private int _totalLessons;
    [ObservableProperty] private int _completedLessons;
    [ObservableProperty] private bool _isCompleted;
    [ObservableProperty] private bool _isBusy;
    [ObservableProperty] private bool _isAuthenticated;
    [ObservableProperty] private string _statusMessage = string.Empty;
    [ObservableProperty] private string _errorMessage = string.Empty;

    /// <summary>Все уроки курса (порядок Order) для навигации/списка.</summary>
    public ObservableCollection<Lesson> CourseLessons { get; } = new();

    // ----- Производные свойства -----
    public bool HasLesson => Lesson is not null;
    public bool HasError => !string.IsNullOrEmpty(ErrorMessage);
    public bool IsEmpty => !HasLesson && !HasError;
    public bool ContentMissing => HasLesson && string.IsNullOrWhiteSpace(Lesson!.Content);
    public bool HasVideo => HasLesson && !string.IsNullOrWhiteSpace(Lesson!.VideoUrl);
    public string VideoUrl => Lesson?.VideoUrl ?? string.Empty;
    public string Title => Lesson?.Title ?? string.Empty;
    public string Content => Lesson?.Content ?? string.Empty;
    public string PositionLabel => TotalLessons == 0 ? string.Empty : $"Урок {CurrentIndex + 1} из {TotalLessons}";
    public bool CanGoPrevious => CurrentIndex > 0;
    public bool CanGoNext => CurrentIndex >= 0 && CurrentIndex < TotalLessons - 1;
    public double CourseProgressPercent => TotalLessons == 0 ? 0 : Math.Round(100.0 * CompletedLessons / TotalLessons, 0);
    public bool CanMarkComplete => HasLesson && IsAuthenticated && !IsCompleted && !IsBusy;
    public bool CanMarkAndNext => CanMarkComplete && CanGoNext;
    public string AuthHint => IsAuthenticated ? string.Empty : "Войдите в аккаунт, чтобы сохранять прогресс.";
    public string ReadingTimeLabel => !HasLesson
        ? string.Empty
        : $"≈ {Math.Max(1, (int)Math.Ceiling(Content.Length / 900.0))} мин чтения";
    public string CompletionLabel => IsCompleted ? "Урок пройден" : "Урок ещё не отмечен";

    public LessonViewModel()
    {
        _isAuthenticated = AuthService.Instance.IsAuthenticated;
        AuthService.Instance.Changed += OnAuthChanged;
    }

    private void OnAuthChanged()
    {
        IsAuthenticated = AuthService.Instance.IsAuthenticated;
        ReloadCompletion();
        OnPropertyChanged(nameof(CanMarkComplete));
        OnPropertyChanged(nameof(CanUnmark));
        MarkLessonCompletedCommand.NotifyCanExecuteChanged();
        UnmarkLessonCompletedCommand.NotifyCanExecuteChanged();
    }

    /// <summary>Загрузить урок по Id. Не бросает наружу; заполняет ошибки/пустые состояния.</summary>
    public void Load(int lessonId)
    {
        try
        {
            IsBusy = true;
            ErrorMessage = string.Empty;
            StatusMessage = string.Empty;

            var userId = AuthService.Instance.CurrentUser?.Id;

            var lesson = _catalog.GetLesson(lessonId);
            if (lesson is null)
            {
                ClearLesson();
                ErrorMessage = "Урок не найден.";
                return;
            }

            Lesson = lesson;
            CourseId = lesson.CourseId;

            var course = _catalog.GetCourse(lesson.CourseId, userId);
            CourseTitle = course?.Course.Title ?? string.Empty;
            SubjectName = course?.SubjectName ?? string.Empty;

            var completedIds = userId is null
                ? new HashSet<int>()
                : _progress.GetCompletedLessonIds(userId.Value, lesson.CourseId);

            CourseLessons.Clear();
            foreach (var l in _catalog.GetLessons(lesson.CourseId))
            {
                l.IsCompleted = completedIds.Contains(l.Id);
                CourseLessons.Add(l);
            }

            TotalLessons = CourseLessons.Count;
            CurrentIndex = IndexOfCurrent();
            IsAuthenticated = AuthService.Instance.IsAuthenticated;

            RecalculateProgress(userId, lesson.CourseId);
            IsCompleted = userId is not null && _progress.IsLessonCompleted(userId.Value, lesson.Id);

            RaiseDerived();
        }
        catch (Exception ex)
        {
            ClearLesson();
            ErrorMessage = $"Не удалось загрузить урок: {ex.Message}";
        }
        finally
        {
            IsBusy = false;
            NotifyCommands();
        }
    }

    /// <summary>Снять отметку «пройдено» (Completed=0) + пересчёт прогресса. Идемпотентно. Только для вошедшего. Без падений.</summary>
    [RelayCommand(CanExecute = nameof(CanUnmark))]
    private void UnmarkLessonCompleted()
    {
        var user = AuthService.Instance.CurrentUser;
        if (Lesson is null || user is null) return;
        if (IsBusy || !IsCompleted) return;

        try
        {
            IsBusy = true;

            _progress.UnmarkLessonCompleted(user.Id, Lesson.Id);

            IsCompleted = false;
            RecalculateProgress(user.Id, Lesson.CourseId);
            StatusMessage = "Отметка «пройдено» снята.";
            ErrorMessage = string.Empty;
        }
        catch (Exception ex)
        {
            StatusMessage = $"Не удалось снять отметку: {ex.Message}";
        }
        finally
        {
            IsBusy = false;
            NotifyCommands();
        }
    }

    /// <summary>Можно ли снять отметку (пройден + вошёл + не занят).</summary>
    public bool CanUnmark => HasLesson && IsAuthenticated && IsCompleted && !IsBusy;

    // ----- Навигация между уроками -----

    [RelayCommand(CanExecute = nameof(CanGoPrevious))]
    private void PreviousLesson()
    {
        if (CanGoPrevious)
            Load(CourseLessons[CurrentIndex - 1].Id);
    }

    [RelayCommand(CanExecute = nameof(CanGoNext))]
    private void NextLesson()
    {
        if (CanGoNext)
            Load(CourseLessons[CurrentIndex + 1].Id);
    }

    [RelayCommand]
    private void OpenLesson(int lessonId) => Load(lessonId);

    /// <summary>Вернуться на страницу курса (прогресс-бар там пересчитается).</summary>
    [RelayCommand]
    private void BackToCourse()
    {
        if (CourseId > 0)
            NavigationService.Instance.OpenCourse(CourseId);
    }

    // ----- Прогресс -----

    /// <summary>Отметить урок пройденным и сразу открыть следующий (если есть).</summary>
    [RelayCommand(CanExecute = nameof(CanMarkAndNext))]
    private void MarkAndNext()
    {
        if (!CanMarkAndNext) return;
        if (!TryMarkCompleted()) return;

        if (CanGoNext)
            Load(CourseLessons[CurrentIndex + 1].Id);
        StatusMessage = "Урок пройден — вы перешли к следующему.";
    }

    /// <summary>Отметить урок как пройденный. Идемпотентно, без дублей. Только для вошедшего.</summary>
    [RelayCommand(CanExecute = nameof(CanMarkComplete))]
    private void MarkLessonCompleted()
    {
        if (TryMarkCompleted())
            StatusMessage = "Урок отмечен как пройденный.";
    }

    private bool TryMarkCompleted()
    {
        var user = AuthService.Instance.CurrentUser;
        if (Lesson is null || user is null)
        {
            StatusMessage = "Войдите в аккаунт, чтобы сохранять прогресс.";
            return false;
        }

        if (IsBusy || IsCompleted)
            return false;

        try
        {
            IsBusy = true;

            _progress.MarkLessonCompleted(user.Id, Lesson.Id);

            IsCompleted = true;
            RecalculateProgress(user.Id, Lesson.CourseId);
            ErrorMessage = string.Empty;
            return true;
        }
        catch (Exception ex)
        {
            StatusMessage = $"Не удалось сохранить прогресс: {ex.Message}";
            return false;
        }
        finally
        {
            IsBusy = false;
            NotifyCommands();
        }
    }

    // ----- Внутреннее -----

    private void ReloadCompletion()
    {
        var userId = AuthService.Instance.CurrentUser?.Id;
        if (Lesson is null || userId is null)
        {
            IsCompleted = false;
            return;
        }

        try
        {
            IsCompleted = _progress.IsLessonCompleted(userId.Value, Lesson.Id);
        }
        catch
        {
            // ошибка чтения прогресса не должна ломать страницу урока
            IsCompleted = false;
        }
    }

    private void RecalculateProgress(int? userId, int courseId)
    {
        TotalLessons = CourseLessons.Count;

        if (userId is null)
        {
            CompletedLessons = 0;
            foreach (var l in CourseLessons) l.IsCompleted = false;
        }
        else
        {
            var p = _progress.GetCourseProgress(userId.Value, courseId);
            CompletedLessons = p.Completed;
            var completedIds = _progress.GetCompletedLessonIds(userId.Value, courseId);
            foreach (var l in CourseLessons)
                l.IsCompleted = completedIds.Contains(l.Id);
        }

        foreach (var l in CourseLessons)
            l.IsCurrent = l.Id == Lesson?.Id;

        OnPropertyChanged(nameof(CourseProgressPercent));
    }

    private int IndexOfCurrent()
    {
        if (Lesson is null) return 0;
        for (int i = 0; i < CourseLessons.Count; i++)
            if (CourseLessons[i].Id == Lesson.Id)
                return i;
        return 0;
    }

    private void ClearLesson()
    {
        Lesson = null;
        CourseId = 0;
        CourseTitle = string.Empty;
        SubjectName = string.Empty;
        CurrentIndex = 0;
        TotalLessons = 0;
        CompletedLessons = 0;
        IsCompleted = false;
        CourseLessons.Clear();
        RaiseDerived();
    }

    private void RaiseDerived()
    {
        OnPropertyChanged(nameof(HasLesson));
        OnPropertyChanged(nameof(HasError));
        OnPropertyChanged(nameof(IsEmpty));
        OnPropertyChanged(nameof(ContentMissing));
        OnPropertyChanged(nameof(HasVideo));
        OnPropertyChanged(nameof(VideoUrl));
        OnPropertyChanged(nameof(Title));
        OnPropertyChanged(nameof(Content));
        OnPropertyChanged(nameof(PositionLabel));
        OnPropertyChanged(nameof(CanGoPrevious));
        OnPropertyChanged(nameof(CanGoNext));
        OnPropertyChanged(nameof(CourseProgressPercent));
        OnPropertyChanged(nameof(CanMarkComplete));
        OnPropertyChanged(nameof(CanMarkAndNext));
        OnPropertyChanged(nameof(CanUnmark));
        OnPropertyChanged(nameof(AuthHint));
        OnPropertyChanged(nameof(ReadingTimeLabel));
        OnPropertyChanged(nameof(CompletionLabel));
    }

    private void NotifyCommands()
    {
        PreviousLessonCommand.NotifyCanExecuteChanged();
        NextLessonCommand.NotifyCanExecuteChanged();
        MarkLessonCompletedCommand.NotifyCanExecuteChanged();
        MarkAndNextCommand.NotifyCanExecuteChanged();
        UnmarkLessonCompletedCommand.NotifyCanExecuteChanged();
    }

    // ----- CommunityToolkit hooks -----

    partial void OnLessonChanged(Lesson? value) => RaiseDerived();

    partial void OnCurrentIndexChanged(int value)
    {
        OnPropertyChanged(nameof(PositionLabel));
        OnPropertyChanged(nameof(CanGoPrevious));
        OnPropertyChanged(nameof(CanGoNext));
        PreviousLessonCommand.NotifyCanExecuteChanged();
        NextLessonCommand.NotifyCanExecuteChanged();
        MarkAndNextCommand.NotifyCanExecuteChanged();
    }

    partial void OnTotalLessonsChanged(int value)
    {
        OnPropertyChanged(nameof(PositionLabel));
        OnPropertyChanged(nameof(CanGoNext));
        OnPropertyChanged(nameof(CourseProgressPercent));
        NextLessonCommand.NotifyCanExecuteChanged();
    }

    partial void OnCompletedLessonsChanged(int value) => OnPropertyChanged(nameof(CourseProgressPercent));

    partial void OnIsCompletedChanged(bool value)
    {
        OnPropertyChanged(nameof(CanMarkComplete));
        OnPropertyChanged(nameof(CanMarkAndNext));
        OnPropertyChanged(nameof(CanUnmark));
        OnPropertyChanged(nameof(CompletionLabel));
        MarkLessonCompletedCommand.NotifyCanExecuteChanged();
        MarkAndNextCommand.NotifyCanExecuteChanged();
        UnmarkLessonCompletedCommand.NotifyCanExecuteChanged();
    }

    partial void OnIsBusyChanged(bool value)
    {
        OnPropertyChanged(nameof(CanMarkComplete));
        OnPropertyChanged(nameof(CanMarkAndNext));
        OnPropertyChanged(nameof(CanUnmark));
        MarkLessonCompletedCommand.NotifyCanExecuteChanged();
        MarkAndNextCommand.NotifyCanExecuteChanged();
        UnmarkLessonCompletedCommand.NotifyCanExecuteChanged();
    }

    partial void OnIsAuthenticatedChanged(bool value)
    {
        OnPropertyChanged(nameof(CanMarkComplete));
        OnPropertyChanged(nameof(CanMarkAndNext));
        OnPropertyChanged(nameof(CanUnmark));
        OnPropertyChanged(nameof(AuthHint));
        MarkLessonCompletedCommand.NotifyCanExecuteChanged();
        MarkAndNextCommand.NotifyCanExecuteChanged();
        UnmarkLessonCompletedCommand.NotifyCanExecuteChanged();
    }
}
