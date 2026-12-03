using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SkillUp.Services;

namespace SkillUp.ViewModels;

/// <summary>
/// Этап 5 — «Результаты тестирования»: история попыток + сводка. Только для вошедшего.
/// </summary>
public partial class TestResultsViewModel : ViewModelBase
{
    public string Heading => "Результаты тестирования";

    private readonly TestService _tests = new(DatabaseService.Instance);

    [ObservableProperty] private bool _isAuthenticated;
    [ObservableProperty] private string _statusMessage = string.Empty;

    [ObservableProperty] private int _attempts;
    [ObservableProperty] private double _averagePercent;
    [ObservableProperty] private int _passed;
    [ObservableProperty] private double _bestPercent;

    public ObservableCollection<TestResultListItem> Results { get; } = new();

    public bool HasResults => Results.Count > 0;
    public bool IsEmpty => IsAuthenticated && Results.Count == 0;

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
            Results.Clear();

            var userId = AuthService.Instance.CurrentUser?.Id;
            if (userId is null)
            {
                ResetSummary();
                RaiseDerived();
                return;
            }

            foreach (var r in _tests.GetResults(userId.Value))
                Results.Add(r);

            var s = _tests.GetSummary(userId.Value);
            Attempts = s.Attempts;
            AveragePercent = s.AveragePercent;
            Passed = s.Passed;
            BestPercent = s.BestPercent;

            RaiseDerived();
        }
        catch (Exception ex)
        {
            StatusMessage = $"Не удалось загрузить результаты: {ex.Message}";
            Results.Clear();
            ResetSummary();
            RaiseDerived();
        }
    }

    [RelayCommand]
    private void Refresh() => Load();

    private void ResetSummary()
    {
        Attempts = 0; AveragePercent = 0; Passed = 0; BestPercent = 0;
    }

    private void RaiseDerived()
    {
        OnPropertyChanged(nameof(HasResults));
        OnPropertyChanged(nameof(IsEmpty));
    }
}
