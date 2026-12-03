using Microsoft.Data.Sqlite;
using SkillUp.Models;

namespace SkillUp.Services;

/// <summary>
/// Этап 7 — демонстрационная панель преподавателя (локально).
/// CRUD курсов/уроков/тестов/вопросов (создание/редактирование), управление материалами,
/// просмотр результатов учеников и списка записанных. Существующую схему НЕ меняет.
/// Только роль Teacher. Удаление не реализовано (безопасность; в v1 демо).
/// </summary>
public sealed class TeacherService
{
    private readonly DatabaseService _db;

    public TeacherService(DatabaseService db) => _db = db;

    public bool IsTeacher(int userId)
    {
        using var conn = _db.OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT Role FROM Users WHERE Id = $u LIMIT 1";
        cmd.Parameters.AddWithValue("$u", userId);
        var v = cmd.ExecuteScalar();
        return v is not null and not DBNull && Convert.ToInt32(v) == (int)UserRole.Teacher;
    }

    // ---------- курсы ----------

    public List<Course> GetCourses()
    {
        var list = new List<Course>();
        using var conn = _db.OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT Id, SubjectId, Title, Description, Grade, Topic, TeacherId, CreatedAt FROM Courses ORDER BY Title";
        using var r = cmd.ExecuteReader();
        while (r.Read()) list.Add(MapCourse(r));
        return list;
    }

    public Course? GetCourse(int id)
    {
        using var conn = _db.OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT Id, SubjectId, Title, Description, Grade, Topic, TeacherId, CreatedAt FROM Courses WHERE Id = $id LIMIT 1";
        cmd.Parameters.AddWithValue("$id", id);
        using var r = cmd.ExecuteReader();
        return r.Read() ? MapCourse(r) : null;
    }

