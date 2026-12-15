using Microsoft.Data.Sqlite;

namespace SkillUp.Services;

/// <summary>
/// Слой доступа к локальной SQLite-базе SKILLUP.
/// </summary>
public sealed class DatabaseService
{
    private const string SeedContentCompletedKey = "SeedContentCompleted";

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
        EnsureUserAvatarColumn(conn);
        SeedIfEmpty(conn);
        // Этап: полноценные учебные материалы для встроенных уроков/курсов (и для уже существующей БД).
        // Аддитивно при первом заполнении; удалённые пользователем курсы потом не восстанавливаем.
        if (!MetadataFlag(conn, SeedContentCompletedKey))
        {
            SeedContent(conn);
            SetMetadataFlag(conn, SeedContentCompletedKey);
        }

        // Аддитивно: больше достижений (без дублей по Code, без удаления).
        SeedAchievementsContent(conn);

        // Аддитивно: заполнить ранее созданные пустые/placeholder-уроки реальным материалом.
        UpdateGeneratedContent(conn);

        UpdateSeedMaterials(conn);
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
            AvatarKey    TEXT NOT NULL DEFAULT '',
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

        CREATE TABLE IF NOT EXISTS AppMetadata (
            Key   TEXT PRIMARY KEY,
            Value TEXT NOT NULL DEFAULT ''
        );

        CREATE TABLE IF NOT EXISTS UserAchievements (
            Id            INTEGER PRIMARY KEY AUTOINCREMENT,
            UserId        INTEGER NOT NULL REFERENCES Users(Id) ON DELETE CASCADE,
            AchievementId INTEGER NOT NULL REFERENCES Achievements(Id) ON DELETE CASCADE,
            EarnedAt      TEXT NOT NULL DEFAULT (datetime('now')),
            UNIQUE (UserId, AchievementId)
        );

        CREATE TABLE IF NOT EXISTS ReviewCards (
            Id             INTEGER PRIMARY KEY AUTOINCREMENT,
            UserId         INTEGER NOT NULL REFERENCES Users(Id) ON DELETE CASCADE,
            Kind           TEXT NOT NULL DEFAULT 'Question',
            SourceId       INTEGER NULL,
            Front          TEXT NOT NULL,
            Back           TEXT NOT NULL DEFAULT '',
            EaseFactor     REAL NOT NULL DEFAULT 2.5,
            IntervalDays   INTEGER NOT NULL DEFAULT 0,
            Repetitions    INTEGER NOT NULL DEFAULT 0,
            DueAt          TEXT NOT NULL DEFAULT (date('now')),
            LastReviewedAt TEXT NULL,
            LastQuality    INTEGER NULL,
            CreatedAt      TEXT NOT NULL DEFAULT (datetime('now')),
            UNIQUE (UserId, Kind, SourceId)
        );
        """;

        using var cmd = conn.CreateCommand();
        cmd.CommandText = sql;
        cmd.ExecuteNonQuery();
    }

    /// <summary>
    /// Аддитивная миграция: в уже существующей БД добавляет Users.AvatarKey,
    /// если колонки ещё нет. Схему существующих таблиц не пересоздаёт.
    /// </summary>
    private static void EnsureUserAvatarColumn(SqliteConnection conn)
    {
        var hasColumn = false;
        using (var cmd = conn.CreateCommand())
        {
            cmd.CommandText = "PRAGMA table_info(Users)";
            using var reader = cmd.ExecuteReader();
            while (reader.Read())
            {
                if (string.Equals(reader.GetString(1), "AvatarKey", StringComparison.OrdinalIgnoreCase))
                {
                    hasColumn = true;
                    break;
                }
            }
        }

        if (hasColumn) return;

        using var alter = conn.CreateCommand();
        alter.CommandText = "ALTER TABLE Users ADD COLUMN AvatarKey TEXT NOT NULL DEFAULT ''";
        alter.ExecuteNonQuery();
    }

    private static void SeedIfEmpty(SqliteConnection conn)
    {
        // Предметы
        if (Count(conn, "Subjects") == 0)
        {
            InsertSubjects(conn);
        }

        // Курсы/уроки/тесты
        if (Count(conn, "Courses") == 0 && !MetadataFlag(conn, SeedContentCompletedKey))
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

    private static bool MetadataFlag(SqliteConnection conn, string key)
    {
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT Value FROM AppMetadata WHERE Key=$key LIMIT 1";
        cmd.Parameters.AddWithValue("$key", key);
        return Convert.ToString(cmd.ExecuteScalar()) == "1";
    }

    private static void SetMetadataFlag(SqliteConnection conn, string key)
    {
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            INSERT INTO AppMetadata (Key, Value) VALUES ($key, '1')
            ON CONFLICT(Key) DO UPDATE SET Value='1';
            """;
        cmd.Parameters.AddWithValue("$key", key);
        cmd.ExecuteNonQuery();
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

