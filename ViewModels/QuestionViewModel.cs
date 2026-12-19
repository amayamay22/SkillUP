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

    /// <summary>Событие изменения ответа (для подсчёта «отвечено X из Y»).</summary>
    public event Action? AnswerChanged;

    public string Text => Question.Text;
    public QuestionType Type => Question.Type;
    public int Points => Question.Points;
    public bool IsSingle => Question.Type == QuestionType.SingleChoice;
    public bool IsMultiple => Question.Type == QuestionType.MultipleChoice;
    public bool IsText => Question.Type == QuestionType.Text;

    /// <summary>Номер вопроса на странице (1..N).</summary>
    [ObservableProperty] private int _number;

    public string TypeLabel => Question.Type switch
    {
        QuestionType.SingleChoice => "Один правильный ответ",
        QuestionType.MultipleChoice => "Несколько правильных ответов",
        _ => "Текстовый ответ",
    };

    public ObservableCollection<OptionItemViewModel> Options { get; } = new();

    [ObservableProperty] private string _textAnswer = string.Empty;

    public QuestionViewModel(Question question)
    {
        Question = question;

        if (question.Type != QuestionType.Text)
        {
            var opts = Services.AnswerChecker.ParseOptions(question.OptionsJson);
            for (int i = 0; i < opts.Count; i++)
            {
                var option = new OptionItemViewModel { Index = i, Text = opts[i] };
                option.PropertyChanged += (_, e) =>
                {
                    if (e.PropertyName == nameof(OptionItemViewModel.IsSelected))
                        AnswerChanged?.Invoke();
                };
                Options.Add(option);
            }
        }
    }

    /// <summary>Одиночный выбор: снять остальные, выбрать этот.</summary>
    [RelayCommand]
    public void SelectSingle(OptionItemViewModel option)
    {
        if (option is null) return;
        foreach (var o in Options) o.IsSelected = false;
        option.IsSelected = true;
        AnswerChanged?.Invoke();
    }

    /// <summary>Множественный выбор: переключить вариант.</summary>
    public void ToggleMultiple(OptionItemViewModel option) => option.IsSelected = !option.IsSelected;

    partial void OnTextAnswerChanged(string value) => AnswerChanged?.Invoke();

    /// <summary>Есть ли непустой ответ.</summary>
    public bool HasAnswer => !string.IsNullOrWhiteSpace(GetAnswer());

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
