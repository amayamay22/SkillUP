using System.Text.Json;
using SkillUp.Models;

namespace SkillUp.Services;

/// <summary>
/// Этап 5 — автоматическая проверка ответов. Без внешних сервисов.
///
/// Соглашения по хранению <see cref="Question.CorrectAnswer"/> (как в DatabaseService):
/// - SingleChoice: индекс правильного варианта (строка, напр. "1"); также допускается текст варианта.
/// - MultipleChoice: JSON-массив индексов (["0","2"] / [0,2]) или список через запятую ("0,2"); сравнение по множеству.
/// - Text: строка; сравнение без учёта регистра и пробелов по краям.
///
/// Ответ пользователя (<paramref name="answer"/>):
/// - SingleChoice: индекс выбранного варианта ("1");
/// - MultipleChoice: JSON-массив индексов или "0,2";
/// - Text: введённая строка.
/// </summary>
public static class AnswerChecker
{
    public static bool IsCorrect(Question question, string? answer)
    {
        if (question is null) return false;
        answer ??= string.Empty;

        return question.Type switch
        {
            QuestionType.SingleChoice => CheckSingle(question, answer),
            QuestionType.MultipleChoice => CheckMultiple(question, answer),
            QuestionType.Text => CheckText(question, answer),
            _ => false,
        };
    }

    private static bool CheckSingle(Question q, string answer)
    {
        var a = answer.Trim();
        if (a.Length == 0) return false;

        var options = ParseOptions(q.OptionsJson);
        var correct = (q.CorrectAnswer ?? string.Empty).Trim();

        // 1) сравнение по индексу (соглашение проекта)
        if (int.TryParse(a, out var ai) && int.TryParse(correct, out var ci))
            return ai == ci;

        // 2) сравнение по тексту выбранного варианта с CorrectAnswer
        if (int.TryParse(a, out var idx) && idx >= 0 && idx < options.Count)
            return string.Equals(options[idx].Trim(), correct, StringComparison.OrdinalIgnoreCase);

        // 3) ответ дан текстом
        return string.Equals(a, correct, StringComparison.OrdinalIgnoreCase);
    }

    private static bool CheckMultiple(Question q, string answer)
    {
        var selected = ParseIndexList(answer);
        var correct = ParseIndexList(q.CorrectAnswer ?? string.Empty);

        if (correct.Count == 0)
        {
            // вариант: CorrectAnswer хранит тексты правильных вариантов
            var options = ParseOptions(q.OptionsJson);
            var correctTexts = (q.CorrectAnswer ?? string.Empty)
                .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Select(s => s.Trim().ToLowerInvariant())
                .ToHashSet();
            var selectedTexts = selected
                .Where(i => i >= 0 && i < options.Count)
                .Select(i => options[i].Trim().ToLowerInvariant())
                .ToHashSet();
            return correctTexts.Count > 0 && correctTexts.SetEquals(selectedTexts);
        }

        return selected.SetEquals(correct);
    }

    private static bool CheckText(Question q, string answer)
        => string.Equals(answer.Trim(), (q.CorrectAnswer ?? string.Empty).Trim(), StringComparison.OrdinalIgnoreCase);

    public static List<string> ParseOptions(string? optionsJson)
    {
        if (string.IsNullOrWhiteSpace(optionsJson)) return new List<string>();
        try
        {
            return JsonSerializer.Deserialize<List<string>>(optionsJson) ?? new List<string>();
        }
        catch
        {
            // не-JSON -> разделители
            return optionsJson!
                .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .ToList();
        }
    }

    /// <summary>Разобрать список индексов: JSON-массив / "0,2" / "[0,2]". Возвращает множество int.</summary>
    public static HashSet<int> ParseIndexList(string? raw)
    {
        var set = new HashSet<int>();
        if (string.IsNullOrWhiteSpace(raw)) return set;

        raw = raw.Trim();

        // JSON-массив (числа или строки)
        if (raw.StartsWith('['))
        {
            try
            {
                using var doc = JsonDocument.Parse(raw);
                foreach (var el in doc.RootElement.EnumerateArray())
                {
                    if (el.ValueKind == JsonValueKind.Number && el.TryGetInt32(out var n)) set.Add(n);
                    else if (el.ValueKind == JsonValueKind.String && int.TryParse(el.GetString(), out var s)) set.Add(s);
                }
                return set;
            }
            catch { /* fall through */ }
        }

        // "0,2,3" / "0 2 3"
        foreach (var part in raw.Trim('[', ']').Split(new[] { ',', ' ', ';' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            if (int.TryParse(part, out var n)) set.Add(n);

        return set;
    }
}