    // ============ Расширенный контент: больше предметов + по 5 курсов на предмет ============

    private sealed record SubjectSeed(string Name, string Icon, string Desc, string[] Topics);

    /// <summary>Интересный факт/суть темы (для наполнения учебного материала).</summary>
    private static readonly Dictionary<string, string> TopicFacts = new()
    {
        ["Квадратные уравнения"] = "Квадратное уравнение имеет вид ax² + bx + c = 0 (a ≠ 0). Число корней зависит от дискриминанта D = b² − 4ac: D>0 → два корня, D=0 → один, D<0 → корней нет. Корни: x = (−b ± √D)/(2a).",
        ["Функции и графики"] = "Функция y = f(x) каждому x ставит в соответствие одно y. График — наглядная картина. Прямая y = kx + b и парабола y = ax² + bx + c — частые примеры; точки пересечения с осями и вершина помогают анализировать поведение.",
        ["Геометрия: треугольники"] = "Сумма углов любого треугольника равна 180°. Теорема Пифагора: a² + b² = c² для прямоугольного. Медианы, высоты и биссектрисы пересекаются в центрах; критерии подобия помогают находить неизвестные стороны.",
        ["Проценты и пропорции"] = "Процент — сотая часть. p% от числа X = X·p/100. Пропорция a/b = c/d означает равенство отношений; отсюда ad = bc. Полезно для скидок, наценок, смесей и масштаба карт.",
        ["Вероятность и статистика"] = "Вероятность события от 0 до 1 = число благоприятных исходов / всего. Среднее арифметическое, медиана и мода описывают данные; частота показывает редкость. Статистика помогает делать выводы, но берегитесь выборки.",
        ["Законы Ньютона"] = "1) Тело без внешних сил сохраняет покой/равномерное движение. 2) F = m·a. 3) Силы действия и противодействия равны и противоположны. Это основа классической механики.",
        ["Электричество"] = "Ток I = U/R (закон Ома). Заряды: + и −; единица тока — ампер, напряжения — вольт, сопротивления — ом. Закон Джоуля-Ленца: Q = I²Rt. Последовательное и параллельное соединение дают разные R.",
        ["Оптика"] = "Свет распространяется прямолинейно. Отражение (угол падения = углу отражения) и преломление (закон Снеллиуса) объясняют зеркала, линзы, радугу. Белый свет раскладывается в спектр.",
        ["Тепловые явления"] = "Температура — мера средней энергии частиц; теплота Q = c·m·Δt. Агрегатные состояния: твёрдое/жидкое/газ. Теплопередача: теплопроводность, конвекция, излучение.",
        ["Давление и Архимед"] = "Давление p = F/S. В жидкости p = ρgh (гидростатика). Закон Архимеда: на тело в жидкости действует выталкивающая сила, равная весу вытесненной жидкости. Почему плавают корабли.",
        ["Таблица Менделеева"] = "Периодический закон: свойства элементов периодично зависят от заряда ядра. Периоды — строки, группы — столбцы. Атомная масса, валентность, металлы/неметаллы. Открытие Менделеевым в 1869 г.",
        ["Химические реакции"] = "В реакции перераспределяются связи; вещества превращаются. Закон сохранения массы. Уравнивание уравнения; реакции: соединение, разложение, замещение, обмен. Окисление и восстановление.",
        ["Кислоты и основания"] = "Кислоты (H+) + основания (OH−) → соль + вода (нейтрализация). pH <7 кислая, =7 нейтральная, >7 щелочная среда. Индикаторы (лакмус, фенолфталеин). Прочные кислоты/основания диссоциируют полностью.",
        ["Состав вещества"] = "Вещество состоит из молекул/ионов, атомы — из протонов, нейтронов, электронов. Простые и сложные вещества. Смеси отличаются от чистых веществ. Атомный номер, массовое число, изотопы.",
        ["Металлы и неметаллы"] = "Металлы: блеск, проводимость, ковкость, пластичность; образуют основания. Неметаллы — хрупкие, часто непроводники, образуют кислоты. Полуметаллы. Коррозия металлов и защита от неё.",
        ["Present Simple"] = "Настоящее простое время для фактов, рутины, постоянных действий. I/You/We/They + V; He/She/It + V(s/es). Отрицание do/does not; вопрос do/does. Вспомогательные слова always, usually, every day.",
        ["Present Continuous"] = "Действие прямо сейчас или временное. am/is/are + V-ing. Слова now, at the moment. Сравните с Present Simple (рутина vs процесс).",
        ["Past Simple"] = "Завершённое действие в прошлом. Правильные глаголы + -ed; неправильные формы. Отрицание did not; вопрос did. Маркеры: yesterday, last week, ago.",
        ["Future Simple"] = "Предсказания, спонтанные решения, обещания. will + V; will not; will + subject + V? Также going to для планов. Маркеры: tomorrow, next week, in the future.",
        ["Словарный запас"] = "Учите слова в контексте, синонимы/антонимы, коллокации. Повторение с интервалами улучшает запоминание. Чтение и аудирование расширяют лексику. Словообразование: приставки/суффиксы.",
        ["Клетка"] = "Клетка — базовая единица жизни. Прокариоты без ядра; эукариоты с ядром. Органеллы: митохондрии, рибосомы, хлоропласты. Деление клетки — митоз и мейоз.",
        ["Человек и здоровье"] = "Системы организма: скелет, мышцы, нервная, кровеносная, дыхательная, пищеварительная. Иммунитет, питание, сон, гигиена. Профилактика болезней лучше лечения.",
        ["Растения"] = "Фотосинтез превращает свет в энергию (CO₂ + H₂O → глюкоза + O₂). Корни, стебель, листья, цветок. Вода и минералы из почвы; транспорт соков. Размножение.",
        ["Животные"] = "Разнообразие от губок до млекопитающих. Позвоночные/беспозвоночные. Питание, дыхание, выделение, размножение. Адаптации к среде. Миграции и поведение.",
        ["Экология"] = "Экосистемы: продуценты, консьюменты, редуценты; пищевые цепи. Циклы веществ. Биоразнообразие. Загрязнение и охрана природы; принцип «Reduce-Reuse-Recycle».",
        ["Древний мир"] = "Древние цивилизации: Месопотамия, Древний Египет, Древняя Греция, Рим. Письменность, право, демократия, философия. Наследие — основа культуры и государственности.",
        ["Средневековье"] = "Период после падения Рима; феодализм; рыцарство; расцвет исламской культуры; Крестовые походы; Великая хартия вольностей. Рост городов и торговли к концу эпохи.",
        ["Новое время"] = "Великие географические открытия; Ренессанс; Реформация; научная революция (Коперник, Ньютон); Просвещение; революции XVII–XIX вв. Формирование новой карты мира.",
        ["Россия XX век"] = "Революция 1917; СССР; Великая Отечественная война 1941–1945; космос; перестройка 1991; становление современной России. Ключевые события и личности.",
        ["Исторические источники"] = "Письменные, материальные, устные источники; археология. Достоверность, датировка, критика источника. Историк реконструирует прошлое, сопоставляя свидетельства.",
        ["Карта"] = "Карта — масштабное изображение земной поверхности. Масштаб, легенда, сетка координат (широта/долгота), проекции. Топографические и тематические карты.",
        ["Климат"] = "Климат — многолетний режим погоды. Факторы: широта, высота, океаничность, течения. Климатические пояса. Глобальное потепление и влияние человека.",
        ["Материки"] = "6 материков: Евразия, Африка, Северная/Южная Америка, Австралия, Антарктида. Океаны. Тектонические плиты формируют рельеф; горы, равнины, реки.",
        ["Природные зоны"] = "Зоны по климату/растительности: тундра, тайга, степь, пустыня, лес, саванна, тропики. Изменяются с широтой и высотой. Антропогенное влияние.",
        ["Население"] = "Численность, плотность, рождаемость/смертность, миграция. Урбанизация. Демографическая пирамида. Рост населения Земли и ресурсы.",
        ["Орфография"] = "Правописание. Правила: безударные гласные, приставки, корни, суффиксы; н/нн; не/ни; ъ/ь. Словарные слова. Проверка через формы слова.",
        ["Пунктуация"] = "Знаки препинания: запятая, точка, тире, двоеточие, точка с запятой. Правила для придаточных, однородных членов, прямой речи, вводных слов. Авторская пунктуация.",
        ["Лексика"] = "Значение слова; синонимы/антонимы; омонимы; словообразование; устойчивые выражения. Стили речи; экспрессивные средства. Расширение словарного запаса чтением.",
        ["Морфология"] = "Части речи и их грамматические признаки. Склонение существительных/прилагательных; спряжение глаголов. Разбор слова по составу. Наклонение, вид, залог.",
        ["Синтаксис"] = "Предложение как синтаксическая единица. Подлежащее/сказуемое; дополнение/обстоятельство. Простые и сложные предложения; члены предложения. Согласование, управление, примыкание.",
    };

