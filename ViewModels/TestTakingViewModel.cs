using System.Collections.ObjectModel;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SkillUp.Models;
using SkillUp.Services;

namespace SkillUp.ViewModels;

/// <summary>
/// Этап 5 — прохождение теста. Типы вопросов, автопроверка, баллы/%, проходной балл,
/// сохранение результата, опциональный лимит времени. Только для авторизованного.
/// </summary>
public partial class TestTakingViewModel : ViewModelBase, IDisposable
{
    public string Heading => "Прохождение теста";

    private readonly TestService _tests = new(DatabaseService.Instance);

    [ObservableProperty] private Test? _test;
    [ObservableProperty] private string _testTitle = string.Empty;
    [ObservableProperty] private string _courseTitle = string.Empty;
    [ObservableProperty] private string _description = string.Empty;
    [ObservableProperty] private int _passingScore = 60;

    [ObservableProperty] private bool _isBusy;
    [ObservableProperty] private bool _isAuthenticated;
    [ObservableProperty] private string _statusMessage = string.Empty;
    [ObservableProperty] private string _errorMessage = string.Empty;

    // Таймер
    [ObservableProperty] private int _remainingSeconds;
    [ObservableProperty] private bool _hasTimeLimit;
    [ObservableProperty] private bool _isTimeUp;
    private DispatcherTimer? _timer;

    // Результат после сдачи
    [ObservableProperty] private bool _isFinished;
    [ObservableProperty] private TestResult? _lastResult;

    // Этап A1 — разбор ошибок + тренировка только неправильных (не сохраняется)
    [ObservableProperty] private bool _isPracticeMode;
    [ObservableProperty] private int _practiceCorrect;
    [ObservableProperty] private int _practiceTotal;
    public ObservableCollection<QuestionResult> Mistakes { get; } = new();
    public bool HasMistakes => Mistakes.Count > 0;
    public int MistakeCount => Mistakes.Count;

    /// <summary>Вопросы теста.</summary>
    public ObservableCollection<QuestionViewModel> Questions { get; } = new();

    public int TotalQuestions => Questions.Count;
    public int TotalPoints => Questions.Sum(q => q.Points);
    public bool CanSubmit => IsAuthenticated && !IsBusy && Questions.Count > 0 && !IsFinished;
    public string TimeLimitLabel => !HasTimeLimit ? "Без лимита времени"
        : $"Осталось: {RemainingSeconds / 60:D2}:{RemainingSeconds % 60:D2}";

    public TestTakingViewModel()
    {
        _isAuthenticated = AuthService.Instance.IsAuthenticated;
        AuthService.Instance.Changed += OnAuthChanged;
    }

    private void OnAuthChanged()
    {
        IsAuthenticated = AuthService.Instance.IsAuthenticated;
        OnPropertyChanged(nameof(CanSubmit));
        SubmitCommand.NotifyCanExecuteChanged();
    }

    /// <summary>Загрузить тест + вопросы. Без падений.</summary>
    public void Load(int testId)
    {
        StopTimer();
        try
        {
            IsBusy = true;
            ErrorMessage = string.Empty;
            StatusMessage = string.Empty;
            IsFinished = false;
            LastResult = null;
            IsPracticeMode = false;
            Mistakes.Clear();
            Questions.Clear();

            IsAuthenticated = AuthService.Instance.IsAuthenticated;

            var test = _tests.GetTest(testId);
            if (test is null)
            {
                Test = null;
                ErrorMessage = "Тест не найден.";
                return;
            }

            Test = test;
            TestTitle = test.Title;
            Description = test.Description;
            PassingScore = test.PassingScore;
            CourseTitle = _tests.GetCourseTitle(test.CourseId);

            foreach (var q in _tests.GetQuestions(testId))
                Questions.Add(new QuestionViewModel(q));

            HasTimeLimit = test.TimeLimitMinutes > 0;
            RemainingSeconds = test.TimeLimitMinutes * 60;
            IsTimeUp = false;

            if (HasTimeLimit)
                StartTimer();

            RaiseDerived();
        }
        catch (Exception ex)
        {
            ErrorMessage = $"Не удалось загрузить тест: {ex.Message}";
        }
        finally
        {
            IsBusy = false;
            OnPropertyChanged(nameof(CanSubmit));
            SubmitCommand.NotifyCanExecuteChanged();
        }
    }

