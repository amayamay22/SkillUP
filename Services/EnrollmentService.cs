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
    }
}