    /// <summary>Три наполненных урока на тему (вместо пустых заглушек).</summary>
    private static (string Title, string Content)[] BuildTopicLessons(string subjectName, string topic)
    {
        string fact = TopicFacts.TryGetValue(topic, out var f) ? f : $"Тема «{topic}» в предмете {subjectName}.";
        return new[]
        {
            ($"{topic}: основы", BuildLesson(subjectName, topic, "Основы", fact)),
            ($"{topic}: разбор примеров", BuildLesson(subjectName, topic, "Разбор примеров", fact)),
            ($"{topic}: контрольные вопросы", BuildLesson(subjectName, topic, "Контрольные вопросы", fact)),
        };
    }

    private static string BuildLesson(string subjectName, string topic, string kind, string fact)
    {
        return $"""
            Тема: {topic}
            Предмет: {subjectName}
            Раздел урока: {kind}

            Что нужно знать:
            {fact}

            Ключевые идеи:
            • Выделите главное определение и формулировки.
            • Запомните обозначения и единицы/термины темы.
            • Свяжите тему с примерами из школьной программы.

            Пример и разбор:
            1) Запишите условие.
            2) Определите, какое правило/формула темы применимо.
            3) Решите по шагам и проверьте результат.

            Интересно:
            {fact}

            После изучения переходите к тесту — он проверит понимание темы.
            """;
    }

