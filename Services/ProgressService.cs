using Microsoft.Data.Sqlite;

namespace SkillUp.Services;

/// <summary>
/// Запись и чтение прогресса по урокам в существующей таблице Progress.
/// Схему БД не меняет. Гарантирует отсутствие дублей (UNIQUE(UserId, LessonId)).
/// </summary>
public sealed class ProgressService
{
    private readonly DatabaseService _db;

    public ProgressService(DatabaseService db) => _db = db;

    /// <summary>Помечен ли урок как пройденный данным пользователем.</summary>
    public bool IsLessonCompleted(int userId, int lessonId)
    {
        using var conn = _db.OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT COUNT(*) FROM Progress WHERE UserId = $u AND LessonId = $l AND Completed = 1";
        cmd.Parameters.AddWithValue("$u", userId);
        cmd.Parameters.AddWithValue("$l", lessonId);
        return Convert.ToInt32(cmd.ExecuteScalar()) > 0;
    }

    /// <summary>Множество Id уроков курса, отмеченных пользователем как пройденные.</summary>
    public HashSet<int> GetCompletedLessonIds(int userId, int courseId)
    {
        var result = new HashSet<int>();
        using var conn = _db.OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT p.LessonId FROM Progress p JOIN Lessons l ON l.Id = p.LessonId
            WHERE p.UserId = $u AND p.Completed = 1 AND l.CourseId = $c
            """;
        cmd.Parameters.AddWithValue("$u", userId);
        cmd.Parameters.AddWithValue("$c", courseId);
        using var reader = cmd.ExecuteReader();
        while (reader.Read())
            result.Add(reader.GetInt32(0));
        return result;
    }

    /// <summary>Прогресс по курсу: пройдено, всего, процент.</summary>
    public (int Completed, int Total, double Percent) GetCourseProgress(int userId, int courseId)
    {
        using var conn = _db.OpenConnection();
        int total = CountCourseLessons(conn, courseId);
        int completed = CountCompletedLessons(conn, userId, courseId);
        return (completed, total, Percent(completed, total));
    }

    /// <summary>
    /// Отметить урок как пройденный. Идемпотентно, в одной транзакции:
    /// не создаёт дублей, синхронизирует Enrollments.ProgressPercent.
    /// </summary>
    public void MarkLessonCompleted(int userId, int lessonId)
    {
        using var conn = _db.OpenConnection();

        int courseId;
        using (var find = conn.CreateCommand())
        {
            find.CommandText = "SELECT CourseId FROM Lessons WHERE Id = $l LIMIT 1";
            find.Parameters.AddWithValue("$l", lessonId);
            var result = find.ExecuteScalar();
            if (result is null || result is DBNull)
                throw new InvalidOperationException($"Урок с Id={lessonId} не найден.");
            courseId = Convert.ToInt32(result);
        }

        using var tx = conn.BeginTransaction();
        try
        {
            // 1) Вставить, если ещё нет (UNIQUE(UserId, LessonId)); дубликат игнорируется.
            using (var insert = conn.CreateCommand())
            {
                insert.Transaction = tx;
                insert.CommandText =
                    "INSERT OR IGNORE INTO Progress (UserId, LessonId, Completed, CompletedAt) " +
                    "VALUES ($u, $l, 1, datetime('now'))";
                insert.Parameters.AddWithValue("$u", userId);
                insert.Parameters.AddWithValue("$l", lessonId);
                insert.ExecuteNonQuery();
            }

            // 2) Гарантированно отметить пройденным (Id строки сохраняется).
            using (var update = conn.CreateCommand())
            {
                update.Transaction = tx;
                update.CommandText =
                    "UPDATE Progress SET Completed = 1, CompletedAt = datetime('now') " +
                    "WHERE UserId = $u AND LessonId = $l";
                update.Parameters.AddWithValue("$u", userId);
                update.Parameters.AddWithValue("$l", lessonId);
                update.ExecuteNonQuery();
            }

            // 3) Пересчитать прогресс курса и синхронизировать Enrollments (если записан).
            int total = CountCourseLessons(conn, tx, courseId);
            int completed = CountCompletedLessons(conn, tx, userId, courseId);
            double percent = Percent(completed, total);

            using (var sync = conn.CreateCommand())
            {
                sync.Transaction = tx;
                sync.CommandText = "UPDATE Enrollments SET ProgressPercent = $p WHERE UserId = $u AND CourseId = $c";
                sync.Parameters.AddWithValue("$p", percent);
                sync.Parameters.AddWithValue("$u", userId);
                sync.Parameters.AddWithValue("$c", courseId);
                sync.ExecuteNonQuery();
            }

            tx.Commit();

            // Этап 6 — проверить выдачу достижений после сохранения прогресса.
            try { new AchievementService(_db).CheckAndAward(userId); } catch { /* не ломаем прогресс */ }
        }
        catch
        {
            tx.Rollback();
            throw;
        }
    }

    /// <summary>
    /// Снять отметку «пройдено» (Completed=0, CompletedAt=NULL). Строку НЕ удаляем, дублей нет.
    /// Транзакция + пересчёт прогресса курса + синхронизация Enrollments.ProgressPercent.
    /// </summary>
    public void UnmarkLessonCompleted(int userId, int lessonId)
    {
        using var conn = _db.OpenConnection();

        int courseId;
        using (var find = conn.CreateCommand())
        {
            find.CommandText = "SELECT CourseId FROM Lessons WHERE Id = $l LIMIT 1";
            find.Parameters.AddWithValue("$l", lessonId);
            var result = find.ExecuteScalar();
            if (result is null or DBNull)
                return; // нечего снимать: урока нет — безопасный no-op (идемпотентно)
            courseId = Convert.ToInt32(result);
        }

        using var tx = conn.BeginTransaction();
        try
        {
            using (var update = conn.CreateCommand())
            {
                update.Transaction = tx;
                update.CommandText =
                    "UPDATE Progress SET Completed = 0, CompletedAt = NULL WHERE UserId = $u AND LessonId = $l";
                update.Parameters.AddWithValue("$u", userId);
                update.Parameters.AddWithValue("$l", lessonId);
                update.ExecuteNonQuery();
            }

            int total = CountCourseLessons(conn, tx, courseId);
            int completed = CountCompletedLessons(conn, tx, userId, courseId);
            double percent = Percent(completed, total);

            using (var sync = conn.CreateCommand())
            {
                sync.Transaction = tx;
                sync.CommandText = "UPDATE Enrollments SET ProgressPercent = $p WHERE UserId = $u AND CourseId = $c";
                sync.Parameters.AddWithValue("$p", percent);
                sync.Parameters.AddWithValue("$u", userId);
                sync.Parameters.AddWithValue("$c", courseId);
                sync.ExecuteNonQuery();
            }

            tx.Commit();

            // Снятие прогресса не отзывает уже выданные достижения (история сохраняется).
        }
        catch
        {
            tx.Rollback();
            throw;
        }
    }

    // ---------- helpers ----------

    private static double Percent(int completed, int total)
        => total <= 0 ? 0 : Math.Round(100.0 * completed / total, 1);

    private static int CountCourseLessons(SqliteConnection conn, int courseId)
    {
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT COUNT(*) FROM Lessons WHERE CourseId = $c";
        cmd.Parameters.AddWithValue("$c", courseId);
        return Convert.ToInt32(cmd.ExecuteScalar());
    }

    private static int CountCourseLessons(SqliteConnection conn, SqliteTransaction tx, int courseId)
    {
        using var cmd = conn.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = "SELECT COUNT(*) FROM Lessons WHERE CourseId = $c";
        cmd.Parameters.AddWithValue("$c", courseId);
        return Convert.ToInt32(cmd.ExecuteScalar());
    }

    private static int CountCompletedLessons(SqliteConnection conn, int userId, int courseId)
    {
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT COUNT(*) FROM Progress p JOIN Lessons l ON l.Id = p.LessonId
            WHERE p.UserId = $u AND p.Completed = 1 AND l.CourseId = $c
            """;
        cmd.Parameters.AddWithValue("$u", userId);
        cmd.Parameters.AddWithValue("$c", courseId);
        return Convert.ToInt32(cmd.ExecuteScalar());
    }

    private static int CountCompletedLessons(SqliteConnection conn, SqliteTransaction tx, int userId, int courseId)
    {
        using var cmd = conn.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = """
            SELECT COUNT(*) FROM Progress p JOIN Lessons l ON l.Id = p.LessonId
            WHERE p.UserId = $u AND p.Completed = 1 AND l.CourseId = $c
            """;
        cmd.Parameters.AddWithValue("$u", userId);
        cmd.Parameters.AddWithValue("$c", courseId);
        return Convert.ToInt32(cmd.ExecuteScalar());
    }
}
