using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SkillUp.Services;

namespace SkillUp.ViewModels;

/// <summary>
/// Этап 5 — «Результаты тестирования»: история попыток, поиск, фильтр по статусу,
/// сводка и разбор ответов по каждому вопросу. Только для вошедшего.
/// </summary>
public partial class TestResultsViewModel : ViewModelBase
{
    public string Heading => "Результаты тестирования";

    private readonly TestService _tests = new(DatabaseService.Instance);
    private readonly List<TestResultListItem> _all = new();

    [ObservableProperty] private bool _isAuthenticated;
    [ObservableProperty] private string _statusMessage = string.Empty;
    [ObservableProperty] private string _searchText = string.Empty;
    [ObservableProperty] private string _selectedFilter = "Все";

    [ObservableProperty] private int _attempts;
    [ObservableProperty] private double _averagePercent;
    [ObservableProperty] private int _passed;
    [ObservableProperty] private double _bestPercent;

    public string[] FilterOptions { get; } = { "Все", "Сданные", "Не сданные" };

    public ObservableCollection<TestResultListItem> Results { get; } = new();
    public ObservableCollection<QuestionResult> SelectedQuestionResults { get; } = new();

    [ObservableProperty] private TestResultListItem? _selectedResult;

    public bool HasResults => Results.Count > 0;
    public bool IsEmpty => IsAuthenticated && _all.Count == 0;
    public bool IsFilterEmpty => _all.Count > 0 && Results.Count == 0;
    public bool HasActiveFilters => !string.IsNullOrWhiteSpace(SearchText) || SelectedFilter != "Все";
    public bool HasSelectedResult => SelectedResult is not null;
    public int FailedCount => Math.Max(0, Attempts - Passed);
    public int SelectedQuestionCount => SelectedQuestionResults.Count;
    public int SelectedCorrectCount => SelectedQuestionResults.Count(q => q.IsCorrect);
    public int SelectedMistakeCount => SelectedQuestionResults.Count(q => !q.IsCorrect);
    public string FilterSummary => _all.Count == 0
        ? string.Empty
        : HasActiveFilters
            ? $"Показано {Results.Count} из {_all.Count} попыток"
            : $"Всего попыток: {_all.Count}";
    public string SelectedSummary =>
        $"Верно {SelectedCorrectCount} из {SelectedQuestionCount}; ошибок {SelectedMistakeCount}";

    public TestResultsViewModel()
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

    /// <summary>Перечитать историю + сводку. Без падений.</summary>
    public void Load()
    {
        try
        {
            IsAuthenticated = AuthService.Instance.IsAuthenticated;
            StatusMessage = string.Empty;
            _all.Clear();
            ClearDetails();

            var userId = AuthService.Instance.CurrentUser?.Id;
            if (userId is null)
            {
                ResetSummary();
                ApplyFilter();
                return;
            }

            _all.AddRange(_tests.GetResults(userId.Value));

            var s = _tests.GetSummary(userId.Value);
            Attempts = s.Attempts;
            AveragePercent = s.AveragePercent;
            Passed = s.Passed;
            BestPercent = s.BestPercent;

            ApplyFilter();
        }
        catch (Exception ex)
        {
            StatusMessage = $"Не удалось загрузить результаты: {ex.Message}";
            _all.Clear();
            ResetSummary();
            ApplyFilter();
        }
    }

    private void ApplyFilter()
    {
        var query = _all.AsEnumerable();

        if (!string.IsNullOrWhiteSpace(SearchText))
        {
            var q = SearchText.Trim();
            query = query.Where(r =>
                r.TestTitle.Contains(q, StringComparison.OrdinalIgnoreCase)
                || r.CourseTitle.Contains(q, StringComparison.OrdinalIgnoreCase));
        }

        query = SelectedFilter switch
        {
            "Сданные" => query.Where(r => r.IsPassed),
            "Не сданные" => query.Where(r => !r.IsPassed),
            _ => query,
        };

        Results.Clear();
        foreach (var r in query)
            Results.Add(r);

        RaiseDerived();
    }

    partial void OnSearchTextChanged(string value) => ApplyFilter();
    partial void OnSelectedFilterChanged(string value) => ApplyFilter();

    [RelayCommand]
    private void ResetFilters()
    {
        SearchText = string.Empty;
        SelectedFilter = "Все";
    }

    [RelayCommand]
    private void Refresh() => Load();

    [RelayCommand]
    private void OpenTests()
        => NavigationService.Instance.Request(new TestsViewModel(), "Тесты и задания");

    [RelayCommand]
    private void ShowDetails(TestResultListItem result)
    {
        try
        {
            StatusMessage = string.Empty;
            SelectedQuestionResults.Clear();
            SelectedResult = result;

            foreach (var questionResult in _tests.AnalyzeSavedResult(result.Result))
                SelectedQuestionResults.Add(questionResult);

            RaiseSelectionChanged();
        }
        catch (Exception ex)
        {
            ClearDetails();
            StatusMessage = $"Не удалось открыть разбор: {ex.Message}";
        }
    }

    [RelayCommand]
    private void ClearDetails()
    {
        SelectedResult = null;
        SelectedQuestionResults.Clear();
        RaiseSelectionChanged();
    }

    private void RaiseSelectionChanged()
    {
        OnPropertyChanged(nameof(HasSelectedResult));
        OnPropertyChanged(nameof(SelectedQuestionCount));
        OnPropertyChanged(nameof(SelectedCorrectCount));
        OnPropertyChanged(nameof(SelectedMistakeCount));
        OnPropertyChanged(nameof(SelectedSummary));
    }

    private void ResetSummary()
    {
        Attempts = 0; AveragePercent = 0; Passed = 0; BestPercent = 0;
        OnPropertyChanged(nameof(FailedCount));
    }

    private void RaiseDerived()
    {
        OnPropertyChanged(nameof(HasResults));
        OnPropertyChanged(nameof(IsEmpty));
        OnPropertyChanged(nameof(IsFilterEmpty));
        OnPropertyChanged(nameof(HasActiveFilters));
        OnPropertyChanged(nameof(FilterSummary));
        OnPropertyChanged(nameof(FailedCount));
        RaiseSelectionChanged();
    }
}
