using Microsoft.Data.Sqlite;

namespace SkillUp.Services;

/// <summary>
/// Этап 4.4 — агрегированная статистика для главной панели ученика.
/// Только чтение из существующих таблиц. Не дублирует CatalogService/ProgressService,
/// а переиспользует их. Схему БД не меняет.
/// </summary>
public sealed class DashboardService
{
    private readonly DatabaseService _db;
    private readonly CatalogService _catalog;
    private readonly ProgressService _progress;

    public DashboardService(DatabaseService db)
    {
        _db = db;
        _catalog = new CatalogService(db);
        _progress = new ProgressService(db);
    }

    /// <summary>Сводная статистика пользователя.</summary>
    public DashboardStats GetStats(int userId)
    {
        using var conn = _db.OpenConnection();

        int enrolledCourses = Scalar(conn,
            "SELECT COUNT(*) FROM Enrollments WHERE UserId = $u", userId);

        // Всего уроков в записанных курсах.
        int totalLessons = Scalar(conn, """
            SELECT COUNT(*) FROM Lessons l
            JOIN Enrollments e ON e.CourseId = l.CourseId
            WHERE e.UserId = $u
            """, userId);

        // Пройденных уроков в записанных курсах.
        int completedLessons = Scalar(conn, """
            SELECT COUNT(*) FROM Progress p
            JOIN Lessons l ON l.Id = p.LessonId
            JOIN Enrollments e ON e.CourseId = l.CourseId AND e.UserId = p.UserId
            WHERE p.UserId = $u AND p.Completed = 1
            """, userId);

        // Результаты тестов (таблица TestResults; на 4.4 может быть пуста — этап 5).
        int testsTaken = Scalar(conn,
            "SELECT COUNT(*) FROM TestResults WHERE UserId = $u", userId);
        int testsPassed = Scalar(conn,
            "SELECT COALESCE(SUM(Passed),0) FROM TestResults WHERE UserId = $u", userId);
        double averageScore = ScalarDouble(conn,
            "SELECT COALESCE(AVG(Percent),0) FROM TestResults WHERE UserId = $u", userId);

        // Активность за последние 7 дней (для блока «Активность» на главной).
        int lessonsLast7Days = Scalar(conn, """
            SELECT COUNT(*) FROM Progress p
            JOIN Lessons l ON l.Id = p.LessonId
            JOIN Enrollments e ON e.CourseId = l.CourseId AND e.UserId = p.UserId
            WHERE p.UserId = $u AND p.Completed = 1
              AND p.CompletedAt IS NOT NULL
              AND p.CompletedAt >= datetime('now', '-7 days')
            """, userId);
        int testsLast7Days = Scalar(conn, """
            SELECT COUNT(*) FROM TestResults
            WHERE UserId = $u AND TakenAt >= datetime('now', '-7 days')
            """, userId);

        // Достижения (таблица UserAchievements; выдача — этап 6).
        int achievementsEarned = Scalar(conn,
            "SELECT COUNT(*) FROM UserAchievements WHERE UserId = $u", userId);
        int achievementsTotal = Scalar(conn, "SELECT COUNT(*) FROM Achievements", null);

        double progressPercent = totalLessons <= 0
            ? 0
            : Math.Round(100.0 * completedLessons / totalLessons, 0);

        return new DashboardStats
        {
            EnrolledCourses = enrolledCourses,
            CompletedLessons = completedLessons,
            TotalLessons = totalLessons,
            ProgressPercent = progressPercent,
            TestsTaken = testsTaken,
            TestsPassed = testsPassed,
            AverageScore = Math.Round(averageScore, 0),
            AchievementsEarned = achievementsEarned,
            AchievementsTotal = achievementsTotal,
            LessonsLast7Days = lessonsLast7Days,
            TestsLast7Days = testsLast7Days,
        };
    }

    /// <summary>Карточки записанных курсов с прогрессом.</summary>
    public List<DashboardCourse> GetEnrolledCourses(int userId)
    {
        var result = new List<DashboardCourse>();

        foreach (var item in _catalog.GetCourses(null, userId))
        {
            if (!item.IsEnrolled) continue;

            var p = _progress.GetCourseProgress(userId, item.Course.Id);
            var completedIds = _progress.GetCompletedLessonIds(userId, item.Course.Id);
            var nextLesson = _catalog.GetLessons(item.Course.Id).FirstOrDefault(l => !completedIds.Contains(l.Id));
            result.Add(new DashboardCourse
            {
                CourseId = item.Course.Id,
                Title = item.Course.Title,
                SubjectName = item.SubjectName,
                GradeLabel = $"{item.Course.Grade} класс",
                Topic = item.Course.Topic,
                CompletedLessons = p.Completed,
                TotalLessons = p.Total,
                ProgressPercent = p.Percent,
                NextLessonId = nextLesson?.Id ?? 0,
                NextLessonTitle = nextLesson?.Title ?? string.Empty,
            });
        }

        // Начатые сверху.
        result.Sort((a, b) => b.ProgressPercent.CompareTo(a.ProgressPercent));
        return result;
    }

    // ---------- helpers ----------

    private static int Scalar(SqliteConnection conn, string sql, int? userId)
    {
        using var cmd = conn.CreateCommand();
        cmd.CommandText = sql;
        if (userId is not null)
            cmd.Parameters.AddWithValue("$u", userId.Value);
        var v = cmd.ExecuteScalar();
        return v is null or DBNull ? 0 : Convert.ToInt32(v);
    }

    private static double ScalarDouble(SqliteConnection conn, string sql, int userId)
    {
        using var cmd = conn.CreateCommand();
        cmd.CommandText = sql;
        cmd.Parameters.AddWithValue("$u", userId);
        var v = cmd.ExecuteScalar();
        return v is null or DBNull ? 0 : Convert.ToDouble(v);
    }
}

/// <summary>Сводная статистика главной.</summary>
public class DashboardStats
{
    public int EnrolledCourses { get; set; }
    public int CompletedLessons { get; set; }
    public int TotalLessons { get; set; }
    public double ProgressPercent { get; set; }
    public int TestsTaken { get; set; }
    public int TestsPassed { get; set; }
    public double AverageScore { get; set; }
    public int AchievementsEarned { get; set; }
    public int AchievementsTotal { get; set; }
    public int LessonsLast7Days { get; set; }
    public int TestsLast7Days { get; set; }
}

/// <summary>Карточка записанного курса для главной.</summary>
public class DashboardCourse
{
    public int CourseId { get; set; }
    public string Title { get; set; } = string.Empty;
    public string SubjectName { get; set; } = string.Empty;
    public string GradeLabel { get; set; } = string.Empty;
    public string Topic { get; set; } = string.Empty;
    public int CompletedLessons { get; set; }
    public int TotalLessons { get; set; }
    public double ProgressPercent { get; set; }
    public int NextLessonId { get; set; }
    public string NextLessonTitle { get; set; } = string.Empty;

    public bool HasNextLesson => NextLessonId > 0;
    public bool IsFinished => ProgressPercent >= 100;
    public string NextLessonLabel => HasNextLesson
        ? $"Далее: {NextLessonTitle}"
        : IsFinished ? "Курс полностью пройден" : "Уроки ещё не добавлены";
}
