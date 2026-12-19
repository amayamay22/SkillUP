using System.Text.Json;
using Microsoft.Data.Sqlite;
using SkillUp.Models;

namespace SkillUp.Services;

/// <summary>
/// Этап 5 — тесты и результаты. Чтение тестов/вопросов, автоматическая проверка,
/// подсчёт баллов/процента, проходной балл, сохранение TestResult, история попыток.
/// Только существующая схема. Синхронный SQLite.
/// </summary>
public sealed class TestService
{
    private readonly DatabaseService _db;

    public TestService(DatabaseService db) => _db = db;

    // ---------- чтение ----------

    /// <summary>Список тестов (опц. фильтр по курсу) + название курса + число вопросов + попытки пользователя.</summary>
    public List<TestListItem> GetTests(int? userId = null, int? courseId = null)
    {
        var list = new List<TestListItem>();
        using var conn = _db.OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT t.Id, t.CourseId, t.LessonId, t.Title, t.Description, t.TimeLimitMinutes, t.PassingScore,
                   c.Title AS CourseTitle,
                   (SELECT COUNT(*) FROM Questions q WHERE q.TestId = t.Id) AS QuestionCount,
                   (SELECT COUNT(*) FROM TestResults tr WHERE tr.TestId = t.Id AND tr.UserId = $u) AS Attempts,
                   (SELECT COALESCE(MAX(tr.Percent),0) FROM TestResults tr WHERE tr.TestId = t.Id AND tr.UserId = $u) AS BestPercent
            FROM Tests t
            JOIN Courses c ON c.Id = t.CourseId
            WHERE ($cid IS NULL OR t.CourseId = $cid)
            ORDER BY c.Title, t.Title
            """;
        cmd.Parameters.AddWithValue("$u", (object?)userId ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$cid", (object?)courseId ?? DBNull.Value);
        using var r = cmd.ExecuteReader();
        while (r.Read())
        {
            list.Add(new TestListItem
            {
                Test = MapTest(r, 0),
                CourseTitle = r.GetString(7),
                QuestionCount = Convert.ToInt32(r.GetValue(8)),
                Attempts = Convert.ToInt32(r.GetValue(9)),
                BestPercent = Convert.ToDouble(r.GetValue(10)),
            });
        }
        return list;
    }

    public Test? GetTest(int testId)
    {
        using var conn = _db.OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT Id, CourseId, LessonId, Title, Description, TimeLimitMinutes, PassingScore
            FROM Tests WHERE Id = $id LIMIT 1
            """;
        cmd.Parameters.AddWithValue("$id", testId);
        using var r = cmd.ExecuteReader();
        return r.Read() ? MapTest(r, 0) : null;
    }

    public string GetCourseTitle(int courseId)
    {
        using var conn = _db.OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT Title FROM Courses WHERE Id = $c LIMIT 1";
        cmd.Parameters.AddWithValue("$c", courseId);
        var v = cmd.ExecuteScalar();
        return v is null or DBNull ? string.Empty : Convert.ToString(v) ?? string.Empty;
    }