    public int CreateCourse(int teacherId, int subjectId, string title, string description, int grade, string topic)
    {
        using var conn = _db.OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            INSERT INTO Courses (SubjectId, Title, Description, Grade, Topic, TeacherId, CreatedAt)
            VALUES ($s, $t, $d, $g, $topic, $teacher, datetime('now'));
            SELECT last_insert_rowid();
            """;
        cmd.Parameters.AddWithValue("$s", subjectId);
        cmd.Parameters.AddWithValue("$t", title);
        cmd.Parameters.AddWithValue("$d", description);
        cmd.Parameters.AddWithValue("$g", grade);
        cmd.Parameters.AddWithValue("$topic", topic);
        cmd.Parameters.AddWithValue("$teacher", teacherId);
        return Convert.ToInt32(cmd.ExecuteScalar());
    }

    public void UpdateCourse(int id, int subjectId, string title, string description, int grade, string topic)
    {
        using var conn = _db.OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "UPDATE Courses SET SubjectId=$s, Title=$t, Description=$d, Grade=$g, Topic=$topic WHERE Id=$id";
        cmd.Parameters.AddWithValue("$s", subjectId);
        cmd.Parameters.AddWithValue("$t", title);
        cmd.Parameters.AddWithValue("$d", description);
        cmd.Parameters.AddWithValue("$g", grade);
        cmd.Parameters.AddWithValue("$topic", topic);
        cmd.Parameters.AddWithValue("$id", id);
        cmd.ExecuteNonQuery();
    }

    // ---------- уроки / материалы ----------

    public int CreateLesson(int courseId, string title, string content, int order)
    {
        using var conn = _db.OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "INSERT INTO Lessons (CourseId, Title, Content, \"Order\") VALUES ($c, $t, $content, $o); SELECT last_insert_rowid();";
        cmd.Parameters.AddWithValue("$c", courseId);
        cmd.Parameters.AddWithValue("$t", title);
        cmd.Parameters.AddWithValue("$content", content);
        cmd.Parameters.AddWithValue("$o", order);
        return Convert.ToInt32(cmd.ExecuteScalar());
    }

    public void UpdateLesson(int id, string title, string content, int order)
    {
        using var conn = _db.OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "UPDATE Lessons SET Title=$t, Content=$content, \"Order\"=$o WHERE Id=$id";
        cmd.Parameters.AddWithValue("$t", title);
        cmd.Parameters.AddWithValue("$content", content);
        cmd.Parameters.AddWithValue("$o", order);
        cmd.Parameters.AddWithValue("$id", id);
        cmd.ExecuteNonQuery();
    }

    public List<Lesson> GetLessons(int courseId) => new CatalogService(_db).GetLessons(courseId);

    // ---------- тесты / вопросы ----------

    public int CreateTest(int courseId, int? lessonId, string title, string description, int timeLimitMinutes, int passingScore)
    {
        using var conn = _db.OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            INSERT INTO Tests (CourseId, LessonId, Title, Description, TimeLimitMinutes, PassingScore)
            VALUES ($c, $l, $t, $d, $time, $pass);
            SELECT last_insert_rowid();
            """;
        cmd.Parameters.AddWithValue("$c", courseId);
        cmd.Parameters.AddWithValue("$l", (object?)lessonId ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$t", title);
        cmd.Parameters.AddWithValue("$d", description);
        cmd.Parameters.AddWithValue("$time", timeLimitMinutes);
        cmd.Parameters.AddWithValue("$pass", passingScore);
        return Convert.ToInt32(cmd.ExecuteScalar());
    }

    public int CreateQuestion(int testId, string text, QuestionType type, string optionsJson, string correctAnswer, int points, int order)
    {
        using var conn = _db.OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            INSERT INTO Questions (TestId, Text, Type, OptionsJson, CorrectAnswer, Points, "Order")
            VALUES ($t, $q, $type, $opts, $correct, $points, $o);
            SELECT last_insert_rowid();
            """;
        cmd.Parameters.AddWithValue("$t", testId);
        cmd.Parameters.AddWithValue("$q", text);
        cmd.Parameters.AddWithValue("$type", (int)type);
        cmd.Parameters.AddWithValue("$opts", string.IsNullOrWhiteSpace(optionsJson) ? "[]" : optionsJson);
        cmd.Parameters.AddWithValue("$correct", correctAnswer);
        cmd.Parameters.AddWithValue("$points", points <= 0 ? 1 : points);
        cmd.Parameters.AddWithValue("$o", order);
        return Convert.ToInt32(cmd.ExecuteScalar());
    }

    public List<TestListItem> GetTests(int courseId) => new TestService(_db).GetTests(null, courseId);
    public List<Question> GetQuestions(int testId) => new TestService(_db).GetQuestions(testId);

    // ---------- результаты учеников ----------

    /// <summary>Результаты всех учеников по тесту (новые сверху).</summary>
    public List<StudentResult> GetResultsForTest(int testId)
    {
        var list = new List<StudentResult>();
        using var conn = _db.OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT tr.Id, tr.UserId, u.Name, u.Email, tr.Score, tr.MaxScore, tr.Percent, tr.Passed, tr.TakenAt
            FROM TestResults tr
            JOIN Users u ON u.Id = tr.UserId
            WHERE tr.TestId = $t
            ORDER BY tr.Id DESC
            """;
        cmd.Parameters.AddWithValue("$t", testId);
        using var r = cmd.ExecuteReader();
        while (r.Read())
        {
            list.Add(new StudentResult
            {
                ResultId = r.GetInt32(0),
                UserId = r.GetInt32(1),
                StudentName = r.GetString(2),
                StudentEmail = r.IsDBNull(3) ? string.Empty : r.GetString(3),
                Score = r.GetInt32(4),
                MaxScore = r.GetInt32(5),
                Percent = Convert.ToDouble(r.GetValue(6)),
                Passed = Convert.ToInt32(r.GetValue(7)) == 1,
                TakenAt = DateTime.Parse(r.GetString(8)),
            });
        }
        return list;
    }

    /// <summary>Записанные на курс ученики.</summary>
    public List<EnrolledStudent> GetEnrolledStudents(int courseId)
    {
        var list = new List<EnrolledStudent>();
        using var conn = _db.OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT u.Id, u.Name, u.Email, e.ProgressPercent
            FROM Enrollments e JOIN Users u ON u.Id = e.UserId
            WHERE e.CourseId = $c
            ORDER BY u.Name
            """;
        cmd.Parameters.AddWithValue("$c", courseId);
        using var r = cmd.ExecuteReader();
        while (r.Read())
        {
            list.Add(new EnrolledStudent
            {
                UserId = r.GetInt32(0),
                Name = r.GetString(1),
                Email = r.IsDBNull(2) ? string.Empty : r.GetString(2),
                ProgressPercent = Convert.ToDouble(r.GetValue(3)),
            });
        }
        return list;
    }

    public List<int> GetSubjectIds() => GetSubjects().Select(s => s.Id).ToList();

    public List<Subject> GetSubjects()
    {
        var list = new List<Subject>();
        using var conn = _db.OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT Id, Name, Icon, Description FROM Subjects ORDER BY Name";
        using var r = cmd.ExecuteReader();
        while (r.Read()) list.Add(new Subject { Id = r.GetInt32(0), Name = r.GetString(1), Icon = r.GetString(2), Description = r.GetString(3) });
        return list;
    }

    private static Course MapCourse(SqliteDataReader r) => new()
    {
        Id = r.GetInt32(0),
        SubjectId = r.GetInt32(1),
        Title = r.GetString(2),
        Description = r.IsDBNull(3) ? string.Empty : r.GetString(3),
        Grade = r.GetInt32(4),
        Topic = r.IsDBNull(5) ? string.Empty : r.GetString(5),
        TeacherId = r.IsDBNull(6) ? null : r.GetInt32(6),
        CreatedAt = DateTime.Parse(r.GetString(7)),
    };
}

public class StudentResult
{
    public int ResultId { get; set; }
    public int UserId { get; set; }
    public string StudentName { get; set; } = string.Empty;
    public string StudentEmail { get; set; } = string.Empty;
    public int Score { get; set; }
    public int MaxScore { get; set; }
    public double Percent { get; set; }
    public bool Passed { get; set; }
    public DateTime TakenAt { get; set; }
}

public class EnrolledStudent
{
    public int UserId { get; set; }
    public string Name { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public double ProgressPercent { get; set; }
}