    /// <summary>Сдать тест: автопроверка + сохранение результата. Только для вошедшего. Без падений.
    /// В режиме тренировки (`IsPracticeMode`) — НЕ сохраняет `TestResult`, только проверяет.</summary>
    [RelayCommand(CanExecute = nameof(CanSubmit))]
    private void Submit()
    {
        // Этап A1 — тренировка только неправильных (без сохранения)
        if (IsPracticeMode)
        {
            CheckPractice();
            return;
        }

        var user = AuthService.Instance.CurrentUser;
        if (user is null)
        {
            StatusMessage = "Войдите в аккаунт, чтобы сохранить результат.";
            return;
        }
        if (Test is null || Questions.Count == 0 || IsBusy || IsFinished)
            return;

        try
        {
            IsBusy = true;
            StopTimer();
            ErrorMessage = string.Empty;

            var answers = new Dictionary<int, string>();
            foreach (var q in Questions)
                answers[q.Question.Id] = q.GetAnswer();

            var result = _tests.SubmitTest(user.Id, Test.Id, answers, timedOut: IsTimeUp);

            LastResult = result;
            IsFinished = true;
            StatusMessage = result.Passed ? "Тест пройден!" : "Тест не пройден.";

            // Этап A1 — разбор ошибок (какие неверно + правильный ответ)
            Mistakes.Clear();
            foreach (var m in _tests.AnalyzeMistakes(Test.Id, answers).Where(x => !x.IsCorrect))
                Mistakes.Add(m);

            RaiseDerived();
        }
        catch (Exception ex)
        {
            ErrorMessage = $"Не удалось сохранить результат: {ex.Message}";
        }
        finally
        {
            IsBusy = false;
            OnPropertyChanged(nameof(CanSubmit));
            SubmitCommand.NotifyCanExecuteChanged();
        }
    }

    /// <summary>Этап A1 — повторить только неправильные вопросы. Тренировка, НЕ сохраняется.</summary>
    [RelayCommand]
    private void RetryMistakes()
    {
        var wrong = Mistakes.Select(m => m.Question).GroupBy(q => q.Id).Select(g => g.First()).ToList();
        if (wrong.Count == 0) return;

        Questions.Clear();
        foreach (var q in wrong)
            Questions.Add(new QuestionViewModel(q));

        Mistakes.Clear();
        IsPracticeMode = true;
        IsFinished = false;
        LastResult = null;
        PracticeCorrect = 0;
        PracticeTotal = wrong.Count;
        StatusMessage = "Тренировка: повторите неправильные (результат не сохраняется).";
        RaiseDerived();
        OnPropertyChanged(nameof(CanSubmit));
        SubmitCommand.NotifyCanExecuteChanged();
    }

    /// <summary>Проверить тренировку без сохранения.</summary>
    private void CheckPractice()
    {
        int correct = 0;
        foreach (var q in Questions)
            if (SkillUp.Services.AnswerChecker.IsCorrect(q.Question, q.GetAnswer()))
                correct++;

        PracticeCorrect = correct;
        PracticeTotal = Questions.Count;
        IsFinished = true;
        StatusMessage = $"Тренировка: {correct} из {PracticeTotal} верно (не сохранено).";
        RaiseDerived();
        OnPropertyChanged(nameof(CanSubmit));
        SubmitCommand.NotifyCanExecuteChanged();
    }

    /// <summary>Начать заново (новая попытка, полный тест, с сохранением).</summary>
    [RelayCommand]
    private void Restart()
    {
        if (Test is not null)
            Load(Test.Id);
    }

    /// <summary>Вернуться к списку тестов.</summary>
    [RelayCommand]
    private void BackToTests()
    {
        StopTimer();
        NavigationService.Instance.Request(new TestsViewModel(), "Тесты и задания");
    }

    /// <summary>Открыть «Результаты».</summary>
    [RelayCommand]
    private void OpenResults()
    {
        NavigationService.Instance.Request(new TestResultsViewModel(), "Результаты тестирования");
    }

    // ---------- таймер ----------

    private void StartTimer()
    {
        _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _timer.Tick += OnTimerTick;
        _timer.Start();
    }

    private void OnTimerTick(object? sender, EventArgs e)
    {
        if (RemainingSeconds > 0)
        {
            RemainingSeconds--;
            OnPropertyChanged(nameof(TimeLimitLabel));
        }

        if (RemainingSeconds <= 0 && !IsTimeUp)
        {
            IsTimeUp = true;
            StopTimer();
            StatusMessage = "Время вышло.";
            // авто-сдача того, что успели ответить
            Submit();
        }
    }

    private void StopTimer()
    {
        if (_timer is not null)
        {
            _timer.Stop();
            _timer.Tick -= OnTimerTick;
            _timer = null;
        }
    }

    private void RaiseDerived()
    {
        OnPropertyChanged(nameof(TotalQuestions));
        OnPropertyChanged(nameof(TotalPoints));
        OnPropertyChanged(nameof(CanSubmit));
        OnPropertyChanged(nameof(TimeLimitLabel));
        OnPropertyChanged(nameof(HasTimeLimit));
        OnPropertyChanged(nameof(HasMistakes));
        OnPropertyChanged(nameof(MistakeCount));
        OnPropertyChanged(nameof(IsPracticeMode));
    }

    partial void OnRemainingSecondsChanged(int value) => OnPropertyChanged(nameof(TimeLimitLabel));
    partial void OnHasTimeLimitChanged(bool value) => OnPropertyChanged(nameof(TimeLimitLabel));
    partial void OnIsFinishedChanged(bool value) { OnPropertyChanged(nameof(CanSubmit)); SubmitCommand.NotifyCanExecuteChanged(); }
    partial void OnIsAuthenticatedChanged(bool value) { OnPropertyChanged(nameof(CanSubmit)); SubmitCommand.NotifyCanExecuteChanged(); }
    partial void OnIsBusyChanged(bool value) { OnPropertyChanged(nameof(CanSubmit)); SubmitCommand.NotifyCanExecuteChanged(); }

    public void Dispose() => StopTimer();
}
