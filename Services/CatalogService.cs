using Microsoft.Data.Sqlite;
using SkillUp.Models;

namespace SkillUp.Services;

/// <summary>
/// Чтение предметов и курсов для каталога.
/// </summary>
public sealed class CatalogService
{
    private readonly DatabaseService _db;
    public CatalogService(DatabaseService db) => _db = db;

    public List<Subject> GetSubjects()
    {
        var list = new List<Subject>();
        using var conn = _db.OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT Id, Name, Icon, Description FROM Subjects ORDER BY Name";
        using var r = cmd.ExecuteReader();
        while (r.Read())
            list.Add(new Subject
            {
                Id = r.GetInt32(0),
                Name = r.GetString(1),
                Icon = r.GetString(2),
                Description = r.GetString(3),
            });
        return list;
    }

    /// <summary>Курсы с названием предмета; опц. фильтры по предмету/классу и поиск (null/пусто = все).</summary>
    public List<CourseListItem> GetCourses(int? subjectId = null, int? userId = null, int? grade = null, string? search = null)
    {
        var list = new List<CourseListItem>();
        using var conn = _db.OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT c.Id, c.SubjectId, c.Title, c.Description, c.Grade, c.Topic, c.TeacherId, c.CreatedAt,
                   s.Name AS SubjectName,
                   CASE WHEN e.Id IS NULL THEN 0 ELSE 1 END AS IsEnrolled,
                   (SELECT COUNT(*) FROM Lessons l WHERE l.CourseId = c.Id) AS LessonsCount,
                   (SELECT COUNT(*) FROM Tests t WHERE t.CourseId = c.Id) AS TestsCount,
                   (SELECT COUNT(*) FROM Enrollments e2 WHERE e2.CourseId = c.Id) AS LearnersCount
            FROM Courses c
            JOIN Subjects s ON s.Id = c.SubjectId
            LEFT JOIN Enrollments e ON e.CourseId = c.Id AND e.UserId = $uid
            WHERE ($sid IS NULL OR c.SubjectId = $sid)
              AND ($grade IS NULL OR c.Grade = $grade)
            ORDER BY s.Name, c.Grade, c.Title
            """;
        cmd.Parameters.AddWithValue("$sid", (object?)subjectId ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$uid", (object?)userId ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$grade", (object?)grade ?? DBNull.Value);
        using var r = cmd.ExecuteReader();
        while (r.Read())
        {
            list.Add(new CourseListItem
            {
                Course = new Course
                {
                    Id = r.GetInt32(0),
                    SubjectId = r.GetInt32(1),
                    Title = r.GetString(2),
                    Description = r.GetString(3),
                    Grade = r.GetInt32(4),
                    Topic = r.GetString(5),
                    TeacherId = r.IsDBNull(6) ? null : r.GetInt32(6),
                    CreatedAt = DateTime.Parse(r.GetString(7)),
                },
                SubjectName = r.GetString(8),
                IsEnrolled = r.GetInt32(9) == 1,
                LessonsCount = Convert.ToInt32(r.GetValue(10)),
                TestsCount = Convert.ToInt32(r.GetValue(11)),
                LearnersCount = Convert.ToInt32(r.GetValue(12)),
            });
        }

        // Регистронезависимый поиск (Unicode; SQLite LOWER не покрывает кириллицу).
        // Фильтруем в C# по названию/описанию/теме/предмету.
        var term = search?.Trim();
        if (!string.IsNullOrWhiteSpace(term))
        {
            list = list.Where(c =>
                Contains(c.Course.Title, term) ||
                Contains(c.Course.Description, term) ||
                Contains(c.Course.Topic, term) ||
                Contains(c.SubjectName, term)).ToList();
        }

        return list;
    }

    private static bool Contains(string? haystack, string needle)
        => haystack is not null && haystack.Contains(needle, StringComparison.OrdinalIgnoreCase);

    public CourseListItem? GetCourse(int id, int? userId)
    {
        var filter = GetCourses(null, userId);
        foreach (var c in filter)
            if (c.Course.Id == id) return c;

        // на случай если запись не учтёна — запросим напрямую
        using var conn = _db.OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT c.Id, c.SubjectId, c.Title, c.Description, c.Grade, c.Topic, c.TeacherId, c.CreatedAt, s.Name,
                   CASE WHEN e.Id IS NULL THEN 0 ELSE 1 END,
                   (SELECT COUNT(*) FROM Lessons l WHERE l.CourseId = c.Id),
                   (SELECT COUNT(*) FROM Tests t WHERE t.CourseId = c.Id),
                   (SELECT COUNT(*) FROM Enrollments e2 WHERE e2.CourseId = c.Id)
            FROM Courses c JOIN Subjects s ON s.Id = c.SubjectId
            LEFT JOIN Enrollments e ON e.CourseId = c.Id AND e.UserId = $uid
            WHERE c.Id = $id LIMIT 1
            """;
        cmd.Parameters.AddWithValue("$id", id);
        cmd.Parameters.AddWithValue("$uid", (object?)userId ?? DBNull.Value);
        using var r = cmd.ExecuteReader();
        if (!r.Read()) return null;
        return new CourseListItem
        {
            Course = new Course
            {
                Id = r.GetInt32(0), SubjectId = r.GetInt32(1), Title = r.GetString(2),
                Description = r.GetString(3), Grade = r.GetInt32(4), Topic = r.GetString(5),
                TeacherId = r.IsDBNull(6) ? null : r.GetInt32(6), CreatedAt = DateTime.Parse(r.GetString(7)),
            },
            SubjectName = r.GetString(8),
            IsEnrolled = r.GetInt32(9) == 1,
            LessonsCount = Convert.ToInt32(r.GetValue(10)),
            TestsCount = Convert.ToInt32(r.GetValue(11)),
            LearnersCount = Convert.ToInt32(r.GetValue(12)),
        };
    }

