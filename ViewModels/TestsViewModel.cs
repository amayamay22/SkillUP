using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SkillUp.Services;

namespace SkillUp.ViewModels;

/// <summary>
/// Этап 5 — «Тесты и задания»: список тестов, поиск, фильтр по статусу,
/// сводка по прохождению и переход к тесту/результатам.
/// </summary>
public partial class TestsViewModel : ViewModelBase
{
    public string Heading => "Тесты и задания";

    private readonly TestService _tests = new(DatabaseService.Instance);
    private readonly List<TestListItem> _all = new();

    [ObservableProperty] private bool _isAuthenticated;
    [ObservableProperty] private string _statusMessage = string.Empty;

    [ObservableProperty] private string _searchText = string.Empty;
    [ObservableProperty] private string _selectedFilter = "Все";

    [ObservableProperty] private int _totalTests;
    [ObservableProperty] private int _passedTests;
    [ObservableProperty] private int _attemptedTests;

    public string[] FilterOptions { get; } = { "Все", "Не сданы", "Сданы" };

    public ObservableCollection<TestListItem> Tests { get; } = new();

    public bool HasTests => Tests.Count > 0;
    public bool IsEmpty => TotalTests == 0;
    public bool IsFilterEmpty => TotalTests > 0 && Tests.Count == 0;
    public bool HasActiveFilters => !string.IsNullOrWhiteSpace(SearchText) || SelectedFilter != "Все";
    public int NotPassedTests => Math.Max(0, TotalTests - PassedTests);
    public string SummaryLabel => TotalTests == 0
        ? "Тестов пока нет"
        : $"Пройдено {PassedTests} из {TotalTests} · попыток было у {AttemptedTests}";

    public TestsViewModel()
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

    /// <summary>Прочитать тесты. Без падений.</summary>
    public void Load()
    {
        try
        {
            IsAuthenticated = AuthService.Instance.IsAuthenticated;
            StatusMessage = string.Empty;

            var userId = AuthService.Instance.CurrentUser?.Id;
            _all.Clear();
            _all.AddRange(_tests.GetTests(userId));

            TotalTests = _all.Count;
            PassedTests = _all.Count(t => t.IsPassed);
            AttemptedTests = _all.Count(t => t.Attempts > 0);

            ApplyFilter();
        }
        catch (Exception ex)
        {
            StatusMessage = $"Не удалось загрузить тесты: {ex.Message}";
            _all.Clear();
            Tests.Clear();
            TotalTests = PassedTests = AttemptedTests = 0;
            RaiseDerived();
        }
    }

    private void ApplyFilter()
    {
        var query = _all.AsEnumerable();

        if (!string.IsNullOrWhiteSpace(SearchText))
        {
            var q = SearchText.Trim();
            query = query.Where(t =>
                t.Test.Title.Contains(q, StringComparison.OrdinalIgnoreCase)
                || t.CourseTitle.Contains(q, StringComparison.OrdinalIgnoreCase)
                || (t.Test.Description ?? string.Empty).Contains(q, StringComparison.OrdinalIgnoreCase));
        }

        query = SelectedFilter switch
        {
            "Сданы" => query.Where(t => t.IsPassed),
            "Не сданы" => query.Where(t => !t.IsPassed),
            _ => query,
        };

        Tests.Clear();
        foreach (var t in query)
            Tests.Add(t);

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

    /// <summary>Открыть страницу прохождения теста.</summary>
    [RelayCommand]
    private void OpenTest(int testId)
    {
        if (testId <= 0) return;
        var vm = new TestTakingViewModel();
        vm.Load(testId);
        NavigationService.Instance.Request(vm, "Прохождение теста");
    }

    [RelayCommand]
    private void OpenResults()
        => NavigationService.Instance.Request(new TestResultsViewModel(), "Результаты тестирования");

    [RelayCommand]
    private void Refresh() => Load();

    private void RaiseDerived()
    {
        OnPropertyChanged(nameof(HasTests));
        OnPropertyChanged(nameof(IsEmpty));
        OnPropertyChanged(nameof(IsFilterEmpty));
        OnPropertyChanged(nameof(HasActiveFilters));
        OnPropertyChanged(nameof(NotPassedTests));
        OnPropertyChanged(nameof(SummaryLabel));
    }
}
