using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SkillUp.Models;
using SkillUp.Services;

namespace SkillUp.ViewModels;

/// <summary>
/// Адаптивное повторение карточками (SM-2). «Что повторить сегодня».
/// Локально; только для вошедшего; без платных API.
/// </summary>
public partial class ReviewViewModel : ViewModelBase
{
    public string Heading => "Повторение (карточки)";

    private readonly ReviewService _review = new(DatabaseService.Instance);

    [ObservableProperty] private bool _isAuthenticated;
    [ObservableProperty] private string _statusMessage = string.Empty;
    [ObservableProperty] private string _errorMessage = string.Empty;
    [ObservableProperty] private ReviewCard? _current;
    [ObservableProperty] private bool _showBack;
    [ObservableProperty] private int _dueCount;
    [ObservableProperty] private int _totalCount;
    [ObservableProperty] private int _reviewedThisSession;

    // новая своя карточка
    [ObservableProperty] private string _newFront = string.Empty;
    [ObservableProperty] private string _newBack = string.Empty;

    public ObservableCollection<ReviewCard> Due { get; } = new();
    public bool HasCurrent => Current is not null;
    public bool IsEmpty => IsAuthenticated && !HasCurrent;

    public ReviewViewModel()
    {
        _isAuthenticated = AuthService.Instance.IsAuthenticated;
        AuthService.Instance.Changed += OnAuthChanged;
        Load();
    }

    private void OnAuthChanged() { IsAuthenticated = AuthService.Instance.IsAuthenticated; Load(); }

    public void Load()
    {
        try
        {
            IsAuthenticated = AuthService.Instance.IsAuthenticated;
            ErrorMessage = string.Empty;
            Due.Clear();
            Current = null;
            ShowBack = false;

            var uid = AuthService.Instance.CurrentUser?.Id;
            if (uid is null) { DueCount = 0; TotalCount = 0; RaiseDerived(); return; }

            var due = _review.GetDue(uid.Value);
            foreach (var c in due) Due.Add(c);
            DueCount = _review.CountDue(uid.Value);
            TotalCount = _review.CountTotal(uid.Value);
            Next();
            RaiseDerived();
        }
        catch (Exception ex) { ErrorMessage = $"Не удалось загрузить карточки: {ex.Message}"; }
    }

    /// <summary>Показать ответ (обратную сторону).</summary>
    [RelayCommand] private void RevealBack() => ShowBack = true;

    /// <summary>Оценить карточку 0..5 (SM-2) и перейти к следующей. Только для вошедшего.
    /// Принимаем object: XAML передаёт CommandParameter как строку.</summary>
    [RelayCommand]
    private void Review(object? value)
    {
        if (Current is null) return;
        int quality = value switch
        {
            int i => i,
            string s when int.TryParse(s, out var p) => p,
            _ => 0,
        };
        var uid = AuthService.Instance.CurrentUser?.Id;
        if (uid is null) { ErrorMessage = "Войдите в аккаунт."; return; }

        try
        {
            var res = _review.Review(Current.Id, quality, DateOnly.FromDateTime(DateTime.Today));
            ReviewedThisSession++;
            StatusMessage = quality >= 3
                ? $"Верно. Следующее повторение через {res.IntervalDays} дн."
                : "Снова. Вернёмся завтра.";
            // убрать текущую из очереди
            if (Due.Count > 0) Due.RemoveAt(0);
            DueCount = _review.CountDue(uid.Value);
            Next();
            RaiseDerived();
        }
        catch (Exception ex) { ErrorMessage = $"Не удалось сохранить оценку: {ex.Message}"; }
    }

    /// <summary>Добавить свою карточку.</summary>
    [RelayCommand]
    private void AddCustomCard()
    {
        var uid = AuthService.Instance.CurrentUser?.Id;
        if (uid is null) { ErrorMessage = "Войдите в аккаунт."; return; }
        if (string.IsNullOrWhiteSpace(NewFront)) { ErrorMessage = "Введите лицевую сторону."; return; }
        try
        {
            _review.AddCard(uid.Value, "Custom", null, NewFront.Trim(), NewBack.Trim());
            NewFront = string.Empty; NewBack = string.Empty;
            StatusMessage = "Карточка добавлена.";
            Load();
        }
        catch (Exception ex) { ErrorMessage = ex.Message; }
    }

    /// <summary>Импортировать все вопросы тестов как карточки (без дублей).</summary>
    [RelayCommand]
    private void ImportQuestions()
    {
        var uid = AuthService.Instance.CurrentUser?.Id;
        if (uid is null) { ErrorMessage = "Войдите в аккаунт."; return; }
        try
        {
            var n = _review.ImportQuestionsAsCards(uid.Value);
            StatusMessage = $"Импортировано вопросов: {n}.";
            Load();
        }
        catch (Exception ex) { ErrorMessage = ex.Message; }
    }

    [RelayCommand] private void Refresh() => Load();

    private void Next()
    {
        Current = Due.Count > 0 ? Due[0] : null;
        ShowBack = false;
    }

    private void RaiseDerived()
    {
        OnPropertyChanged(nameof(HasCurrent));
        OnPropertyChanged(nameof(IsEmpty));
    }

    partial void OnCurrentChanged(ReviewCard? value) => OnPropertyChanged(nameof(HasCurrent));
    partial void OnIsAuthenticatedChanged(bool value) => OnPropertyChanged(nameof(IsEmpty));
}
