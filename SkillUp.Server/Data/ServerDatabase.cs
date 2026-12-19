using System.Globalization;
using Microsoft.Data.Sqlite;
using SkillUp.Server.Models;
using SkillUp.Server.Services;

namespace SkillUp.Server.Data;

/// <summary>
/// Центральная база пользователей SkillUp.
/// SQLite выбрана как встроенное хранилище без внешних зависимостей:
/// один сервер = одна общая база для всех подключённых компьютеров.
/// </summary>
public sealed class ServerDatabase
{
    private readonly string _dbPath;

    public string DbPath => _dbPath;

    private string ConnectionString => $"Data Source={_dbPath}";

    public ServerDatabase(string dbPath)
    {
        _dbPath = dbPath;
        var folder = Path.GetDirectoryName(dbPath);
        if (!string.IsNullOrWhiteSpace(folder))
            Directory.CreateDirectory(folder);
    }

    public SqliteConnection OpenConnection()
    {
        var connection = new SqliteConnection(ConnectionString);
        connection.Open();
        using var pragma = connection.CreateCommand();
        pragma.CommandText = "PRAGMA foreign_keys = ON; PRAGMA journal_mode = WAL;";
        pragma.ExecuteNonQuery();
        return connection;
    }

    public void Initialize()
    {
        using var conn = OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
        CREATE TABLE IF NOT EXISTS Users (
            Id           INTEGER PRIMARY KEY AUTOINCREMENT,
            Name         TEXT NOT NULL,
            Email        TEXT NOT NULL UNIQUE COLLATE NOCASE,
            PasswordHash TEXT NOT NULL,
            PasswordSalt TEXT NOT NULL,
            Role         INTEGER NOT NULL DEFAULT 0,
            Grade        INTEGER NULL,
            AvatarKey    TEXT NOT NULL DEFAULT '',
            CreatedAt    TEXT NOT NULL,
            UpdatedAt    TEXT NOT NULL
        );

        CREATE INDEX IF NOT EXISTS IX_Users_Email ON Users (Email COLLATE NOCASE);
        """;
        cmd.ExecuteNonQuery();
    }

    /// <summary>Создать демо-пользователя, если его ещё нет (удобно для проверки и скриншотов).</summary>
    public void EnsureDemoUser()
    {
        const string email = "demo@example.com";
        if (FindByEmail(email) is not null) return;

        var (hash, salt) = PasswordHasher.Hash("demo1234");
        Create("Демо Ученик", email, hash, salt, role: 0, grade: 9, avatarKey: "book");
    }

    public UserRecord? FindByEmail(string? email)
    {
        var normalized = NormalizeEmail(email);
        if (normalized.Length == 0) return null;

        using var conn = OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT * FROM Users WHERE Email = $email LIMIT 1";
        cmd.Parameters.AddWithValue("$email", normalized);
        using var reader = cmd.ExecuteReader();
        return reader.Read() ? Map(reader) : null;
    }

    public UserRecord? GetById(int id)
    {
        using var conn = OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT * FROM Users WHERE Id = $id LIMIT 1";
        cmd.Parameters.AddWithValue("$id", id);
        using var reader = cmd.ExecuteReader();
        return reader.Read() ? Map(reader) : null;
    }

    public bool EmailExists(string? email, int? exceptUserId = null)
    {
        var normalized = NormalizeEmail(email);
        if (normalized.Length == 0) return false;

        using var conn = OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = exceptUserId is null
            ? "SELECT COUNT(*) FROM Users WHERE Email = $email"
            : "SELECT COUNT(*) FROM Users WHERE Email = $email AND Id <> $id";
        cmd.Parameters.AddWithValue("$email", normalized);
        if (exceptUserId is not null)
            cmd.Parameters.AddWithValue("$id", exceptUserId.Value);
        return (long)cmd.ExecuteScalar()! > 0;
    }

    public UserRecord Create(
        string name,
        string email,
        string passwordHash,
        string passwordSalt,
        int role,
        int? grade,
        string avatarKey = "",
        DateTime? createdAt = null)
    {
        var now = DateTime.UtcNow;
        var created = (createdAt ?? now).ToUniversalTime();

        using var conn = OpenConnection();
        long id;
        using (var cmd = conn.CreateCommand())
        {
            cmd.CommandText = """
                INSERT INTO Users
                    (Name, Email, PasswordHash, PasswordSalt, Role, Grade, AvatarKey, CreatedAt, UpdatedAt)
                VALUES
                    ($name, $email, $hash, $salt, $role, $grade, $avatar, $created, $updated);
                SELECT last_insert_rowid();
                """;
            cmd.Parameters.AddWithValue("$name", name);
            cmd.Parameters.AddWithValue("$email", NormalizeEmail(email));
            cmd.Parameters.AddWithValue("$hash", passwordHash);
            cmd.Parameters.AddWithValue("$salt", passwordSalt);
            cmd.Parameters.AddWithValue("$role", role);
            cmd.Parameters.AddWithValue("$grade", (object?)grade ?? DBNull.Value);
            cmd.Parameters.AddWithValue("$avatar", avatarKey ?? string.Empty);
            cmd.Parameters.AddWithValue("$created", ToDbDate(created));
            cmd.Parameters.AddWithValue("$updated", ToDbDate(now));
            id = (long)cmd.ExecuteScalar()!;
        }

        return GetById((int)id)!;
    }

    public void UpdateProfile(int id, string name, int? grade)
    {
        using var conn = OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "UPDATE Users SET Name = $name, Grade = $grade, UpdatedAt = $updated WHERE Id = $id";
        cmd.Parameters.AddWithValue("$name", name);
        cmd.Parameters.AddWithValue("$grade", (object?)grade ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$updated", ToDbDate(DateTime.UtcNow));
        cmd.Parameters.AddWithValue("$id", id);
        cmd.ExecuteNonQuery();
    }

    public void UpdateAvatar(int id, string avatarKey)
    {
        using var conn = OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "UPDATE Users SET AvatarKey = $avatar, UpdatedAt = $updated WHERE Id = $id";
        cmd.Parameters.AddWithValue("$avatar", avatarKey ?? string.Empty);
        cmd.Parameters.AddWithValue("$updated", ToDbDate(DateTime.UtcNow));
        cmd.Parameters.AddWithValue("$id", id);
        cmd.ExecuteNonQuery();
    }

    public void UpdateEmail(int id, string email)
    {
        using var conn = OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "UPDATE Users SET Email = $email, UpdatedAt = $updated WHERE Id = $id";
        cmd.Parameters.AddWithValue("$email", NormalizeEmail(email));
        cmd.Parameters.AddWithValue("$updated", ToDbDate(DateTime.UtcNow));
        cmd.Parameters.AddWithValue("$id", id);
        cmd.ExecuteNonQuery();
    }

    public void UpdatePassword(int id, string passwordHash, string passwordSalt)
    {
        using var conn = OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            UPDATE Users
               SET PasswordHash = $hash, PasswordSalt = $salt, UpdatedAt = $updated
             WHERE Id = $id
            """;
        cmd.Parameters.AddWithValue("$hash", passwordHash);
        cmd.Parameters.AddWithValue("$salt", passwordSalt);
        cmd.Parameters.AddWithValue("$updated", ToDbDate(DateTime.UtcNow));
        cmd.Parameters.AddWithValue("$id", id);
        cmd.ExecuteNonQuery();
    }