    public List<Question> GetQuestions(int testId)
    {
        var list = new List<Question>();
        using var conn = _db.OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT Id, TestId, Text, Type, OptionsJson, CorrectAnswer, Points, "Order"
            FROM Questions WHERE TestId = $t ORDER BY "Order", Id
            """;
        cmd.Parameters.AddWithValue("$t", testId);
        using var r = cmd.ExecuteReader();
        while (r.Read())
        {
            list.Add(new Question
            {
                Id = r.GetInt32(0),
                TestId = r.GetInt32(1),
                Text = r.GetString(2),
                Type = (QuestionType)r.GetInt32(3),
                OptionsJson = r.IsDBNull(4) ? "[]" : r.GetString(4),
                CorrectAnswer = r.IsDBNull(5) ? string.Empty : r.GetString(5),
                Points = r.GetInt32(6),
                Order = r.GetInt32(7),
            });
        }
        return list;
    }

    /// <summary>Все вопросы из всех тестов (для импорта, например в карточки повторения).</summary>
    public List<Question> GetQuestionsAll()
    {
        var list = new List<Question>();
        using var conn = _db.OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """SELECT Id, TestId, Text, Type, OptionsJson, CorrectAnswer, Points, "Order" FROM Questions ORDER BY TestId, "Order", Id""";
        using var r = cmd.ExecuteReader();
        while (r.Read())
        {
            list.Add(new Question
            {
                Id = r.GetInt32(0), TestId = r.GetInt32(1), Text = r.GetString(2),
                Type = (QuestionType)r.GetInt32(3),
                OptionsJson = r.IsDBNull(4) ? "[]" : r.GetString(4),
                CorrectAnswer = r.IsDBNull(5) ? string.Empty : r.GetString(5),
                Points = r.GetInt32(6), Order = r.GetInt32(7),
            });
        }
        return list;
    }

    // ---------- проверка + сохранение ----------

    /// <summary>
    /// Автоматически проверить ответы, посчитать баллы/процент/проход, сохранить TestResult.
    /// </summary>
    /// <param name="answers">questionId -> ответ (индекс / JSON / текст). Отсутствующий = пустой ответ.</param>
    /// <param name="timedOut">true, если время истекло (сохраняем как есть; за неотвеченные — 0).</param>
    public TestResult SubmitTest(int userId, int testId, IReadOnlyDictionary<int, string> answers, bool timedOut = false)
    {
        var test = GetTest(testId) ?? throw new InvalidOperationException($"Тест с Id={testId} не найден.");
        var questions = GetQuestions(testId);

        int score = 0;
        int maxScore = 0;
        var answersSnapshot = new Dictionary<string, string>();

        foreach (var q in questions)
        {
            maxScore += q.Points;
            answers.TryGetValue(q.Id, out var raw);
            raw ??= string.Empty;
            answersSnapshot[q.Id.ToString()] = raw;

            if (AnswerChecker.IsCorrect(q, raw))
                score += q.Points;
        }

        double percent = maxScore <= 0 ? 0 : Math.Round(100.0 * score / maxScore, 1);
        bool passed = percent >= test.PassingScore;
        var answersJson = JsonSerializer.Serialize(answersSnapshot);

        using var conn = _db.OpenConnection();
        long id;
        using (var cmd = conn.CreateCommand())
        {
            cmd.CommandText = """
                INSERT INTO TestResults (UserId, TestId, Score, MaxScore, Percent, Passed, AnswersJson, TakenAt)
                VALUES ($u, $t, $s, $m, $p, $pass, $a, datetime('now'));
                SELECT last_insert_rowid();
                """;
            cmd.Parameters.AddWithValue("$u", userId);
            cmd.Parameters.AddWithValue("$t", testId);
            cmd.Parameters.AddWithValue("$s", score);
            cmd.Parameters.AddWithValue("$m", maxScore);
            cmd.Parameters.AddWithValue("$p", percent);
            cmd.Parameters.AddWithValue("$pass", passed ? 1 : 0);
            cmd.Parameters.AddWithValue("$a", answersJson);
            id = Convert.ToInt64(cmd.ExecuteScalar());
        }

        // Этап 6 — проверить выдачу достижений после сохранения результата.
        try { new AchievementService(_db).CheckAndAward(userId); } catch { /* не ломаем сохранение результата */ }

        return new TestResult
        {
            Id = (int)id,
            UserId = userId,
            TestId = testId,
            Score = score,
            MaxScore = maxScore,
            Percent = percent,
            Passed = passed,
            AnswersJson = answersJson,
            TakenAt = DateTime.UtcNow,
        };
    }

    /// <summary>
    /// Этап A1 — разбор ошибок. По сохранённым/переданным ответам определить, какие вопросы неверны,
    /// и показать правильный ответ. Ничего не пишет в БД.
    /// </summary>
    public List<QuestionResult> AnalyzeMistakes(int testId, IReadOnlyDictionary<int, string> answers)
    {
        var result = new List<QuestionResult>();
        foreach (var q in GetQuestions(testId))
        {
            answers.TryGetValue(q.Id, out var raw);
            raw ??= string.Empty;
            bool correct = AnswerChecker.IsCorrect(q, raw);
            result.Add(new QuestionResult
            {
                Question = q,
                UserAnswer = raw,
                UserAnswerDisplay = DisplayAnswer(q, raw),
                CorrectAnswerDisplay = CorrectAnswerDisplay(q),
                IsCorrect = correct,
            });
        }
        return result;
    }

    /// <summary>Прочитать ответы из сохранённого AnswersJson (ключи — questionId).</summary>
    public Dictionary<int, string> ParseAnswersJson(string? answersJson)
    {
        var dict = new Dictionary<int, string>();
        if (string.IsNullOrWhiteSpace(answersJson)) return dict;
        try
        {
            using var doc = System.Text.Json.JsonDocument.Parse(answersJson);
            foreach (var prop in doc.RootElement.EnumerateObject())
                if (int.TryParse(prop.Name, out var id))
                    dict[id] = prop.Value.ValueKind == System.Text.Json.JsonValueKind.String ? prop.Value.GetString() ?? string.Empty : prop.Value.ToString();
        }
        catch { /* повреждённый JSON -> пусто */ }
        return dict;
    }

    /// <summary>Разбор ошибок по уже сохранённому результату.</summary>
    public List<QuestionResult> AnalyzeSavedResult(TestResult result)
        => AnalyzeMistakes(result.TestId, ParseAnswersJson(result.AnswersJson));

    private static string CorrectAnswerDisplay(Question q)
    {
        if (q.Type == QuestionType.Text)
            return q.CorrectAnswer;

        var options = AnswerChecker.ParseOptions(q.OptionsJson);
        switch (q.Type)
        {
            case QuestionType.SingleChoice:
                if (int.TryParse(q.CorrectAnswer, out var idx) && idx >= 0 && idx < options.Count)
                    return options[idx];
                return q.CorrectAnswer;
            case QuestionType.MultipleChoice:
                var idxs = AnswerChecker.ParseIndexList(q.CorrectAnswer);
                var chosen = idxs.Where(i => i >= 0 && i < options.Count).Select(i => options[i]);
                var joined = string.Join(", ", chosen);
                return string.IsNullOrWhiteSpace(joined) ? q.CorrectAnswer : joined;
            default:
                return q.CorrectAnswer;
        }
    }

    private static string DisplayAnswer(Question q, string raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return "(нет ответа)";
        if (q.Type == QuestionType.Text) return raw;

        var options = AnswerChecker.ParseOptions(q.OptionsJson);
        if (q.Type == QuestionType.SingleChoice)
        {
            if (int.TryParse(raw, out var i) && i >= 0 && i < options.Count) return options[i];
            return raw;
        }
        // multiple
        var idxs = AnswerChecker.ParseIndexList(raw);
        var chosen = idxs.Where(i => i >= 0 && i < options.Count).Select(i => options[i]).ToList();
        return chosen.Count == 0 ? raw : string.Join(", ", chosen);
    }

    // ---------- история ----------

    /// <summary>История попыток пользователя (новые сверху). Опц. фильтр по тесту.</summary>
    public List<TestResultListItem> GetResults(int userId, int? testId = null)
    {
        var list = new List<TestResultListItem>();
        using var conn = _db.OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT tr.Id, tr.UserId, tr.TestId, tr.Score, tr.MaxScore, tr.Percent, tr.Passed, tr.AnswersJson, tr.TakenAt,
                   t.Title AS TestTitle, c.Title AS CourseTitle, t.PassingScore
            FROM TestResults tr
            JOIN Tests t ON t.Id = tr.TestId
            JOIN Courses c ON c.Id = t.CourseId
            WHERE tr.UserId = $u AND ($tid IS NULL OR tr.TestId = $tid)
            ORDER BY tr.Id DESC
            """;
        cmd.Parameters.AddWithValue("$u", userId);
        cmd.Parameters.AddWithValue("$tid", (object?)testId ?? DBNull.Value);
        using var r = cmd.ExecuteReader();
        while (r.Read())
        {
            list.Add(new TestResultListItem
            {
                Result = new TestResult
                {
                    Id = r.GetInt32(0),
                    UserId = r.GetInt32(1),
                    TestId = r.GetInt32(2),
                    Score = r.GetInt32(3),
                    MaxScore = r.GetInt32(4),
                    Percent = Convert.ToDouble(r.GetValue(5)),
                    Passed = Convert.ToInt32(r.GetValue(6)) == 1,
                    AnswersJson = r.IsDBNull(7) ? "{}" : r.GetString(7),
                    TakenAt = DateTime.Parse(r.GetString(8)),
                },
                TestTitle = r.GetString(9),
                CourseTitle = r.GetString(10),
                PassingScore = r.GetInt32(11),
            });
        }
        return list;
    }

