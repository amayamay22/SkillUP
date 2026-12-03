using Microsoft.Data.Sqlite;
using SkillUp.Models;

namespace SkillUp.Services;

/// <summary>
/// Этап 6 — достижения. Выдача по правилам в существующую UserAchievements (UNIQUE(UserId,AchievementId)).
/// Правила (см. seed Achievements): first_course, first_test, perfect_score, streak_7, course_done.
/// Схему не меняет. Идемпотентно (INSERT OR IGNORE).
/// </summary>
public sealed class AchievementService
{
    private readonly DatabaseService _db;

    public AchievementService(DatabaseService db) => _db = db;

    /// <summary>Все достижения + признак получения пользователем + дата.</summary>
    public List<AchievementItem> GetAchievements(int userId)
    {
        var earned = new Dictionary<int, DateTime>();
        using (var conn = _db.OpenConnection())
        using (var cmd = conn.CreateCommand())
        {
            cmd.CommandText = "SELECT AchievementId, EarnedAt FROM UserAchievements WHERE UserId = $u";
            cmd.Parameters.AddWithValue("$u", userId);
            using var r = cmd.ExecuteReader();
            while (r.Read())
                earned[r.GetInt32(0)] = DateTime.Parse(r.GetString(1));
        }

        var result = new List<AchievementItem>();
        using (var conn = _db.OpenConnection())
        using (var cmd = conn.CreateCommand())
        {
            cmd.CommandText = "SELECT Id, Code, Title, Description, Icon FROM Achievements ORDER BY Id";
            using var r = cmd.ExecuteReader();
            while (r.Read())
            {
                var a = new Achievement
                {
                    Id = r.GetInt32(0),
                    Code = r.GetString(1),
                    Title = r.GetString(2),
                    Description = r.IsDBNull(3) ? string.Empty : r.GetString(3),
                    Icon = r.IsDBNull(4) ? "★" : r.GetString(4),
                };
                result.Add(new AchievementItem
                {
                    Achievement = a,
                    IsEarned = earned.ContainsKey(a.Id),
                    EarnedAt = earned.TryGetValue(a.Id, out var at) ? at : null,
                });
            }
        }
        return result;
    }

    public int CountEarned(int userId)
    {
        using var conn = _db.OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT COUNT(*) FROM UserAchievements WHERE UserId = $u";
        cmd.Parameters.AddWithValue("$u", userId);
        return Convert.ToInt32(cmd.ExecuteScalar());
    }

    /// <summary>Проверить все правила и выдать недостающие достижения. Без дублей.</summary>
    public void CheckAndAward(int userId)
    {
        if (userId <= 0) return;

        using var conn = _db.OpenConnection();

        // Все достижения
        var all = new List<(int Id, string Code)>();
        using (var cmd = conn.CreateCommand())
        {
            cmd.CommandText = "SELECT Id, Code FROM Achievements";
            using var r = cmd.ExecuteReader();
            while (r.Read()) all.Add((r.GetInt32(0), r.GetString(1)));
        }

        foreach (var (id, code) in all)
        {
            if (!Satisfied(conn, userId, code)) continue;

            using var ins = conn.CreateCommand();
            ins.CommandText =
                "INSERT OR IGNORE INTO UserAchievements (UserId, AchievementId, EarnedAt) VALUES ($u, $a, datetime('now'))";
            ins.Parameters.AddWithValue("$u", userId);
            ins.Parameters.AddWithValue("$a", id);
            ins.ExecuteNonQuery();
        }
    }

    // ---------- правила ----------

    private static bool Satisfied(SqliteConnection conn, int userId, string code) => code switch
    {
        "first_course" => Scalar(conn, "SELECT COUNT(*) FROM Enrollments WHERE UserId = $u", userId) > 0,
        "first_test" => Scalar(conn, "SELECT COUNT(*) FROM TestResults WHERE UserId = $u", userId) > 0,
        "perfect_score" => Scalar(conn, "SELECT COUNT(*) FROM TestResults WHERE UserId = $u AND Percent >= 100", userId) > 0,
        "streak_7" => HasStreak(conn, userId, 7),
        "course_done" => HasCompletedCourse(conn, userId),
        _ => false,
    };

    private static bool HasCompletedCourse(SqliteConnection conn, int userId)
    {
        const string sql = """
            SELECT 1 FROM Courses c
            JOIN Enrollments e ON e.CourseId = c.Id AND e.UserId = $u
            WHERE (SELECT COUNT(*) FROM Lessons l WHERE l.CourseId = c.Id) > 0
              AND (SELECT COUNT(*) FROM Lessons l WHERE l.CourseId = c.Id) =
                  (SELECT COUNT(*) FROM Progress p JOIN Lessons l ON l.Id = p.LessonId
                   WHERE p.UserId = $u AND p.Completed = 1 AND l.CourseId = c.Id)
            LIMIT 1
            """;
        using var cmd = conn.CreateCommand();
        cmd.CommandText = sql;
        cmd.Parameters.AddWithValue("$u", userId);
        var v = cmd.ExecuteScalar();
        return v is not null && v is not DBNull;
    }

    /// <summary>N дней подряд с активностью (урок/тест/запись).</summary>
    private static bool HasStreak(SqliteConnection conn, int userId, int days)
    {
        var dates = new HashSet<DateOnly>();

        const string sql = """
            SELECT date(CompletedAt) FROM Progress WHERE UserId = $u AND Completed = 1
            UNION
            SELECT date(TakenAt) FROM TestResults WHERE UserId = $u
            UNION
            SELECT date(EnrolledAt) FROM Enrollments WHERE UserId = $u
            """;

        using (var cmd = conn.CreateCommand())
        {
            cmd.CommandText = sql;
            cmd.Parameters.AddWithValue("$u", userId);
            using var r = cmd.ExecuteReader();
            while (r.Read())
            {
                var s = r.IsDBNull(0) ? null : r.GetString(0);
                if (!string.IsNullOrWhiteSpace(s) && DateOnly.TryParse(s, out var d))
                    dates.Add(d);
            }
        }

        if (dates.Count < days) return false;

        var sorted = dates.OrderBy(d => d).ToList();
        int run = 1;
        for (int i = 1; i < sorted.Count; i++)
        {
            if (sorted[i] == sorted[i - 1].AddDays(1)) run++;
            else run = 1;
            if (run >= days) return true;
        }
        return run >= days;
    }

    private static int Scalar(SqliteConnection conn, string sql, int userId)
    {
        using var cmd = conn.CreateCommand();
        cmd.CommandText = sql;
        cmd.Parameters.AddWithValue("$u", userId);
        return Convert.ToInt32(cmd.ExecuteScalar());
    }
}

/// <summary>Достижение + признак получения.</summary>
public class AchievementItem
{
    public Achievement Achievement { get; set; } = new();
    public bool IsEarned { get; set; }
    public DateTime? EarnedAt { get; set; }
}