    public IReadOnlyList<UserRecord> ListUsers()
    {
        using var conn = OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT * FROM Users ORDER BY Id";
        using var reader = cmd.ExecuteReader();

        var list = new List<UserRecord>();
        while (reader.Read())
            list.Add(Map(reader));
        return list;
    }

    public int CountUsers()
    {
        using var conn = OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT COUNT(*) FROM Users";
        return Convert.ToInt32(cmd.ExecuteScalar(), CultureInfo.InvariantCulture);
    }

    /// <summary>Сводка по пользователям для /api/status и /api/admin/stats.</summary>
    public ServerUserStats GetUserStats()
    {
        using var conn = OpenConnection();
        int total = 0, teachers = 0, students = 0, recent = 0;

        using (var cmd = conn.CreateCommand())
        {
            cmd.CommandText = """
                SELECT COUNT(*),
                       COALESCE(SUM(CASE WHEN Role = 1 THEN 1 ELSE 0 END), 0),
                       COALESCE(SUM(CASE WHEN Role = 0 THEN 1 ELSE 0 END), 0)
                FROM Users
                """;
            using var r = cmd.ExecuteReader();
            if (r.Read())
            {
                total = r.GetInt32(0);
                teachers = r.GetInt32(1);
                students = r.GetInt32(2);
            }
        }

        using (var cmd = conn.CreateCommand())
        {
            cmd.CommandText = "SELECT COUNT(*) FROM Users WHERE CreatedAt >= $cutoff";
            cmd.Parameters.AddWithValue("$cutoff", ToDbDate(DateTime.UtcNow.AddDays(-7)));
            recent = Convert.ToInt32(cmd.ExecuteScalar(), CultureInfo.InvariantCulture);
        }

        return new ServerUserStats(total, students, teachers, recent);
    }