    private static readonly SubjectSeed[] SubjectSeeds = new SubjectSeed[]
    {
        new("Математика", "∑", "Алгебра, геометрия, тригонометрия и задачи.",
            new[]{ "Квадратные уравнения", "Функции и графики", "Геометрия: треугольники", "Проценты и пропорции", "Вероятность и статистика" }),
        new("Физика", "⚛", "Механика, электричество, оптика и термодинамика.",
            new[]{ "Законы Ньютона", "Электричество", "Оптика", "Тепловые явления", "Давление и Архимед" }),
        new("Химия", "⚗", "Вещества, реакции, таблица Менделеева.",
            new[]{ "Таблица Менделеева", "Химические реакции", "Кислоты и основания", "Состав вещества", "Металлы и неметаллы" }),
        new("Английский язык", "Aa", "Грамматика, словарный запас, аудирование.",
            new[]{ "Present Simple", "Present Continuous", "Past Simple", "Future Simple", "Словарный запас" }),
        new("Биология", "🧬", "Клетка, организмы, экология.",
            new[]{ "Клетка", "Человек и здоровье", "Растения", "Животные", "Экология" }),
        new("История", "🏛", "От древности до наших дней.",
            new[]{ "Древний мир", "Средневековье", "Новое время", "Россия XX век", "Исторические источники" }),
        new("География", "🌍", "Земля, климат, население.",
            new[]{ "Карта", "Климат", "Материки", "Природные зоны", "Население" }),
        new("Русский язык", "✍", "Орфография, пунктуация, лексика.",
            new[]{ "Орфография", "Пунктуация", "Лексика", "Морфология", "Синтаксис" }),
    };

    /// <summary>Идемпотентно: добавить недостающие предметы и курсы, чтобы у каждого предмета было ≥5 курсов.</summary>
    private static void SeedContent(SqliteConnection conn)
    {
        foreach (var seed in SubjectSeeds)
        {
            int subjectId = SubjectId(conn, seed.Name);
            if (subjectId <= 0)
            {
                subjectId = InsertSubject(conn, seed.Name, seed.Icon, seed.Desc);
            }

            EnsureFiveCourses(conn, subjectId, seed.Name, seed.Topics);
        }
    }

    private static void EnsureFiveCourses(SqliteConnection conn, int subjectId, string subjectName, string[] topics)
    {
        const int target = 5;

        foreach (var topic in topics)
        {
            if (CourseCountForSubject(conn, subjectId) >= target) break;

            string title = $"{subjectName}: {topic}";
            if (CourseTitleExists(conn, subjectId, title)) continue;

            AddCourse(
                conn,
                subjectId,
                title,
                $"Курс по теме «{topic}». Уроки + тест.",
                grade: 8,
                topic: topic,
                lessons: BuildTopicLessons(subjectName, topic),
                test: (
                    $"Тест: {topic}",
                    new (string Q, string[] Opts, string Correct)[]
                    {
                        ($"Какая тема этого курса?", new[]{ topic, "Другое", "Не помню", "—" }, "0"),
                    }));
        }
    }