    /// <summary>Один урок по Id (или null).</summary>
    public Lesson? GetLesson(int lessonId)
    {
        using var conn = _db.OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT Id, CourseId, Title, Content, \"Order\", VideoUrl FROM Lessons WHERE Id = $l LIMIT 1";
        cmd.Parameters.AddWithValue("$l", lessonId);
        using var r = cmd.ExecuteReader();
        if (!r.Read()) return null;
        return new Lesson
        {
            Id = r.GetInt32(0), CourseId = r.GetInt32(1), Title = r.GetString(2),
            Content = r.GetString(3), Order = r.GetInt32(4),
            VideoUrl = r.IsDBNull(5) ? null : r.GetString(5),
        };
    }

    public List<Lesson> GetLessons(int courseId)
    {
        var list = new List<Lesson>();
        using var conn = _db.OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT Id, CourseId, Title, Content, \"Order\", VideoUrl FROM Lessons WHERE CourseId = $c ORDER BY \"Order\"";
        cmd.Parameters.AddWithValue("$c", courseId);
        using var r = cmd.ExecuteReader();
        while (r.Read())
            list.Add(new Lesson
            {
                Id = r.GetInt32(0), CourseId = r.GetInt32(1), Title = r.GetString(2),
                Content = r.GetString(3), Order = r.GetInt32(4),
                VideoUrl = r.IsDBNull(5) ? null : r.GetString(5),
            });
        return list;
    }

    public int CountCompletedLessons(int userId, int courseId)
    {
        using var conn = _db.OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT COUNT(*) FROM Progress p JOIN Lessons l ON l.Id = p.LessonId
            WHERE p.UserId = $u AND p.Completed = 1 AND l.CourseId = $c
            """;
        cmd.Parameters.AddWithValue("$u", userId);
        cmd.Parameters.AddWithValue("$c", courseId);
        return Convert.ToInt32(cmd.ExecuteScalar());
    }
}

public class CourseListItem
{
    public Course Course { get; set; } = new();
    public string SubjectName { get; set; } = string.Empty;
    public bool IsEnrolled { get; set; }
    public int LessonsCount { get; set; }
    public int TestsCount { get; set; }
    public int LearnersCount { get; set; }

    public string GradeLabel => $"{Course.Grade} класс";
    public string LessonsLabel => $"{LessonsCount} уроков";
    public string TestsLabel => TestsCount == 0 ? "без тестов" : $"{TestsCount} тестов";
    public string LearnersLabel => $"{LearnersCount} записано";
}