    /// <summary>Размер файла базы в байтах (по страницам SQLite, включая журнал WAL).</summary>
    public long GetDatabaseSizeBytes()
    {
        try
        {
            using var conn = OpenConnection();
            long pages = 0, pageSize = 0;
            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = "PRAGMA page_count;";
                pages = Convert.ToInt64(cmd.ExecuteScalar(), CultureInfo.InvariantCulture);
            }
            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = "PRAGMA page_size;";
                pageSize = Convert.ToInt64(cmd.ExecuteScalar(), CultureInfo.InvariantCulture);
            }
            return Math.Max(0, pages * pageSize);
        }
        catch
        {
            try
            {
                return File.Exists(_dbPath) ? new FileInfo(_dbPath).Length : 0;
            }
            catch
            {
                return 0;
            }
        }
    }

    /// <summary>Согласованная резервная копия базы (через SQLite Backup API) в виде байтов.</summary>
    public byte[] CreateBackup()
    {
        var temp = Path.Combine(Path.GetTempPath(), $"skillup-backup-{Guid.NewGuid():N}.db");
        try
        {
            using (var source = OpenConnection())
            using (var destination = new SqliteConnection($"Data Source={temp};Pooling=False"))
            {
                destination.Open();
                source.BackupDatabase(destination);
            }

            return File.ReadAllBytes(temp);
        }
        finally
        {
            try { if (File.Exists(temp)) File.Delete(temp); } catch { /* временный файл */ }
        }
    }

    public bool Delete(int id)
    {
        using var conn = OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "DELETE FROM Users WHERE Id = $id";
        cmd.Parameters.AddWithValue("$id", id);
        return cmd.ExecuteNonQuery() > 0;
    }

    /// <summary>
    /// Импорт локальных пользователей с уже готовыми PBKDF2-хешами.
    /// Если email уже есть на сервере — запись пропускается (сервер главнее).
    /// </summary>
    public ImportResult Import(IEnumerable<ImportUserRequest> users)
    {
        var imported = 0;
        var skipped = 0;
        var total = 0;

        foreach (var item in users)
        {
            total++;

            var name = (item.Name ?? string.Empty).Trim();
            var email = NormalizeEmail(item.Email);
            var hash = (item.PasswordHash ?? string.Empty).Trim();
            var salt = (item.PasswordSalt ?? string.Empty).Trim();

            if (name.Length == 0 || email.Length == 0 || !IsValidHash(hash) || !IsValidSalt(salt))
            {
                skipped++;
                continue;
            }

            if (EmailExists(email))
            {
                skipped++;
                continue;
            }

            var createdAt = DateTime.TryParse(
                item.CreatedAt,
                CultureInfo.InvariantCulture,
                DateTimeStyles.RoundtripKind,
                out var parsed)
                ? parsed
                : DateTime.UtcNow;

            var grade = item.Grade is >= 1 and <= 11 ? item.Grade : null;
            var role = item.Role is 0 or 1 ? item.Role : 0;
            var avatar = (item.AvatarKey ?? string.Empty).Trim();
            if (avatar.Length > 40) avatar = avatar[..40];

            Create(name, email, hash, salt, role, grade, avatar, createdAt);
            imported++;
        }

        return new ImportResult(imported, skipped, total);
    }

    private static bool IsValidHash(string value)
    {
        if (value.Length == 0 || value.Length > 256) return false;
        return Convert.TryFromBase64String(value, new byte[256], out var written) && written == 32;
    }

    private static bool IsValidSalt(string value)
    {
        if (value.Length == 0 || value.Length > 128) return false;
        return Convert.TryFromBase64String(value, new byte[128], out var written) && written == 16;
    }

    private static UserRecord Map(SqliteDataReader reader) => new()
    {
        Id = reader.GetInt32(reader.GetOrdinal("Id")),
        Name = reader.GetString(reader.GetOrdinal("Name")),
        Email = reader.GetString(reader.GetOrdinal("Email")),
        PasswordHash = reader.GetString(reader.GetOrdinal("PasswordHash")),
        PasswordSalt = reader.GetString(reader.GetOrdinal("PasswordSalt")),
        Role = reader.GetInt32(reader.GetOrdinal("Role")),
        Grade = reader.IsDBNull(reader.GetOrdinal("Grade")) ? null : reader.GetInt32(reader.GetOrdinal("Grade")),
        AvatarKey = reader.IsDBNull(reader.GetOrdinal("AvatarKey")) ? string.Empty : reader.GetString(reader.GetOrdinal("AvatarKey")),
        CreatedAt = ParseDbDate(reader.GetString(reader.GetOrdinal("CreatedAt"))),
        UpdatedAt = ParseDbDate(reader.GetString(reader.GetOrdinal("UpdatedAt"))),
    };

    public static string NormalizeEmail(string? email) => (email ?? string.Empty).Trim().ToLowerInvariant();

    private static string ToDbDate(DateTime value)
        => value.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture);

    private static DateTime ParseDbDate(string value)
        => DateTime.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var parsed)
            ? parsed.ToUniversalTime()
            : DateTime.UtcNow;
}

/// <summary>Краткая статистика пользователей центрального сервера.</summary>
public sealed record ServerUserStats(int Total, int Students, int Teachers, int NewLast7Days);