    private static int CourseCountForSubject(SqliteConnection conn, int subjectId)
    {
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT COUNT(*) FROM Courses WHERE SubjectId = $s";
        cmd.Parameters.AddWithValue("$s", subjectId);
        return Convert.ToInt32(cmd.ExecuteScalar());
    }

    private static bool CourseTitleExists(SqliteConnection conn, int subjectId, string title)
    {
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT COUNT(*) FROM Courses WHERE SubjectId = $s AND Title = $t";
        cmd.Parameters.AddWithValue("$s", subjectId);
        cmd.Parameters.AddWithValue("$t", title);
        return (long)cmd.ExecuteScalar()! > 0;
    }

    private static int InsertSubject(SqliteConnection conn, string name, string icon, string desc)
    {
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "INSERT INTO Subjects (Name, Icon, Description) VALUES ($n, $i, $d); SELECT last_insert_rowid();";
        cmd.Parameters.AddWithValue("$n", name);
        cmd.Parameters.AddWithValue("$i", icon);
        cmd.Parameters.AddWithValue("$d", desc);
        return Convert.ToInt32(cmd.ExecuteScalar());
    }

    private static int SubjectId(SqliteConnection conn, string name)
    {
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT Id FROM Subjects WHERE Name = $n LIMIT 1";
        cmd.Parameters.AddWithValue("$n", name);
        return Convert.ToInt32(cmd.ExecuteScalar());
    }

