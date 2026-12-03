using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SkillUp.Models;
using SkillUp.Services;

namespace SkillUp.ViewModels;

/// <summary>
/// Этап 4 (завершение) — «Предметы»: список предметов + переход к курсам предмета.
/// </summary>
public partial class SubjectsViewModel : ViewModelBase
{
    public string Heading => "Предметы";

    private readonly CatalogService _catalog = new(DatabaseService.Instance);

    public ObservableCollection<Subject> Subjects { get; } = new();

    [ObservableProperty] private string _statusMessage = string.Empty;

    public bool HasSubjects => Subjects.Count > 0;
    public bool IsEmpty => Subjects.Count == 0;

    public SubjectsViewModel() => Load();

    /// <summary>Прочитать предметы из БД. Без падений.</summary>
    public void Load()
    {
        try
        {
            StatusMessage = string.Empty;
            Subjects.Clear();
            foreach (var s in _catalog.GetSubjects())
                Subjects.Add(s);
            RaiseDerived();
        }
        catch (Exception ex)
        {
            StatusMessage = $"Не удалось загрузить предметы: {ex.Message}";
            Subjects.Clear();
            RaiseDerived();
        }
    }

    /// <summary>Открыть каталог, отфильтрованный по выбранному предмету.</summary>
    [RelayCommand]
    private void OpenSubject(int subjectId)
    {
        var subject = _catalog.GetSubjects().FirstOrDefault(s => s.Id == subjectId);

        var catalog = new CatalogViewModel();
        catalog.SelectedSubject = subject; // OnSelectedSubjectChanged -> Reload(filtered)

        NavigationService.Instance.Request(catalog, subject is null ? "Каталог курсов" : subject.Name);
    }

    [RelayCommand]
    private void Refresh() => Load();

    private void RaiseDerived()
    {
        OnPropertyChanged(nameof(HasSubjects));
        OnPropertyChanged(nameof(IsEmpty));
    }
}
