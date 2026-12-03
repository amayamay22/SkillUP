using Microsoft.Data.Sqlite;

namespace SkillUp.Services;

/// <summary>
/// Запись ученика на курсы.
/// </summary>
public sealed class EnrollmentService
{
    private readonly DatabaseService _db;
    public EnrollmentService(DatabaseService db) => _db = db;

    public bool IsEnrolled(int userId, int courseId)
    {
        using var conn = _db.OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT COUNT(*) FROM Enrollments WHERE UserId = $u AND CourseId = $c";
        cmd.Parameters.AddWithValue("$u", userId);
        cmd.Parameters.AddWithValue("$c", courseId);
        return (long)cmd.ExecuteScalar()! > 0;
    }

    public void Enroll(int userId, int courseId)
    {
        using var conn = _db.OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "INSERT OR IGNORE INTO Enrollments (UserId, CourseId, EnrolledAt, ProgressPercent) VALUES ($u, $c, datetime('now'), 0)";
        cmd.Parameters.AddWithValue("$u", userId);
        cmd.Parameters.AddWithValue("$c", courseId);
        cmd.ExecuteNonQuery();

        // Этап 6 — проверить выдачу достижений после записи.
        try { new AchievementService(_db).CheckAndAward(userId); } catch { /* не ломаем запись */ }
    }

    /// <summary>
    /// Отписка от курса. Удаляет только запись Enrollments; прогресс в Progress сохраняется
    /// (при повторной записи он снова учитывается). Схему не меняет. Не дублирует Enroll.
    /// </summary>
    public void Unenroll(int userId, int courseId)
    {
        using var conn = _db.OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "DELETE FROM Enrollments WHERE UserId = $u AND CourseId = $c";
        cmd.Parameters.AddWithValue("$u", userId);
        cmd.Parameters.AddWithValue("$c", courseId);
        cmd.ExecuteNonQuery();
    }
}