    /// <summary>
    /// Заполнить полноценные учебные материалы для встроенных уроков/курсов.
    /// Идемпотентно; схему не меняет; параметры SQL; не трогает пользовательские данные/прогресс/тесты.
    /// Обновляет только известные встроенные заголовки (seed) и их описания.
    /// </summary>
    private static void UpdateSeedMaterials(SqliteConnection conn)
    {
        // (Заголовок урока, полный материал)
        var lessons = new (string Title, string Content)[]
        {
            ("Что такое квадратное уравнение", """
Квадратное уравнение — это уравнение вида ax² + bx + c = 0, где a, b, c — числа, a ≠ 0, а x — неизвестное.

Примеры:
• x² − 5x + 6 = 0 (a = 1, b = −5, c = 6);
• 2x² + 3x − 2 = 0 (a = 2, b = 3, c = −2);
• x² + 4 = 0 (b = 0);
• x² − 9x = 0 (c = 0).

Коэффициент a стоит при x², b — при x, c — свободный член.

Дискриминант. Число корней зависит от дискриминанта D = b² − 4ac:
• D > 0 — два разных корня;
• D = 0 — один корень (два совпадающих);
• D < 0 — действительных корней нет.

Если b = 0, уравнение x² + c = 0 решают вынесением x² = −c (корни ±√(−c), если −c ≥ 0). Если c = 0, уравнение x² + bx = 0 решают разложением x(x + b) = 0: x = 0 или x = −b.

Пример. x² − 5x + 6 = 0: a = 1, b = −5, c = 6; D = (−5)² − 4·1·6 = 25 − 24 = 1 > 0 → два корня.
"""),
            ("Формула корней", """
Корни квадратного уравнения ax² + bx + c = 0 (a ≠ 0) находят по формуле корней:

    x = (−b ± √D) / (2a),   где D = b² − 4ac.

Если D > 0, берут два значения (с «+» и «−»):
    x₁ = (−b + √D) / 2a;   x₂ = (−b − √D) / 2a.
Если D = 0: x = −b / 2a (один корень).
Если D < 0: действительных корней нет.

Разбор примера. x² − 5x + 6 = 0:
a = 1, b = −5, c = 6; D = 25 − 24 = 1; √D = 1;
x₁ = (5 + 1) / 2 = 3;   x₂ = (5 − 1) / 2 = 2.
Проверка: подставь x = 3 и x = 2 — обе части равны 0.

Краткая форма для приведённого уравнения. Если a = 1 (x² + px + q = 0), то x = −p/2 ± √(p²/4 − q).

Теорема Виета. Для приведённого уравнения x² + px + q = 0 сумма корней x₁ + x₂ = −p, произведение x₁·x₂ = q. Полезно проверить ответ.

Порядок действий:
1) привести уравнение к виду ax² + bx + c = 0;
2) найти a, b, c;
3) вычислить D;
4) подставить в формулу корней;
5) проверить подстановкой.
"""),
            ("Первый закон Ньютона", """
Первый закон Ньютона (закон инерции): тело сохраняет состояние покоя или прямолинейного равномерного движения, если на него не действуют силы или действующие силы скомпенсированы (равнодействующая равна нулю).

Инерция — свойство тела сопротивляться изменению скорости. Чем больше масса, тем труднее разогнать или остановить тело.

Примеры:
• пассажир в тормозящем автобусе смещается вперёд (инерция);
• шайба на льду катится долго, потому что трение мало;
• тело в невесомости без воздействия сохраняет движение.

Если силы действуют, но в сумме дают ноль (ΣF = 0), тело не меняет состояние. Инерциальная система отсчёта — система, где свободное тело движется равномерно прямолинейно.
"""),
            ("Второй закон Ньютона", """
Второй закон Ньютона: ускорение тела прямо пропорционально равнодействующей силе и обратно пропорционально массе; направление ускорения совпадает с направлением равнодействующей.

Формула:  F = m·a  (или a = F / m).

• F — сила (Н, ньютон);
• m — масса (кг);
• a — ускорение (м/с²).

Если действует несколько сил, используют равнодействующую: ΣF = m·a. Если ΣF = 0, то a = 0 (покой или равномерное движение).

Пример. Тело m = 2 кг, сила F = 10 Н → a = 10 / 2 = 5 м/с². При той же силе более массивное тело ускоряется слабее.

Ньютон (Н) — сила, сообщающая массе 1 кг ускорение 1 м/с². Полезно помнить, что вес — это сила тяжести P = m·g.
"""),
            ("Третий закон Ньютона", """
Третий закон Ньютона: силы всегда возникают парами. Действие равно противодействию по модулю и противоположно по направлению.

Если тело A действует на тело B силой F, то B одновременно действует на A силой −F (той же природы, одинаковая величина, обратное направление).

Примеры:
• опираясь ногами, вы толкаете пол, пол толкает вас вверх/вперёд;
• ракета толкает газ назад, газ толкает ракету вперёд;
• при ходьбе нога толкает землю назад, земля толкает ногу вперёд.

Важно: силы пары приложены к РАЗНЫМ телам, поэтому не сокращают друг друга при применении второго закона к одному телу. Противодействие не отменяет действия.
"""),
            ("Периодический закон", """
Периодический закон Менделеева: свойства элементов периодично зависят от заряда ядра (числа протонов, атомного номера). Чем он больше, тем «дальше» элемент в таблице.

Таблица Менделеева — элементы по возрастанию атомного номера, сгруппированные по сходным свойствам. Элементы одной группы (столбца) имеют одинаковое число внешних электронов и похожие свойства; элементы одного периода (строки) имеют одинаковое число электронных слоёв.

Примеры групп: щелочные металлы (Li, Na, K...), галогены (F, Cl, Br...), благородные газы (He, Ne, Ar...).

Термины: атомный номер = число протонов; массовое число = протоны + нейтроны; изотопы — атомы одного элемента с разным числом нейтронов. По положению элемента предсказывают его свойства и формулы соединений.
"""),
            ("Периоды и группы", """
Строение таблицы Менделеева.

Периоды — горизонтальные строки. Номер периода = число электронных слоёв в атоме. Периоды 1–7 (плюс ряд лантаноидов/актиноидов).

Группы — вертикальные столбцы (1–18). Элементы одной группы имеют одинаковое число внешних (валентных) электронов и похожие свойства:
• группа 1 — щелочные металлы;
• группа 17 — галогены;
• группа 18 — благородные газы.

Основные подгруппы и побочные подгруппы (металлы/неметаллы). Металлы занимают большую часть таблицы; неметаллы — правый верхний угол. Между ними — полуметаллы. Сверху вниз в группе металличность растёт, неметалличность убывает; слева направо в периоде — наоборот.
"""),
            ("Present Simple: образование", """
Present Simple — настоящее простое время. Используется для постоянных действий, регулярных событий, фактов и расписаний.

Образование.
Утверждение: subject + V (глагол в исходной форме).
• I/You/We/They + V:  I work, You play, We study, They live.
• He/She/It + V(s/es):  He works, She plays, It rains, He goes, She watches, She studies.

Правила -s/-es для 3-го лица единственного числа:
• обычно + s: works, plays;
• после -s/-sh/-ch/-x/-z + es: watches, washes, teaches;
• глаголы на согласная + y → -ies: study → studies, try → tries;
• глаголы на гласная + y → +s: play → plays;
• неправильные: go → goes, have → has, do → does.

Наречия частотности: always, usually, often, sometimes, never, every day/week. Отрицание и вопрос — см. следующий урок. Пример: She ___ (go) to school every day → She goes.
"""),
            ("Present Simple: отрицание и вопрос", """
Present Simple: отрицание и вопрос с помощью вспомогательных глаголов do/does.

Отрицание.
• I/You/We/They + do not (don't) + V:  I don't like coffee.
• He/She/It + does not (doesn't) + V (базовая форма!):  She doesn't work.
Глагол после doesn't НЕ получает -s. Пример: They do not (don't) like coffee.

Вопрос.
• Do + subject + V?  Do you speak English?
• Does + subject + V? (базовая форма)  Does she work here?
• Краткие ответы: Yes, I do / No, I don't;  Yes, she does / No, she doesn't.

Специальные вопросы: What/Where/When + do/does + subject + V?  Where do you live? When does the train start?

Примеры: She ___ (not like) coffee → She doesn't like coffee. ___ they ___ (work)? → Do they work? ___ she ___ (go)? → Does she go?
"""),
        };

        // (Заголовок курса, описание)
        var courses = new (string Title, string Description)[]
        {
            ("Алгебра: квадратные уравнения", "Квадратные уравнения: определение, дискриминант, формула корней, приведённые уравнения, теорема Виета и пошаговый разбор задач. Материалы уроков + тест."),
            ("Механика: законы Ньютона", "Классическая механика: три закона Ньютона, сила/масса/ускорение F = m·a, инерция, действие и противодействие, инерциальные системы, примеры. Материалы уроков + тест."),
            ("Химия: таблица Менделеева", "Периодический закон, строение таблицы Менделеева, периоды и группы, атомный номер, массовое число, изотопы, металлы/неметаллы. Материалы уроков + тест."),
            ("English: Present Simple", "Present Simple: образование (-s/-es, go→goes...), отрицание do/does not, вопросы do/does, краткие ответы, наречия частотности. Материалы уроков + тест."),
        };

        // Исходный короткий seed-текст (до полного материала). Обновляем только его/наш полный текст,
        // НЕ затираем пользовательские/учительские правки (этап 7).
        var oldLesson = new Dictionary<string, string>
        {
            ["Что такое квадратное уравнение"] = "ax² + bx + c = 0. Дискриминант D = b² − 4ac.",
            ["Формула корней"] = "x = (−b ± √D) / 2a. Разбор примеров.",
            ["Первый закон Ньютона"] = "Тело сохраняет состояние покоя/движения без воздействия сил.",
            ["Второй закон Ньютона"] = "F = m·a. Сила равна произведению массы на ускорение.",
            ["Третий закон Ньютона"] = "Действие равно противодействию.",
            ["Периодический закон"] = "Свойства элементов периодично зависят от заряда ядра.",
            ["Периоды и группы"] = "Разбор строения таблицы Менделеева.",
            ["Present Simple: образование"] = "I/You/We/They + V; He/She/It + V(s).",
            ["Present Simple: отрицание и вопрос"] = "do/does + not; Do/Does + subject + V?",
        };

        foreach (var (title, content) in lessons)
        {
            using var cmd = conn.CreateCommand();
            // обновляем встроенный (seed) урок по заголовку ТОЛЬКО если он не изменён; ничего не удаляем
            cmd.CommandText = "UPDATE Lessons SET Content = $c WHERE Title = $t AND (Content = $old OR Content = $c)";
            cmd.Parameters.AddWithValue("$c", content);
            cmd.Parameters.AddWithValue("$t", title);
            cmd.Parameters.AddWithValue("$old", oldLesson.TryGetValue(title, out var o) ? o : "");
            cmd.ExecuteNonQuery();
        }

        var oldCourseDesc = new Dictionary<string, string>
        {
            ["Алгебра: квадратные уравнения"] = "Курс по решению квадратных уравнений.",
            ["Механика: законы Ньютона"] = "Основы классической механики.",
            ["Химия: таблица Менделеева"] = "Периодический закон и элементы.",
            ["English: Present Simple"] = "Настоящее простое время.",
        };

        foreach (var (title, description) in courses)
        {
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "UPDATE Courses SET Description = $d WHERE Title = $t AND (Description = $old OR Description = $d)";
            cmd.Parameters.AddWithValue("$d", description);
            cmd.Parameters.AddWithValue("$t", title);
            cmd.Parameters.AddWithValue("$old", oldCourseDesc.TryGetValue(title, out var o) ? o : "");
            cmd.ExecuteNonQuery();
        }
    }

