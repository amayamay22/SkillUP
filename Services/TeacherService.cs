using Microsoft.Data.Sqlite;
using SkillUp.Models;

namespace SkillUp.Services;

/// <summary>
/// Этап 7 — демонстрационная панель преподавателя (локально).
/// CRUD курсов/уроков/тестов/вопросов (создание/редактирование), управление материалами,
/// просмотр результатов учеников и списка записанных. Существующую схему НЕ меняет.
/// Только роль Teacher.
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

    public Test? GetTest(int id)
    {
        using var conn = _db.OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT Id, CourseId, LessonId, Title, Description, TimeLimitMinutes, PassingScore FROM Tests WHERE Id = $id LIMIT 1";
        cmd.Parameters.AddWithValue("$id", id);
        using var r = cmd.ExecuteReader();
        if (!r.Read()) return null;

        return new Test
        {
            Id = r.GetInt32(0),
            CourseId = r.GetInt32(1),
            LessonId = r.IsDBNull(2) ? null : r.GetInt32(2),
            Title = r.GetString(3),
            Description = r.IsDBNull(4) ? string.Empty : r.GetString(4),
            TimeLimitMinutes = r.GetInt32(5),
            PassingScore = r.GetInt32(6),
        };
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

    public void DeleteCourse(int id)
    {
        using var conn = _db.OpenConnection();
        using var transaction = conn.BeginTransaction();
        using var cmd = conn.CreateCommand();
        cmd.Transaction = transaction;
        cmd.CommandText = """
            DELETE FROM ReviewCards
            WHERE Kind = 'Question'
              AND SourceId IN (
                  SELECT q.Id FROM Questions q
                  JOIN Tests t ON t.Id = q.TestId
                  WHERE t.CourseId = $id
              );

            DELETE FROM ReviewCards
            WHERE Kind = 'Lesson'
              AND SourceId IN (SELECT l.Id FROM Lessons l WHERE l.CourseId = $id);

            DELETE FROM TestResults
            WHERE TestId IN (SELECT t.Id FROM Tests t WHERE t.CourseId = $id);

            DELETE FROM Questions
            WHERE TestId IN (SELECT t.Id FROM Tests t WHERE t.CourseId = $id);

            DELETE FROM Tests WHERE CourseId = $id;

            UPDATE Tests
            SET LessonId = NULL
            WHERE LessonId IN (SELECT l.Id FROM Lessons l WHERE l.CourseId = $id);

            DELETE FROM Progress
            WHERE LessonId IN (SELECT l.Id FROM Lessons l WHERE l.CourseId = $id);

            DELETE FROM Lessons WHERE CourseId = $id;
            DELETE FROM Enrollments WHERE CourseId = $id;
            DELETE FROM Courses WHERE Id = $id;
            """;
        cmd.Parameters.AddWithValue("$id", id);
        cmd.ExecuteNonQuery();
        transaction.Commit();
    }

    /// <summary>Создать полную копию курса: сам курс, уроки, тесты и вопросы.</summary>
    public int DuplicateCourse(int courseId)
    {
        using var conn = _db.OpenConnection();
        using var tx = conn.BeginTransaction();

        int subjectId, grade;
        string title, description, topic;
        int? teacherId;
        using (var cmd = conn.CreateCommand())
        {
            cmd.Transaction = tx;
            cmd.CommandText = "SELECT SubjectId, Title, Description, Grade, Topic, TeacherId FROM Courses WHERE Id = $id LIMIT 1";
            cmd.Parameters.AddWithValue("$id", courseId);
            using var r = cmd.ExecuteReader();
            if (!r.Read()) return 0;
            subjectId = r.GetInt32(0);
            title = r.GetString(1);
            description = r.IsDBNull(2) ? string.Empty : r.GetString(2);
            grade = r.GetInt32(3);
            topic = r.IsDBNull(4) ? string.Empty : r.GetString(4);
            teacherId = r.IsDBNull(5) ? null : r.GetInt32(5);
        }

        int newCourseId;
        using (var cmd = conn.CreateCommand())
        {
            cmd.Transaction = tx;
            cmd.CommandText = """
                INSERT INTO Courses (SubjectId, Title, Description, Grade, Topic, TeacherId, CreatedAt)
                VALUES ($s, $t, $d, $g, $topic, $teacher, datetime('now'));
                SELECT last_insert_rowid();
                """;
            cmd.Parameters.AddWithValue("$s", subjectId);
            cmd.Parameters.AddWithValue("$t", $"{title} (копия)");
            cmd.Parameters.AddWithValue("$d", description);
            cmd.Parameters.AddWithValue("$g", grade);
            cmd.Parameters.AddWithValue("$topic", topic);
            cmd.Parameters.AddWithValue("$teacher", (object?)teacherId ?? DBNull.Value);
            newCourseId = Convert.ToInt32(cmd.ExecuteScalar());
        }

        // Уроки
        var lessons = new List<(int Id, string Title, string Content, int Order)>();
        using (var cmd = conn.CreateCommand())
        {
            cmd.Transaction = tx;
            cmd.CommandText = "SELECT Id, Title, Content, \"Order\" FROM Lessons WHERE CourseId = $c ORDER BY \"Order\", Id";
            cmd.Parameters.AddWithValue("$c", courseId);
            using var r = cmd.ExecuteReader();
            while (r.Read())
                lessons.Add((r.GetInt32(0), r.GetString(1),
                    r.IsDBNull(2) ? string.Empty : r.GetString(2), r.GetInt32(3)));
        }

        var lessonMap = new Dictionary<int, int>();
        foreach (var l in lessons)
        {
            using var cmd = conn.CreateCommand();
            cmd.Transaction = tx;
            cmd.CommandText = "INSERT INTO Lessons (CourseId, Title, Content, \"Order\") VALUES ($c, $t, $content, $o); SELECT last_insert_rowid();";
            cmd.Parameters.AddWithValue("$c", newCourseId);
            cmd.Parameters.AddWithValue("$t", l.Title);
            cmd.Parameters.AddWithValue("$content", l.Content);
            cmd.Parameters.AddWithValue("$o", l.Order);
            lessonMap[l.Id] = Convert.ToInt32(cmd.ExecuteScalar());
        }

        // Тесты
        var tests = new List<(int Id, int? LessonId, string Title, string Description, int TimeLimit, int Passing)>();
        using (var cmd = conn.CreateCommand())
        {
            cmd.Transaction = tx;
            cmd.CommandText = "SELECT Id, LessonId, Title, Description, TimeLimitMinutes, PassingScore FROM Tests WHERE CourseId = $c ORDER BY Id";
            cmd.Parameters.AddWithValue("$c", courseId);
            using var r = cmd.ExecuteReader();
            while (r.Read())
                tests.Add((r.GetInt32(0), r.IsDBNull(1) ? null : r.GetInt32(1), r.GetString(2),
                    r.IsDBNull(3) ? string.Empty : r.GetString(3), r.GetInt32(4), r.GetInt32(5)));
        }

        foreach (var t in tests)
        {
            int newTestId;
            using (var cmd = conn.CreateCommand())
            {
                cmd.Transaction = tx;
                cmd.CommandText = """
                    INSERT INTO Tests (CourseId, LessonId, Title, Description, TimeLimitMinutes, PassingScore)
                    VALUES ($c, $l, $t, $d, $time, $pass);
                    SELECT last_insert_rowid();
                    """;
                cmd.Parameters.AddWithValue("$c", newCourseId);
                cmd.Parameters.AddWithValue("$l", t.LessonId is int oldLesson && lessonMap.TryGetValue(oldLesson, out var mapped)
                    ? (object)mapped : DBNull.Value);
                cmd.Parameters.AddWithValue("$t", t.Title);
                cmd.Parameters.AddWithValue("$d", t.Description);
                cmd.Parameters.AddWithValue("$time", t.TimeLimit);
                cmd.Parameters.AddWithValue("$pass", t.Passing);
                newTestId = Convert.ToInt32(cmd.ExecuteScalar());
            }

            CopyQuestions(conn, tx, t.Id, newTestId);
        }

        tx.Commit();
        return newCourseId;
    }

    /// <summary>Создать копию урока в конце списка курса.</summary>
    public int DuplicateLesson(int lessonId)
    {
        using var conn = _db.OpenConnection();
        using var tx = conn.BeginTransaction();

        int courseId;
        string title, content;
        using (var cmd = conn.CreateCommand())
        {
            cmd.Transaction = tx;
            cmd.CommandText = "SELECT CourseId, Title, Content FROM Lessons WHERE Id = $id LIMIT 1";
            cmd.Parameters.AddWithValue("$id", lessonId);
            using var r = cmd.ExecuteReader();
            if (!r.Read()) return 0;
            courseId = r.GetInt32(0);
            title = r.GetString(1);
            content = r.IsDBNull(2) ? string.Empty : r.GetString(2);
        }

        using (var cmd = conn.CreateCommand())
        {
            cmd.Transaction = tx;
            cmd.CommandText = """
                INSERT INTO Lessons (CourseId, Title, Content, "Order")
                VALUES ($c, $t, $content,
                        COALESCE((SELECT MAX("Order") + 1 FROM Lessons WHERE CourseId = $c), 0));
                SELECT last_insert_rowid();
                """;
            cmd.Parameters.AddWithValue("$c", courseId);
            cmd.Parameters.AddWithValue("$t", $"{title} (копия)");
            cmd.Parameters.AddWithValue("$content", content);
            var id = Convert.ToInt32(cmd.ExecuteScalar());
            tx.Commit();
            return id;
        }
    }

    /// <summary>Передвинуть урок выше (-1) или ниже (+1) среди уроков курса.</summary>
    public bool MoveLesson(int lessonId, int direction)
    {
        if (direction == 0) return false;

        using var conn = _db.OpenConnection();
        using var tx = conn.BeginTransaction();

        int courseId;
        using (var cmd = conn.CreateCommand())
        {
            cmd.Transaction = tx;
            cmd.CommandText = "SELECT CourseId FROM Lessons WHERE Id = $id LIMIT 1";
            cmd.Parameters.AddWithValue("$id", lessonId);
            var value = cmd.ExecuteScalar();
            if (value is null or DBNull) return false;
            courseId = Convert.ToInt32(value);
        }

        var ordered = new List<int>();
        using (var cmd = conn.CreateCommand())
        {
            cmd.Transaction = tx;
            cmd.CommandText = "SELECT Id FROM Lessons WHERE CourseId = $c ORDER BY \"Order\", Id";
            cmd.Parameters.AddWithValue("$c", courseId);
            using var r = cmd.ExecuteReader();
            while (r.Read()) ordered.Add(r.GetInt32(0));
        }

        var index = ordered.IndexOf(lessonId);
        var target = index + Math.Sign(direction);
        if (index < 0 || target < 0 || target >= ordered.Count)
            return false;

        (ordered[index], ordered[target]) = (ordered[target], ordered[index]);

        for (var i = 0; i < ordered.Count; i++)
        {
            using var cmd = conn.CreateCommand();
            cmd.Transaction = tx;
            cmd.CommandText = "UPDATE Lessons SET \"Order\" = $o WHERE Id = $id";
            cmd.Parameters.AddWithValue("$o", i);
            cmd.Parameters.AddWithValue("$id", ordered[i]);
            cmd.ExecuteNonQuery();
        }

        tx.Commit();
        return true;
    }

    /// <summary>Создать копию теста вместе с вопросами.</summary>
    public int DuplicateTest(int testId)
    {
        using var conn = _db.OpenConnection();
        using var tx = conn.BeginTransaction();

        int courseId, timeLimit, passing;
        int? lessonId;
        string title, description;
        using (var cmd = conn.CreateCommand())
        {
            cmd.Transaction = tx;
            cmd.CommandText = "SELECT CourseId, LessonId, Title, Description, TimeLimitMinutes, PassingScore FROM Tests WHERE Id = $id LIMIT 1";
            cmd.Parameters.AddWithValue("$id", testId);
            using var r = cmd.ExecuteReader();
            if (!r.Read()) return 0;
            courseId = r.GetInt32(0);
            lessonId = r.IsDBNull(1) ? null : r.GetInt32(1);
            title = r.GetString(2);
            description = r.IsDBNull(3) ? string.Empty : r.GetString(3);
            timeLimit = r.GetInt32(4);
            passing = r.GetInt32(5);
        }

        int newTestId;
        using (var cmd = conn.CreateCommand())
        {
            cmd.Transaction = tx;
            cmd.CommandText = """
                INSERT INTO Tests (CourseId, LessonId, Title, Description, TimeLimitMinutes, PassingScore)
                VALUES ($c, $l, $t, $d, $time, $pass);
                SELECT last_insert_rowid();
                """;
            cmd.Parameters.AddWithValue("$c", courseId);
            cmd.Parameters.AddWithValue("$l", (object?)lessonId ?? DBNull.Value);
            cmd.Parameters.AddWithValue("$t", $"{title} (копия)");
            cmd.Parameters.AddWithValue("$d", description);
            cmd.Parameters.AddWithValue("$time", timeLimit);
            cmd.Parameters.AddWithValue("$pass", passing);
            newTestId = Convert.ToInt32(cmd.ExecuteScalar());
        }

        CopyQuestions(conn, tx, testId, newTestId);
        tx.Commit();
        return newTestId;
    }

    private static void CopyQuestions(SqliteConnection conn, SqliteTransaction tx, int sourceTestId, int targetTestId)
    {
        var questions = new List<(string Text, int Type, string Options, string Correct, int Points, int Order)>();
        using (var read = conn.CreateCommand())
        {
            read.Transaction = tx;
            read.CommandText = "SELECT Text, Type, OptionsJson, CorrectAnswer, Points, \"Order\" FROM Questions WHERE TestId = $t ORDER BY \"Order\", Id";
            read.Parameters.AddWithValue("$t", sourceTestId);
            using var r = read.ExecuteReader();
            while (r.Read())
                questions.Add((r.GetString(0), r.GetInt32(1),
                    r.IsDBNull(2) ? "[]" : r.GetString(2),
                    r.IsDBNull(3) ? string.Empty : r.GetString(3),
                    r.GetInt32(4), r.GetInt32(5)));
        }

        foreach (var q in questions)
        {
            using var write = conn.CreateCommand();
            write.Transaction = tx;
            write.CommandText = """
                INSERT INTO Questions (TestId, Text, Type, OptionsJson, CorrectAnswer, Points, "Order")
                VALUES ($t, $q, $type, $opts, $correct, $points, $o)
                """;
            write.Parameters.AddWithValue("$t", targetTestId);
            write.Parameters.AddWithValue("$q", q.Text);
            write.Parameters.AddWithValue("$type", q.Type);
            write.Parameters.AddWithValue("$opts", q.Options);
            write.Parameters.AddWithValue("$correct", q.Correct);
            write.Parameters.AddWithValue("$points", q.Points);
            write.Parameters.AddWithValue("$o", q.Order);
            write.ExecuteNonQuery();
        }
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

    public void DeleteLesson(int id)
    {
        using var conn = _db.OpenConnection();
        using var transaction = conn.BeginTransaction();

        int courseId;
        using (var findCmd = conn.CreateCommand())
        {
            findCmd.Transaction = transaction;
            findCmd.CommandText = "SELECT CourseId FROM Lessons WHERE Id = $id LIMIT 1";
            findCmd.Parameters.AddWithValue("$id", id);
            var value = findCmd.ExecuteScalar();
            if (value is null or DBNull) return;
            courseId = Convert.ToInt32(value);
        }

        using (var cmd = conn.CreateCommand())
        {
            cmd.Transaction = transaction;
            cmd.CommandText = """
                UPDATE Tests SET LessonId = NULL WHERE LessonId = $id;
                DELETE FROM ReviewCards WHERE Kind = 'Lesson' AND SourceId = $id;
                DELETE FROM Progress WHERE LessonId = $id;
                DELETE FROM Lessons WHERE Id = $id;
                """;
            cmd.Parameters.AddWithValue("$id", id);
            cmd.ExecuteNonQuery();
        }

        RecalculateCourseProgress(conn, transaction, courseId);
        transaction.Commit();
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

    public void UpdateTest(int id, string title, string description, int timeLimitMinutes, int passingScore, int? lessonId)
    {
        using var conn = _db.OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            UPDATE Tests
            SET Title=$t, Description=$d, TimeLimitMinutes=$time, PassingScore=$pass, LessonId=$l
            WHERE Id=$id
            """;
        cmd.Parameters.AddWithValue("$id", id);
        cmd.Parameters.AddWithValue("$t", title);
        cmd.Parameters.AddWithValue("$d", description);
        cmd.Parameters.AddWithValue("$time", timeLimitMinutes);
        cmd.Parameters.AddWithValue("$pass", passingScore);
        cmd.Parameters.AddWithValue("$l", (object?)lessonId ?? DBNull.Value);
        cmd.ExecuteNonQuery();
    }

    public void DeleteTest(int id)
    {
        using var conn = _db.OpenConnection();
        using var transaction = conn.BeginTransaction();
        using var cmd = conn.CreateCommand();
        cmd.Transaction = transaction;
        cmd.CommandText = """
            DELETE FROM ReviewCards
            WHERE Kind = 'Question'
              AND SourceId IN (SELECT q.Id FROM Questions q WHERE q.TestId = $id);

            DELETE FROM Questions WHERE TestId = $id;
            DELETE FROM TestResults WHERE TestId = $id;
            DELETE FROM Tests WHERE Id = $id;
            """;
        cmd.Parameters.AddWithValue("$id", id);
        cmd.ExecuteNonQuery();
        transaction.Commit();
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

    public void UpdateQuestion(int id, string text, QuestionType type, string optionsJson, string correctAnswer, int points, int order)
    {
        using var conn = _db.OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            UPDATE Questions
            SET Text=$q, Type=$type, OptionsJson=$opts, CorrectAnswer=$correct, Points=$points, "Order"=$o
            WHERE Id=$id
            """;
        cmd.Parameters.AddWithValue("$id", id);
        cmd.Parameters.AddWithValue("$q", text);
        cmd.Parameters.AddWithValue("$type", (int)type);
        cmd.Parameters.AddWithValue("$opts", string.IsNullOrWhiteSpace(optionsJson) ? "[]" : optionsJson);
        cmd.Parameters.AddWithValue("$correct", correctAnswer);
        cmd.Parameters.AddWithValue("$points", points <= 0 ? 1 : points);
        cmd.Parameters.AddWithValue("$o", order);
        cmd.ExecuteNonQuery();
    }

    public void DeleteQuestion(int id)
    {
        using var conn = _db.OpenConnection();
        using var transaction = conn.BeginTransaction();
        using var cmd = conn.CreateCommand();
        cmd.Transaction = transaction;
        cmd.CommandText = """
            DELETE FROM ReviewCards WHERE Kind = 'Question' AND SourceId = $id;
            DELETE FROM Questions WHERE Id = $id;
            """;
        cmd.Parameters.AddWithValue("$id", id);
        cmd.ExecuteNonQuery();
        transaction.Commit();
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

    /// <summary>Сводная аналитика по курсу: материалы, записанные ученики и результаты тестов.</summary>
    public CourseStats GetCourseStats(int courseId)
    {
        using var conn = _db.OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT
                (SELECT COUNT(*) FROM Lessons WHERE CourseId = $c),
                (SELECT COUNT(*) FROM Tests WHERE CourseId = $c),
                (SELECT COUNT(*) FROM Questions q JOIN Tests t ON t.Id = q.TestId WHERE t.CourseId = $c),
                (SELECT COUNT(*) FROM Enrollments WHERE CourseId = $c),
                (SELECT COALESCE(AVG(ProgressPercent), 0) FROM Enrollments WHERE CourseId = $c),
                (SELECT COUNT(*) FROM TestResults tr JOIN Tests t ON t.Id = tr.TestId WHERE t.CourseId = $c),
                (SELECT COUNT(*) FROM TestResults tr JOIN Tests t ON t.Id = tr.TestId WHERE t.CourseId = $c AND tr.Passed = 1),
                (SELECT COALESCE(AVG(Percent), 0) FROM TestResults tr JOIN Tests t ON t.Id = tr.TestId WHERE t.CourseId = $c),
                (SELECT COALESCE(MAX(Percent), 0) FROM TestResults tr JOIN Tests t ON t.Id = tr.TestId WHERE t.CourseId = $c)
            """;
        cmd.Parameters.AddWithValue("$c", courseId);
        using var r = cmd.ExecuteReader();
        if (!r.Read()) return new CourseStats();

        return new CourseStats
        {
            Lessons = r.GetInt32(0),
            Tests = r.GetInt32(1),
            Questions = r.GetInt32(2),
            Enrolled = r.GetInt32(3),
            AverageProgress = Convert.ToDouble(r.GetValue(4)),
            Attempts = r.GetInt32(5),
            Passed = r.GetInt32(6),
            AveragePercent = Convert.ToDouble(r.GetValue(7)),
            BestPercent = Convert.ToDouble(r.GetValue(8)),
        };
    }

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

    private static void RecalculateCourseProgress(SqliteConnection conn, SqliteTransaction transaction, int courseId)
    {
        using var cmd = conn.CreateCommand();
        cmd.Transaction = transaction;
        cmd.CommandText = """
            UPDATE Enrollments
            SET ProgressPercent = COALESCE((
                SELECT CASE
                    WHEN COUNT(l.Id) = 0 THEN 0
                    ELSE ROUND(
                        100.0 * COALESCE(SUM(CASE WHEN p.Completed = 1 THEN 1 ELSE 0 END), 0) / COUNT(l.Id),
                        1)
                END
                FROM Lessons l
                LEFT JOIN Progress p ON p.LessonId = l.Id AND p.UserId = Enrollments.UserId
                WHERE l.CourseId = Enrollments.CourseId
            ), 0)
            WHERE CourseId = $c
            """;
        cmd.Parameters.AddWithValue("$c", courseId);
        cmd.ExecuteNonQuery();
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

    public string PercentLabel => $"{Percent:0.#}%";
    public string ScoreLabel => $"{Score} из {MaxScore}";
    public string PassedLabel => Passed ? "Сдано" : "Не сдано";
    public string TakenAtLabel => TakenAt.ToLocalTime().ToString("dd.MM.yyyy HH:mm");
    public string Initials
    {
        get
        {
            var parts = StudentName.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 0) return "?";
            return parts.Length == 1
                ? parts[0][..1].ToUpperInvariant()
                : string.Concat(parts[0][..1], parts[1][..1]).ToUpperInvariant();
        }
    }
}

public class EnrolledStudent
{
    public int UserId { get; set; }
    public string Name { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public double ProgressPercent { get; set; }

    public string ProgressLabel => $"{ProgressPercent:0}%";
    public bool IsCompleted => ProgressPercent >= 99.5;
    public string StateLabel => IsCompleted ? "Курс пройден" : "В процессе";
    public string Initials
    {
        get
        {
            var parts = Name.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 0) return "?";
            return parts.Length == 1
                ? parts[0][..1].ToUpperInvariant()
                : string.Concat(parts[0][..1], parts[1][..1]).ToUpperInvariant();
        }
    }
}

public class CourseStats
{
    public int Lessons { get; set; }
    public int Tests { get; set; }
    public int Questions { get; set; }
    public int Enrolled { get; set; }
    public double AverageProgress { get; set; }
    public int Attempts { get; set; }
    public int Passed { get; set; }
    public double AveragePercent { get; set; }
    public double BestPercent { get; set; }

    public int Failed => Math.Max(0, Attempts - Passed);
    public string EnrolledLabel => Enrolled.ToString();
    public string ContentLabel => $"{Lessons} уроков · {Tests} тестов · {Questions} вопросов";
    public string AverageProgressLabel => $"{AverageProgress:0}%";
    public string AttemptsLabel => Attempts.ToString();
    public string PassedLabel => Passed.ToString();
    public string AveragePercentLabel => Attempts == 0 ? "—" : $"{AveragePercent:0}%";
    public string BestPercentLabel => Attempts == 0 ? "—" : $"{BestPercent:0}%";
    public string PassRateLabel => Attempts == 0 ? "нет попыток" : $"{100.0 * Passed / Attempts:0}% сдано";
}
