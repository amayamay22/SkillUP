using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SkillUp.Services;

namespace SkillUp.ViewModels;

/// <summary>
/// Этап 6 — «Достижения»: коллекция наград, прогресс, фильтры
/// «Все / Полученные / В процессе» и ближайшая цель. Только для вошедшего.
/// </summary>
public partial class AchievementsViewModel : ViewModelBase
{
    public string Heading => "Достижения";

    private readonly AchievementService _achievements = new(DatabaseService.Instance);

    [ObservableProperty] private bool _isAuthenticated;
    [ObservableProperty] private string _statusMessage = string.Empty;
    [ObservableProperty] private int _earnedCount;
    [ObservableProperty] private int _totalCount;
    [ObservableProperty] private string _selectedFilter = "Все";
    [ObservableProperty] private string _nextGoalTitle = string.Empty;
    [ObservableProperty] private string _nextGoalDescription = string.Empty;

    public ObservableCollection<AchievementItem> All { get; } = new();
    public ObservableCollection<AchievementItem> Earned { get; } = new();
    public ObservableCollection<AchievementItem> VisibleAchievements { get; } = new();

    public bool HasEarned => Earned.Count > 0;

    // ---- Фильтры ----
    public bool IsFilterAll => SelectedFilter == "Все";
    public bool IsFilterEarned => SelectedFilter == "Полученные";
    public bool IsFilterInProgress => SelectedFilter == "В процессе";
    public bool HasVisibleAchievements => VisibleAchievements.Count > 0;
    public bool IsFilterEmpty => All.Count > 0 && VisibleAchievements.Count == 0;
    public string FilterSummary => SelectedFilter switch
    {
        "Полученные" => $"Получено: {EarnedCount}",
        "В процессе" => $"Осталось открыть: {RemainingCount}",
        _ => $"Показано: {VisibleAchievements.Count} из {TotalCount}",
    };

    /// <summary>Процент полученных достижений (0–100).</summary>
    public double Percent => TotalCount == 0 ? 0 : EarnedCount * 100.0 / TotalCount;
    public string PercentLabel => $"{Percent:0}%";
    public int RemainingCount => Math.Max(0, TotalCount - EarnedCount);
    public bool HasNextGoal => !string.IsNullOrWhiteSpace(NextGoalTitle);
    public string SummaryLabel => TotalCount == 0
        ? "Достижения пока не настроены"
        : $"Получено {EarnedCount} из {TotalCount} · {PercentLabel}";

    public AchievementsViewModel()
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

    /// <summary>Перечитать достижения; при входе — сначала дорассчитать выдачу. Без падений.</summary>
    public void Load()
    {
        try
        {
            IsAuthenticated = AuthService.Instance.IsAuthenticated;
            StatusMessage = string.Empty;
            All.Clear();
            Earned.Clear();
            VisibleAchievements.Clear();
            NextGoalTitle = string.Empty;
            NextGoalDescription = string.Empty;

            var userId = AuthService.Instance.CurrentUser?.Id;
            if (userId is null)
            {
                EarnedCount = 0; TotalCount = 0; RaiseDerived();
                return;
            }

            // добрать выдачу на случай, если что-то уже выполнено
            try { _achievements.CheckAndAward(userId.Value); } catch { /* не критично */ }

            var list = _achievements.GetAchievements(userId.Value);
            foreach (var a in list) All.Add(a);
            foreach (var a in list.Where(a => a.IsEarned)) Earned.Add(a);

            EarnedCount = _achievements.CountEarned(userId.Value);
            TotalCount = list.Count;

            var next = list.FirstOrDefault(a => !a.IsEarned);
            if (next is not null)
            {
                NextGoalTitle = next.Achievement.Title;
                NextGoalDescription = next.Achievement.Description;
            }

            ApplyFilter();
        }
        catch (Exception ex)
        {
            StatusMessage = $"Не удалось загрузить достижения: {ex.Message}";
            All.Clear(); Earned.Clear(); VisibleAchievements.Clear(); EarnedCount = 0; TotalCount = 0;
            NextGoalTitle = string.Empty; NextGoalDescription = string.Empty;
            RaiseDerived();
        }
    }

    [RelayCommand]
    private void SetFilter(string filter)
    {
        if (!string.IsNullOrWhiteSpace(filter))
            SelectedFilter = filter;
    }

    [RelayCommand]
    private void ResetFilter() => SelectedFilter = "Все";

    partial void OnSelectedFilterChanged(string value)
    {
        ApplyFilter();
        RaiseDerived();
    }

    private void ApplyFilter()
    {
        VisibleAchievements.Clear();
        IEnumerable<AchievementItem> query = All;
        if (SelectedFilter == "Полученные")
            query = All.Where(a => a.IsEarned);
        else if (SelectedFilter == "В процессе")
            query = All.Where(a => !a.IsEarned);

        foreach (var a in query)
            VisibleAchievements.Add(a);
    }

    [RelayCommand]
    private void Refresh() => Load();

    private void RaiseDerived()
    {
        OnPropertyChanged(nameof(HasEarned));
        OnPropertyChanged(nameof(Percent));
        OnPropertyChanged(nameof(PercentLabel));
        OnPropertyChanged(nameof(RemainingCount));
        OnPropertyChanged(nameof(HasNextGoal));
        OnPropertyChanged(nameof(SummaryLabel));
        OnPropertyChanged(nameof(IsFilterAll));
        OnPropertyChanged(nameof(IsFilterEarned));
        OnPropertyChanged(nameof(IsFilterInProgress));
        OnPropertyChanged(nameof(HasVisibleAchievements));
        OnPropertyChanged(nameof(IsFilterEmpty));
        OnPropertyChanged(nameof(FilterSummary));
    }
}