    /// <summary>Заполнить ранее созданные placeholder-уроки реальным материалом. Только наши заглушки, не пользовательские правки.</summary>
    private static void UpdateGeneratedContent(SqliteConnection conn)
    {
        var suffixes = new (string Suffix, string Kind, string OldPhrase)[]
        {
            (": основы", "Основы", "Основные понятия темы"),
            (": разбор примеров", "Разбор примеров", "Пошаговый разбор типичных задач по теме"),
            (": контрольные вопросы", "Контрольные вопросы", "Проверьте понимание темы"),
        };

        var rows = new List<(int Id, string Title, string Content, string SubjectName)>();
        using (var cmd = conn.CreateCommand())
        {
            cmd.CommandText = """
                SELECT l.Id, l.Title, l.Content, s.Name
                FROM Lessons l
                JOIN Courses c ON c.Id = l.CourseId
                JOIN Subjects s ON s.Id = c.SubjectId
                """;
            using var r = cmd.ExecuteReader();
            while (r.Read())
                rows.Add((r.GetInt32(0), r.GetString(1), r.IsDBNull(2) ? string.Empty : r.GetString(2), r.GetString(3)));
        }

        foreach (var (id, title, content, subjectName) in rows)
        {
            foreach (var (suffix, kind, oldPhrase) in suffixes)
            {
                if (!title.EndsWith(suffix, StringComparison.Ordinal)) continue;

                string topic = title.Substring(0, title.Length - suffix.Length);

                // только если это НАША заглушка и уже не наполнено
                bool isPlaceholder =
                    content.StartsWith(oldPhrase, StringComparison.Ordinal) &&
                    !content.Contains("Что нужно знать:", StringComparison.Ordinal);
                if (!isPlaceholder) break;

                string fact = TopicFacts.TryGetValue(topic, out var f) ? f : $"Тема «{topic}» в предмете {subjectName}.";
                string newContent = BuildLesson(subjectName, topic, kind, fact);

                using var upd = conn.CreateCommand();
                upd.CommandText = "UPDATE Lessons SET Content = $c WHERE Id = $id";
                upd.Parameters.AddWithValue("$c", newContent);
                upd.Parameters.AddWithValue("$id", id);
                upd.ExecuteNonQuery();
                break;
            }
        }
    }

