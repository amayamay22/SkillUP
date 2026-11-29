using Microsoft.Data.Sqlite;

namespace SkillUp.Services;

/// <summary>
/// Слой доступа к локальной SQLite-базе SKILLUP.
/// </summary>
public sealed class DatabaseService
{
    public static DatabaseService Instance { get; } = new();

    public string DbPath { get; }
    private string ConnectionString => $"Data Source={DbPath}";

    private DatabaseService()
    {
        var folder = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "SkillUp");
        Directory.CreateDirectory(folder);
        DbPath = Path.Combine(folder, "skillup.db");
    }

    public SqliteConnection OpenConnection()
    {
        var conn = new SqliteConnection(ConnectionString);
        conn.Open();
        return conn;
    }

    /// <summary>
    /// Создать схему (если нет) и заполнить демо-данными.
    /// </summary>
    public void Initialize()
    {
        using var conn = OpenConnection();
        CreateSchema(conn);
        SeedIfEmpty(conn);
    }

    private static void CreateSchema(SqliteConnection conn)
    {
        const string sql = """
        CREATE TABLE IF NOT EXISTS Users (
            Id           INTEGER PRIMARY KEY AUTOINCREMENT,
            Name         TEXT NOT NULL,
            Email        TEXT NOT NULL UNIQUE,
            PasswordHash TEXT NOT NULL,
            PasswordSalt TEXT NOT NULL,
            Role         INTEGER NOT NULL DEFAULT 0,
            Grade        INTEGER NULL,
            CreatedAt    TEXT NOT NULL DEFAULT (datetime('now'))
        );

        CREATE TABLE IF NOT EXISTS Subjects (
            Id          INTEGER PRIMARY KEY AUTOINCREMENT,
            Name        TEXT NOT NULL,
            Icon        TEXT NOT NULL DEFAULT '',
            Description TEXT NOT NULL DEFAULT ''
        );

        CREATE TABLE IF NOT EXISTS Courses (
            Id          INTEGER PRIMARY KEY AUTOINCREMENT,
            SubjectId   INTEGER NOT NULL REFERENCES Subjects(Id) ON DELETE CASCADE,
            Title       TEXT NOT NULL,
            Description TEXT NOT NULL DEFAULT '',
            Grade       INTEGER NOT NULL DEFAULT 8,
            Topic       TEXT NOT NULL DEFAULT '',
            TeacherId   INTEGER NULL REFERENCES Users(Id) ON DELETE SET NULL,
            CreatedAt   TEXT NOT NULL DEFAULT (datetime('now'))
        );

        CREATE TABLE IF NOT EXISTS Lessons (
            Id       INTEGER PRIMARY KEY AUTOINCREMENT,
            CourseId INTEGER NOT NULL REFERENCES Courses(Id) ON DELETE CASCADE,
            Title    TEXT NOT NULL,
            Content  TEXT NOT NULL DEFAULT '',
            "Order"  INTEGER NOT NULL DEFAULT 0,
            VideoUrl TEXT NULL
        );

        CREATE TABLE IF NOT EXISTS Tests (
            Id               INTEGER PRIMARY KEY AUTOINCREMENT,
            CourseId         INTEGER NOT NULL REFERENCES Courses(Id) ON DELETE CASCADE,
            LessonId         INTEGER NULL REFERENCES Lessons(Id) ON DELETE SET NULL,
            Title            TEXT NOT NULL,
            Description      TEXT NOT NULL DEFAULT '',
            TimeLimitMinutes INTEGER NOT NULL DEFAULT 0,
            PassingScore     INTEGER NOT NULL DEFAULT 60
        );

        CREATE TABLE IF NOT EXISTS Questions (
            Id            INTEGER PRIMARY KEY AUTOINCREMENT,
            TestId        INTEGER NOT NULL REFERENCES Tests(Id) ON DELETE CASCADE,
            Text          TEXT NOT NULL,
            Type          INTEGER NOT NULL DEFAULT 0,
            OptionsJson   TEXT NOT NULL DEFAULT '[]',
            CorrectAnswer TEXT NOT NULL DEFAULT '',
            Points        INTEGER NOT NULL DEFAULT 1,
            "Order"       INTEGER NOT NULL DEFAULT 0
        );

        CREATE TABLE IF NOT EXISTS Enrollments (
            Id              INTEGER PRIMARY KEY AUTOINCREMENT,
            UserId          INTEGER NOT NULL REFERENCES Users(Id) ON DELETE CASCADE,
            CourseId        INTEGER NOT NULL REFERENCES Courses(Id) ON DELETE CASCADE,
            EnrolledAt      TEXT NOT NULL DEFAULT (datetime('now')),
            ProgressPercent REAL NOT NULL DEFAULT 0,
            UNIQUE (UserId, CourseId)
        );

        CREATE TABLE IF NOT EXISTS TestResults (
            Id         INTEGER PRIMARY KEY AUTOINCREMENT,
            UserId     INTEGER NOT NULL REFERENCES Users(Id) ON DELETE CASCADE,
            TestId     INTEGER NOT NULL REFERENCES Tests(Id) ON DELETE CASCADE,
            Score      INTEGER NOT NULL,
            MaxScore   INTEGER NOT NULL,
            Percent    REAL NOT NULL,
            Passed     INTEGER NOT NULL DEFAULT 0,
            AnswersJson TEXT NOT NULL DEFAULT '{}',
            TakenAt    TEXT NOT NULL DEFAULT (datetime('now'))
        );

        CREATE TABLE IF NOT EXISTS Progress (
            Id          INTEGER PRIMARY KEY AUTOINCREMENT,
            UserId      INTEGER NOT NULL REFERENCES Users(Id) ON DELETE CASCADE,
            LessonId    INTEGER NOT NULL REFERENCES Lessons(Id) ON DELETE CASCADE,
            Completed   INTEGER NOT NULL DEFAULT 0,
            CompletedAt TEXT NULL,
            UNIQUE (UserId, LessonId)
        );

        CREATE TABLE IF NOT EXISTS Achievements (
            Id          INTEGER PRIMARY KEY AUTOINCREMENT,
            Code        TEXT NOT NULL UNIQUE,
            Title       TEXT NOT NULL,
            Description TEXT NOT NULL DEFAULT '',
            Icon        TEXT NOT NULL DEFAULT '★'
        );

        CREATE TABLE IF NOT EXISTS UserAchievements (
            Id            INTEGER PRIMARY KEY AUTOINCREMENT,
            UserId        INTEGER NOT NULL REFERENCES Users(Id) ON DELETE CASCADE,
            AchievementId INTEGER NOT NULL REFERENCES Achievements(Id) ON DELETE CASCADE,
            EarnedAt      TEXT NOT NULL DEFAULT (datetime('now')),
            UNIQUE (UserId, AchievementId)
        );
        """;

        using var cmd = conn.CreateCommand();
        cmd.CommandText = sql;
        cmd.ExecuteNonQuery();
    }

    private static void SeedIfEmpty(SqliteConnection conn)
    {
        // Предметы
        if (Count(conn, "Subjects") == 0)
        {
            InsertSubjects(conn);
        }

        // Курсы/уроки/тесты
        if (Count(conn, "Courses") == 0)
        {
            SeedCourses(conn);
        }

        // Достижения
        if (Count(conn, "Achievements") == 0)
        {
            SeedAchievements(conn);
        }
    }

    private static long Count(SqliteConnection conn, string table)
    {
        using var cmd = conn.CreateCommand();
        cmd.CommandText = $"SELECT COUNT(*) FROM {table}";
        return (long)cmd.ExecuteScalar()!;
    }

    private static void InsertSubjects(SqliteConnection conn)
    {
        var subjects = new (string Name, string Icon, string Desc)[]
        {
            ("Математика", "∑", "Алгебра, геометрия, тригонометрия и задачи."),
            ("Физика", "⚛", "Механика, электричество, оптика и термодинамика."),
            ("Химия", "⚗", "Вещества, реакции, таблица Менделеева."),
            ("Английский язык", "Aa", "Грамматика, словарный запас, аудирование."),
        };

        foreach (var s in subjects)
        {
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "INSERT INTO Subjects (Name, Icon, Description) VALUES ($n, $i, $d)";
            cmd.Parameters.AddWithValue("$n", s.Name);
            cmd.Parameters.AddWithValue("$i", s.Icon);
            cmd.Parameters.AddWithValue("$d", s.Desc);
            cmd.ExecuteNonQuery();
        }
    }

    private static void SeedCourses(SqliteConnection conn)
    {
        // Найти Id предметов по имени
        int math = SubjectId(conn, "Математика");
        int physics = SubjectId(conn, "Физика");
        int chem = SubjectId(conn, "Химия");
        int eng = SubjectId(conn, "Английский язык");

        AddCourse(conn, math, "Алгебра: квадратные уравнения", "Курс по решению квадратных уравнений.", 8, "Квадратные уравнения",
            lessons: new[] { ("Что такое квадратное уравнение", "ax² + bx + c = 0. Дискриминант D = b² − 4ac."), ("Формула корней", "x = (−b ± √D) / 2a. Разбор примеров.") },
            test: ("Тест: квадратные уравнения",
                new (string Q, string[] Opts, string Correct)[]
                {
                    ("Дискриминант уравнения x² − 5x + 6 = 0 равен:", new[]{"1","5","7","25"}, "1"),
                    ("Корни уравнения x² − 5x + 6 = 0:", new[]{"1 и 6","2 и 3","−2 и −3","нет корней"}, "1"),
                }));

        AddCourse(conn, physics, "Механика: законы Ньютона", "Основы классической механики.", 9, "Законы Ньютона",
            lessons: new[] { ("Первый закон Ньютона", "Тело сохраняет состояние покоя/движения без воздействия сил."), ("Второй закон Ньютона", "F = m·a. Сила равна произведению массы на ускорение."), ("Третий закон Ньютона", "Действие равно противодействию.") },
            test: ("Тест: законы Ньютона",
                new (string Q, string[] Opts, string Correct)[]
                {
                    ("Формула второго закона Ньютона:", new[]{"F = m·a","F = m·v","F = a/m","F = m + a"}, "0"),
                    ("Третий закон Ньютона говорит, что:", new[]{"действие равно противодействию","сила равна массе","тело всегда движется","инерция отсутствует"}, "0"),
                }));

        AddCourse(conn, chem, "Химия: таблица Менделеева", "Периодический закон и элементы.", 8, "Таблица Менделеева",
            lessons: new[] { ("Периодический закон", "Свойства элементов периодично зависят от заряда ядра."), ("Периоды и группы", "Разбор строения таблицы Менделеева.") },
            test: ("Тест: таблица Менделеева",
                new (string Q, string[] Opts, string Correct)[]
                {
                    ("Химический символ водорода:", new[]{"O","H","He","Na"}, "1"),
                    ("Кислород находится в группе:", new[]{"1","2","6","8"}, "2"),
                }));

        AddCourse(conn, eng, "English: Present Simple", "Настоящее простое время.", 7, "Present Simple",
            lessons: new[] { ("Present Simple: образование", "I/You/We/They + V; He/She/It + V(s)."), ("Present Simple: отрицание и вопрос", "do/does + not; Do/Does + subject + V?") },
            test: ("Test: Present Simple",
                new (string Q, string[] Opts, string Correct)[]
                {
                    ("She ___ to school every day.", new[]{"go","goes","going","gone"}, "1"),
                    ("They ___ not like coffee.", new[]{"do","does","is","are"}, "0"),
                }));
    }

    private static void AddCourse(
        SqliteConnection conn, int subjectId, string title, string desc, int grade, string topic,
        (string Title, string Content)[] lessons,
        (string Title, (string Q, string[] Opts, string Correct)[] Questions) test)
    {
        long courseId;
        using (var cmd = conn.CreateCommand())
        {
            cmd.CommandText = "INSERT INTO Courses (SubjectId, Title, Description, Grade, Topic) VALUES ($s,$t,$d,$g,$topic); SELECT last_insert_rowid();";
            cmd.Parameters.AddWithValue("$s", subjectId);
            cmd.Parameters.AddWithValue("$t", title);
            cmd.Parameters.AddWithValue("$d", desc);
            cmd.Parameters.AddWithValue("$g", grade);
            cmd.Parameters.AddWithValue("$topic", topic);
            courseId = (long)cmd.ExecuteScalar()!;
        }

        int order = 0;
        foreach (var (lessonTitle, content) in lessons)
        {
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "INSERT INTO Lessons (CourseId, Title, Content, \"Order\") VALUES ($c,$t,$content,$o)";
            cmd.Parameters.AddWithValue("$c", courseId);
            cmd.Parameters.AddWithValue("$t", lessonTitle);
            cmd.Parameters.AddWithValue("$content", content);
            cmd.Parameters.AddWithValue("$o", order++);
            cmd.ExecuteNonQuery();
        }

        long testId;
        using (var cmd = conn.CreateCommand())
        {
            cmd.CommandText = "INSERT INTO Tests (CourseId, Title, Description, PassingScore) VALUES ($c,$t,$d,60); SELECT last_insert_rowid();";
            cmd.Parameters.AddWithValue("$c", courseId);
            cmd.Parameters.AddWithValue("$t", test.Title);
            cmd.Parameters.AddWithValue("$d", "Проверка знаний по теме.");
            testId = (long)cmd.ExecuteScalar()!;
        }

        int qOrder = 0;
        foreach (var (q, opts, correct) in test.Questions)
        {
            var optionsJson = System.Text.Json.JsonSerializer.Serialize(opts);
            // CorrectAnswer хранится как индекс правильного варианта (строка) для single-choice
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "INSERT INTO Questions (TestId, Text, Type, OptionsJson, CorrectAnswer, Points, \"Order\") VALUES ($t,$q,0,$o,$c,1,$ord)";
            cmd.Parameters.AddWithValue("$t", testId);
            cmd.Parameters.AddWithValue("$q", q);
            cmd.Parameters.AddWithValue("$o", optionsJson);
            cmd.Parameters.AddWithValue("$c", correct);
            cmd.Parameters.AddWithValue("$ord", qOrder++);
            cmd.ExecuteNonQuery();
        }
    }

    private static int SubjectId(SqliteConnection conn, string name)
    {
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT Id FROM Subjects WHERE Name = $n LIMIT 1";
        cmd.Parameters.AddWithValue("$n", name);
        return Convert.ToInt32(cmd.ExecuteScalar());
    }

    private static void SeedAchievements(SqliteConnection conn)
    {
        var achievements = new (string Code, string Title, string Desc, string Icon)[]
        {
            ("first_course", "Первый курс", "Записаться на первый курс.", "🎓"),
            ("first_test", "Первый тест", "Пройти первый тест.", "✅"),
            ("perfect_score", "Отличник", "Получить 100% в тесте.", "🏆"),
            ("streak_7", "Серия 7 дней", "Учиться 7 дней подряд.", "🔥"),
            ("course_done", "Курс пройден", "Завершить курс на 100%.", "🚀"),
        };

        foreach (var a in achievements)
        {
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "INSERT INTO Achievements (Code, Title, Description, Icon) VALUES ($c,$t,$d,$i)";
            cmd.Parameters.AddWithValue("$c", a.Code);
            cmd.Parameters.AddWithValue("$t", a.Title);
            cmd.Parameters.AddWithValue("$d", a.Desc);
            cmd.Parameters.AddWithValue("$i", a.Icon);
            cmd.ExecuteNonQuery();
        }
    }
}
