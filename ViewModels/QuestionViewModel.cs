using System.Collections.ObjectModel;
using System.Text.Json;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SkillUp.Models;

namespace SkillUp.ViewModels;

/// <summary>Вариант ответа.</summary>
public partial class OptionItemViewModel : ObservableObject
{
    public int Index { get; init; }
    public string Text { get; init; } = string.Empty;
    [ObservableProperty] private bool _isSelected;
}

/// <summary>Один вопрос в прохождении теста + состояние ответа.</summary>
public partial class QuestionViewModel : ObservableObject
{
    public Question Question { get; }

    public string Text => Question.Text;
    public QuestionType Type => Question.Type;
    public int Points => Question.Points;
    public bool IsSingle => Question.Type == QuestionType.SingleChoice;
    public bool IsMultiple => Question.Type == QuestionType.MultipleChoice;
    public bool IsText => Question.Type == QuestionType.Text;

    public ObservableCollection<OptionItemViewModel> Options { get; } = new();

    [ObservableProperty] private string _textAnswer = string.Empty;

    public QuestionViewModel(Question question)
    {
        Question = question;

        if (question.Type != QuestionType.Text)
        {
            var opts = Services.AnswerChecker.ParseOptions(question.OptionsJson);
            for (int i = 0; i < opts.Count; i++)
                Options.Add(new OptionItemViewModel { Index = i, Text = opts[i] });
        }
    }

    /// <summary>Одиночный выбор: снять остальные, выбрать этот.</summary>
    [RelayCommand]
    public void SelectSingle(OptionItemViewModel option)
    {
        if (option is null) return;
        foreach (var o in Options) o.IsSelected = false;
        option.IsSelected = true;
    }

    /// <summary>Множественный выбор: переключить вариант.</summary>
    public void ToggleMultiple(OptionItemViewModel option) => option.IsSelected = !option.IsSelected;

    /// <summary>Ответ пользователя в формате для <see cref="Services.AnswerChecker"/>.</summary>
    public string GetAnswer()
    {
        if (IsText)
            return TextAnswer.Trim();

        var selected = Options.Where(o => o.IsSelected).Select(o => o.Index).OrderBy(i => i).ToList();

        if (IsMultiple)
            return JsonSerializer.Serialize(selected);

        // single
        return selected.Count == 0 ? string.Empty : selected[0].ToString();
    }
}
