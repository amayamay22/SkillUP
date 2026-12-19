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
    private int _totalSeconds;
    private DispatcherTimer? _timer;

    // Прогресс ответов
    [ObservableProperty] private int _answeredCount;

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

    public bool HasTest => Test is not null;
    public bool HasQuestions => TotalQuestions > 0;
    public int TotalQuestions => Questions.Count;
    public int TotalPoints => Questions.Sum(q => q.Points);
    public int UnansweredCount => Math.Max(0, TotalQuestions - AnsweredCount);
    public double AnswerProgressPercent => TotalQuestions == 0
        ? 0
        : Math.Round(100.0 * AnsweredCount / TotalQuestions, 0);
    public string AnswerProgressLabel => $"Отвечено {AnsweredCount} из {TotalQuestions}";
    public string UnansweredHint => UnansweredCount == 1
        ? "Остался 1 вопрос без ответа — он будет засчитан как неверный."
        : $"Без ответа осталось вопросов: {UnansweredCount}. Они будут засчитаны как неверные.";
    public bool HasUnanswered => !IsFinished && TotalQuestions > 0 && UnansweredCount > 0;

    public bool CanSubmit => IsAuthenticated && !IsBusy && Questions.Count > 0 && !IsFinished;
    public string TimeLimitLabel => !HasTimeLimit ? "Без лимита времени"
        : $"Осталось: {Math.Max(0, RemainingSeconds) / 60:D2}:{Math.Max(0, RemainingSeconds) % 60:D2}";
    public double TimePercent => !HasTimeLimit || _totalSeconds <= 0
        ? 0
        : Math.Clamp(100.0 * RemainingSeconds / _totalSeconds, 0, 100);
    public bool IsLowTime => HasTimeLimit && !IsFinished && RemainingSeconds <= 60;

    // ----- Итоги -----
    public bool IsNormalResult => IsFinished && !IsPracticeMode && LastResult is not null;
    public bool IsPracticeResult => IsFinished && IsPracticeMode;
    public bool ResultPassed => LastResult?.Passed == true;
    public string ResultPercentLabel => LastResult is null ? string.Empty : $"{LastResult.Percent:0}%";
    public string ResultScoreLabel => LastResult is null
        ? string.Empty
        : $"{LastResult.Score} из {LastResult.MaxScore} баллов";
    public string ResultThresholdLabel => $"Проходной порог: {PassingScore}%";
    public string ResultGradeLabel
    {
        get
        {
            if (LastResult is null) return string.Empty;
            if (IsPracticeMode) return "Тренировка";
            var p = LastResult.Percent;
            var grade = p >= 90 ? "Отличный результат" : p >= 75 ? "Хороший результат" : p >= PassingScore ? "Тест пройден" : "Стоит повторить материал";
            return LastResult.Passed ? $"{grade} · тест сдан" : grade;
        }
    }
    public string PracticeSummary => $"Тренировка: {PracticeCorrect} из {PracticeTotal} верно";
    public bool PracticeAllCorrect => PracticeTotal > 0 && PracticeCorrect == PracticeTotal;
    public string PracticeHint => PracticeAllCorrect
        ? "Отлично! Все ошибки разобраны. Можно пройти тест заново — теперь результат сохранится."
        : "Разберите ошибки ещё раз и попробуйте пройти тест полностью.";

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

    private void OnQuestionAnswerChanged()
    {
        AnsweredCount = Questions.Count(q => q.HasAnswer);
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
            AnsweredCount = 0;
            IsTimeUp = false;

            IsAuthenticated = AuthService.Instance.IsAuthenticated;

            var test = _tests.GetTest(testId);
            if (test is null)
            {
                Test = null;
                ErrorMessage = "Тест не найден.";
                RaiseDerived();
                return;
            }

            Test = test;
            TestTitle = test.Title;
            Description = test.Description;
            PassingScore = test.PassingScore;
            CourseTitle = _tests.GetCourseTitle(test.CourseId);

            foreach (var q in _tests.GetQuestions(testId))
            {
                var qvm = new QuestionViewModel(q) { Number = Questions.Count + 1 };
                qvm.AnswerChanged += OnQuestionAnswerChanged;
                Questions.Add(qvm);
            }

            HasTimeLimit = test.TimeLimitMinutes > 0;
            RemainingSeconds = test.TimeLimitMinutes * 60;
            _totalSeconds = RemainingSeconds;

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
            AnsweredCount = Questions.Count(q => q.HasAnswer);

            var answers = new Dictionary<int, string>();
            foreach (var q in Questions)
                answers[q.Question.Id] = q.GetAnswer();

            var result = _tests.SubmitTest(user.Id, Test.Id, answers, timedOut: IsTimeUp);

            LastResult = result;
            IsFinished = true;
            StatusMessage = IsTimeUp
                ? (result.Passed ? "Время вышло — тест всё равно пройден!" : "Время вышло. Тест не пройден.")
                : (result.Passed ? "Тест пройден!" : "Тест не пройден.");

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

        StopTimer();
        HasTimeLimit = false;
        IsTimeUp = false;

        Questions.Clear();
        foreach (var q in wrong)
        {
            var qvm = new QuestionViewModel(q) { Number = Questions.Count + 1 };
            qvm.AnswerChanged += OnQuestionAnswerChanged;
            Questions.Add(qvm);
        }

        Mistakes.Clear();
        IsPracticeMode = true;
        IsFinished = false;
        LastResult = null;
        AnsweredCount = 0;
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

        AnsweredCount = Questions.Count(q => q.HasAnswer);
        PracticeCorrect = correct;
        PracticeTotal = Questions.Count;
        IsFinished = true;
        StatusMessage = PracticeAllCorrect
            ? "Все ошибки разобраны!"
            : $"Тренировка: {correct} из {PracticeTotal} верно (не сохранено).";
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
        StopTimer();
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
        if (IsFinished || IsPracticeMode)
        {
            StopTimer();
            return;
        }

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
        OnPropertyChanged(nameof(HasTest));
        OnPropertyChanged(nameof(HasQuestions));
        OnPropertyChanged(nameof(TotalQuestions));
        OnPropertyChanged(nameof(TotalPoints));
        OnPropertyChanged(nameof(UnansweredCount));
        OnPropertyChanged(nameof(AnswerProgressPercent));
        OnPropertyChanged(nameof(AnswerProgressLabel));
        OnPropertyChanged(nameof(UnansweredHint));
        OnPropertyChanged(nameof(HasUnanswered));
        OnPropertyChanged(nameof(CanSubmit));
        OnPropertyChanged(nameof(TimeLimitLabel));
        OnPropertyChanged(nameof(TimePercent));
        OnPropertyChanged(nameof(IsLowTime));
        OnPropertyChanged(nameof(HasTimeLimit));
        OnPropertyChanged(nameof(HasMistakes));
        OnPropertyChanged(nameof(MistakeCount));
        OnPropertyChanged(nameof(IsPracticeMode));
        RaiseResultChanged();
    }

    private void RaiseResultChanged()
    {
        OnPropertyChanged(nameof(IsNormalResult));
        OnPropertyChanged(nameof(IsPracticeResult));
        OnPropertyChanged(nameof(ResultPassed));
        OnPropertyChanged(nameof(ResultPercentLabel));
        OnPropertyChanged(nameof(ResultScoreLabel));
        OnPropertyChanged(nameof(ResultThresholdLabel));
        OnPropertyChanged(nameof(ResultGradeLabel));
        OnPropertyChanged(nameof(PracticeSummary));
        OnPropertyChanged(nameof(PracticeAllCorrect));
        OnPropertyChanged(nameof(PracticeHint));
    }

    partial void OnTestChanged(Test? value) => OnPropertyChanged(nameof(HasTest));
    partial void OnRemainingSecondsChanged(int value)
    {
        OnPropertyChanged(nameof(TimeLimitLabel));
        OnPropertyChanged(nameof(TimePercent));
        OnPropertyChanged(nameof(IsLowTime));
    }

    partial void OnHasTimeLimitChanged(bool value)
    {
        OnPropertyChanged(nameof(TimeLimitLabel));
        OnPropertyChanged(nameof(TimePercent));
        OnPropertyChanged(nameof(IsLowTime));
    }

    partial void OnAnsweredCountChanged(int value)
    {
        OnPropertyChanged(nameof(UnansweredCount));
        OnPropertyChanged(nameof(AnswerProgressPercent));
        OnPropertyChanged(nameof(AnswerProgressLabel));
        OnPropertyChanged(nameof(UnansweredHint));
        OnPropertyChanged(nameof(HasUnanswered));
    }

    partial void OnLastResultChanged(TestResult? value) => RaiseResultChanged();

    partial void OnIsFinishedChanged(bool value)
    {
        OnPropertyChanged(nameof(CanSubmit));
        OnPropertyChanged(nameof(HasUnanswered));
        OnPropertyChanged(nameof(IsLowTime));
        RaiseResultChanged();
        SubmitCommand.NotifyCanExecuteChanged();
    }

    partial void OnIsPracticeModeChanged(bool value) => RaiseResultChanged();
    partial void OnPracticeCorrectChanged(int value) => RaiseResultChanged();
    partial void OnPracticeTotalChanged(int value) => RaiseResultChanged();
    partial void OnIsAuthenticatedChanged(bool value) { OnPropertyChanged(nameof(CanSubmit)); SubmitCommand.NotifyCanExecuteChanged(); }
    partial void OnIsBusyChanged(bool value) { OnPropertyChanged(nameof(CanSubmit)); SubmitCommand.NotifyCanExecuteChanged(); }

    public void Dispose() => StopTimer();
}