    // ============ Расширенные достижения ============

    private static readonly (string Code, string Title, string Desc, string Icon)[] ExtraAchievements = new[]
    {
        ("first_lesson", "Первый урок", "Завершить первый урок.", "📖"),
        ("lessons_10", "Прилежный", "Завершить 10 уроков.", "📚"),
        ("lessons_50", "Усердный", "Завершить 50 уроков.", "📘"),
        ("tests_5", "Любитель тестов", "Пройти 5 тестов.", "📝"),
        ("tests_passed_5", "Пятёрка", "Пройти 5 тестов успешно.", "✅"),
        ("perfect_3", "Три отличника", "Получить 100% в 3 тестах.", "🌟"),
        ("courses_3", "Путешественник", "Записаться на 3 курса.", "🧳"),
        ("courses_5", "Коллекционер", "Записаться на 5 курсов.", "🗂"),
        ("subjects_all", "Эрудит", "Записаться хотя бы на один курс каждого предмета.", "🎓"),
        ("streak_3", "Серия 3 дня", "Учиться 3 дня подряд.", "🔥"),
        ("streak_30", "Марафонец", "Учиться 30 дней подряд.", "🏅"),
    };

    /// <summary>Идемпотентно добавить дополнительные достижения.</summary>
    private static void SeedAchievementsContent(SqliteConnection conn)
    {
        foreach (var a in ExtraAchievements)
        {
            using var cmd = conn.CreateCommand();
            cmd.CommandText = """
                INSERT INTO Achievements (Code, Title, Description, Icon)
                SELECT $c, $t, $d, $i
                WHERE NOT EXISTS (SELECT 1 FROM Achievements WHERE Code = $c)
                """;
            cmd.Parameters.AddWithValue("$c", a.Code);
            cmd.Parameters.AddWithValue("$t", a.Title);
            cmd.Parameters.AddWithValue("$d", a.Desc);
            cmd.Parameters.AddWithValue("$i", a.Icon);
            cmd.ExecuteNonQuery();
        }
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
