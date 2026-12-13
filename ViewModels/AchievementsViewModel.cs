using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SkillUp.Services;

namespace SkillUp.ViewModels;

/// <summary>
/// Этап 6 — «Достижения»: список всех + полученные + счётчик. Только для вошедшего.
/// </summary>
public partial class AchievementsViewModel : ViewModelBase
{
    public string Heading => "Достижения";

    private readonly AchievementService _achievements = new(DatabaseService.Instance);

    [ObservableProperty] private bool _isAuthenticated;
    [ObservableProperty] private string _statusMessage = string.Empty;
    [ObservableProperty] private int _earnedCount;
    [ObservableProperty] private int _totalCount;

    public ObservableCollection<AchievementItem> All { get; } = new();
    public ObservableCollection<AchievementItem> Earned { get; } = new();

    public bool HasEarned => Earned.Count > 0;

    /// <summary>Процент полученных достижений (0–100).</summary>
    public double Percent => TotalCount == 0 ? 0 : EarnedCount * 100.0 / TotalCount;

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
            RaiseDerived();
        }
        catch (Exception ex)
        {
            StatusMessage = $"Не удалось загрузить достижения: {ex.Message}";
            All.Clear(); Earned.Clear(); EarnedCount = 0; TotalCount = 0; RaiseDerived();
        }
    }

    [RelayCommand]
    private void Refresh() => Load();

    private void RaiseDerived()
    {
        OnPropertyChanged(nameof(HasEarned));
        OnPropertyChanged(nameof(Percent));
    }
}
