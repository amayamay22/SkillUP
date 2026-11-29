namespace SkillUp.Models;

public class Question
{
    public int Id { get; set; }
    public int TestId { get; set; }
    public string Text { get; set; } = string.Empty;
    public QuestionType Type { get; set; } = QuestionType.SingleChoice;
    public string OptionsJson { get; set; } = "[]";  // варианты ответа (JSON-массив строк)
    public string CorrectAnswer { get; set; } = string.Empty; // для single: индекс/текст; для multiple: JSON; для text: строка
    public int Points { get; set; } = 1;
    public int Order { get; set; }
}
