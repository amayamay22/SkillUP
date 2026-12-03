using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SkillUp.Services;

namespace SkillUp.ViewModels;

/// <summary>
/// Этап 5 — «Тесты и задания»: список тестов + переход к прохождению.
/// </summary>
public partial class TestsViewModel : ViewModelBase
{
    public string Heading => "Тесты и задания";

    private readonly TestService _tests = new(DatabaseService.Instance);

    [ObservableProperty] private bool _isAuthenticated;
    [ObservableProperty] private string _statusMessage = string.Empty;

    public ObservableCollection<TestListItem> Tests { get; } = new();

    public bool HasTests => Tests.Count > 0;
    public bool IsEmpty => Tests.Count == 0;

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
            Tests.Clear();
            foreach (var t in _tests.GetTests(userId))
                Tests.Add(t);

            RaiseDerived();
        }
        catch (Exception ex)
        {
            StatusMessage = $"Не удалось загрузить тесты: {ex.Message}";
            Tests.Clear();
            RaiseDerived();
        }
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
    private void Refresh() => Load();

    private void RaiseDerived()
    {
        OnPropertyChanged(nameof(HasTests));
        OnPropertyChanged(nameof(IsEmpty));
    }
}
