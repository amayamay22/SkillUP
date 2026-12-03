using Microsoft.Data.Sqlite;
using SkillUp.Models;

namespace SkillUp.Services;

/// <summary>
/// Этап: адаптивное повторение карточками (SM-2). Локально, без платных API.
/// Аддитивная таблица ReviewCards; не трогает остальную схему/данные; UNIQUE(UserId,Kind,SourceId); без дублей.
/// </summary>
public sealed class ReviewService
{
    private readonly DatabaseService _db;

    public ReviewService(DatabaseService db) => _db = db;

    /// <summary>Добавить/обновить карточку (INSERT OR IGNORE + UPDATE содержимого, не сбрасывая планирование SM-2).</summary>
    public int AddCard(int userId, string kind, int? sourceId, string front, string back)
    {
        // SourceId=0 вместо NULL: UNIQUE в SQLite не склеивает NULL, зато склеивает 0.
        int src = sourceId ?? 0;
        using var conn = _db.OpenConnection();

        using (var ins = conn.CreateCommand())
        {
            ins.CommandText = """
                INSERT OR IGNORE INTO ReviewCards (UserId, Kind, SourceId, Front, Back, EaseFactor, IntervalDays, Repetitions, DueAt, CreatedAt)
                VALUES ($u, $kind, $src, $front, $back, 2.5, 0, 0, date('now'), datetime('now'))
                """;
            ins.Parameters.AddWithValue("$u", userId);
            ins.Parameters.AddWithValue("$kind", kind);
            ins.Parameters.AddWithValue("$src", src);
            ins.Parameters.AddWithValue("$front", front);
            ins.Parameters.AddWithValue("$back", back);
            ins.ExecuteNonQuery();
        }

        using (var upd = conn.CreateCommand())
        {
            upd.CommandText = "UPDATE ReviewCards SET Front=$front, Back=$back WHERE UserId=$u AND Kind=$kind AND SourceId=$src";
            upd.Parameters.AddWithValue("$u", userId);
            upd.Parameters.AddWithValue("$kind", kind);
            upd.Parameters.AddWithValue("$src", src);
            upd.Parameters.AddWithValue("$front", front);
            upd.Parameters.AddWithValue("$back", back);
            upd.ExecuteNonQuery();
        }

        using var get = conn.CreateCommand();
        get.CommandText = "SELECT Id FROM ReviewCards WHERE UserId=$u AND Kind=$kind AND SourceId=$src LIMIT 1";
        get.Parameters.AddWithValue("$u", userId);
        get.Parameters.AddWithValue("$kind", kind);
        get.Parameters.AddWithValue("$src", src);
        return Convert.ToInt32(get.ExecuteScalar());
    }

    /// <summary>Карточки, которые пора повторить сегодня (DueAt <= today), + новые. Старые сначала.</summary>
    public List<ReviewCard> GetDue(int userId, int limit = 50)
    {
        var list = new List<ReviewCard>();
        using var conn = _db.OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT Id, UserId, Kind, SourceId, Front, Back, EaseFactor, IntervalDays, Repetitions, DueAt, LastReviewedAt, LastQuality, CreatedAt
            FROM ReviewCards
            WHERE UserId = $u AND date(DueAt) <= date('now')
            ORDER BY date(DueAt) ASC, Id ASC
            LIMIT $limit
            """;
        cmd.Parameters.AddWithValue("$u", userId);
        cmd.Parameters.AddWithValue("$limit", limit);
        using var r = cmd.ExecuteReader();
        while (r.Read()) list.Add(Map(r));
        return list;
    }

    public int CountDue(int userId)
    {
        using var conn = _db.OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT COUNT(*) FROM ReviewCards WHERE UserId=$u AND date(DueAt) <= date('now')";
        cmd.Parameters.AddWithValue("$u", userId);
        return Convert.ToInt32(cmd.ExecuteScalar());
    }

    public int CountTotal(int userId)
    {
        using var conn = _db.OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT COUNT(*) FROM ReviewCards WHERE UserId=$u";
        cmd.Parameters.AddWithValue("$u", userId);
        return Convert.ToInt32(cmd.ExecuteScalar());
    }

    public ReviewCard? Get(int id)
    {
        using var conn = _db.OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT Id, UserId, Kind, SourceId, Front, Back, EaseFactor, IntervalDays, Repetitions, DueAt, LastReviewedAt, LastQuality, CreatedAt FROM ReviewCards WHERE Id=$id LIMIT 1";
        cmd.Parameters.AddWithValue("$id", id);
        using var r = cmd.ExecuteReader();
        return r.Read() ? Map(r) : null;
    }

    /// <summary>Оценить карточку (quality 0..5) и пересчитать SM-2. Сохраняет в БД. Возвращает новые значения.</summary>
    public Sm2.Result Review(int cardId, int quality, DateOnly today)
    {
        var card = Get(cardId) ?? throw new InvalidOperationException($"Карточка Id={cardId} не найдена.");
        var res = Sm2.Calculate(card.Repetitions, card.IntervalDays, card.EaseFactor, quality, today);

        using var conn = _db.OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            UPDATE ReviewCards
            SET Repetitions=$reps, IntervalDays=$int, EaseFactor=$ease, DueAt=$due,
                LastReviewedAt=datetime('now'), LastQuality=$q
            WHERE Id=$id
            """;
        cmd.Parameters.AddWithValue("$reps", res.Repetitions);
        cmd.Parameters.AddWithValue("$int", res.IntervalDays);
        cmd.Parameters.AddWithValue("$ease", res.EaseFactor);
        cmd.Parameters.AddWithValue("$due", res.DueAt.ToString("yyyy-MM-dd"));
        cmd.Parameters.AddWithValue("$q", res.Quality);
        cmd.Parameters.AddWithValue("$id", cardId);
        cmd.ExecuteNonQuery();

        return res;
    }

    /// <summary>Импортировать все вопросы (по `Question`) как карточки пользователя. Без дублей. Возвращает сколько всего.</summary>
    public int ImportQuestionsAsCards(int userId)
    {
        var questions = new TestService(_db).GetQuestionsAll();
        int added = 0;
        foreach (var q in questions)
        {
            AddCard(userId, "Question", q.Id, q.Text, string.IsNullOrWhiteSpace(q.CorrectAnswer) ? "(открытый ответ)" : q.CorrectAnswer);
            added++;
        }
        return added;
    }

    private static ReviewCard Map(SqliteDataReader r) => new()
    {
        Id = r.GetInt32(0),
        UserId = r.GetInt32(1),
        Kind = r.GetString(2),
        SourceId = r.IsDBNull(3) ? null : r.GetInt32(3),
        Front = r.GetString(4),
        Back = r.IsDBNull(5) ? string.Empty : r.GetString(5),
        EaseFactor = Convert.ToDouble(r.GetValue(6)),
        IntervalDays = r.GetInt32(7),
        Repetitions = r.GetInt32(8),
        DueAt = DateOnly.Parse(r.GetString(9)),
        LastReviewedAt = r.IsDBNull(10) ? null : DateTime.Parse(r.GetString(10)),
        LastQuality = r.IsDBNull(11) ? null : r.GetInt32(11),
        CreatedAt = DateTime.Parse(r.GetString(12)),
    };
}