    /// <summary>Сводка: попыток, средний %, пройдено, лучший %.</summary>
    public (int Attempts, double AveragePercent, int Passed, double BestPercent) GetSummary(int userId)
    {
        using var conn = _db.OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT COUNT(*), COALESCE(AVG(Percent),0), COALESCE(SUM(Passed),0), COALESCE(MAX(Percent),0)
            FROM TestResults WHERE UserId = $u
            """;
        cmd.Parameters.AddWithValue("$u", userId);
        using var r = cmd.ExecuteReader();
        if (!r.Read()) return (0, 0, 0, 0);
        return (
            Convert.ToInt32(r.GetValue(0)),
            Math.Round(Convert.ToDouble(r.GetValue(1)), 0),
            Convert.ToInt32(r.GetValue(2)),
            Math.Round(Convert.ToDouble(r.GetValue(3)), 0));
    }

    // ---------- helpers ----------

    private static Test MapTest(SqliteDataReader r, int offset) => new()
    {
        Id = r.GetInt32(offset + 0),
        CourseId = r.GetInt32(offset + 1),
        LessonId = r.IsDBNull(offset + 2) ? null : r.GetInt32(offset + 2),
        Title = r.GetString(offset + 3),
        Description = r.IsDBNull(offset + 4) ? string.Empty : r.GetString(offset + 4),
        TimeLimitMinutes = r.GetInt32(offset + 5),
        PassingScore = r.GetInt32(offset + 6),
    };
}

/// <summary>Карточка теста в списке.</summary>
public class TestListItem
{
    public Test Test { get; set; } = new();
    public string CourseTitle { get; set; } = string.Empty;
    public int QuestionCount { get; set; }
    public int Attempts { get; set; }
    public double BestPercent { get; set; }

    public bool IsPassed => Attempts > 0 && BestPercent >= Test.PassingScore;
    public bool IsFailed => Attempts > 0 && !IsPassed;
    public string TimeLimitLabel => Test.TimeLimitMinutes > 0 ? $"{Test.TimeLimitMinutes} мин" : "без лимита";
    public string BestPercentLabel => Attempts == 0 ? "нет попыток" : $"{BestPercent:0}%";
    public string AttemptsLabel => Attempts == 0 ? "не проходился" : $"попыток: {Attempts}";
}

/// <summary>Результат попытки + контекст.</summary>
public class TestResultListItem
{
    public TestResult Result { get; set; } = new();
    public string TestTitle { get; set; } = string.Empty;
    public string CourseTitle { get; set; } = string.Empty;
    public int PassingScore { get; set; }

    public bool IsPassed => Result.Passed;
    public string StatusLabel => Result.Passed ? "Сдано" : "Не сдано";
    public string PercentLabel => $"{Result.Percent:0}%";
    public string ScoreLabel => $"{Result.Score} из {Result.MaxScore} баллов";
    public string DateLabel => Result.TakenAt.ToLocalTime().ToString("dd.MM.yyyy HH:mm");
}

/// <summary>Разбор одного вопроса: ответ пользователя vs правильный. Этап A1.</summary>
public class QuestionResult
{
    public Question Question { get; set; } = new();
    public string UserAnswer { get; set; } = string.Empty;
    public string UserAnswerDisplay { get; set; } = string.Empty;
    public string CorrectAnswerDisplay { get; set; } = string.Empty;
    public bool IsCorrect { get; set; }
}
