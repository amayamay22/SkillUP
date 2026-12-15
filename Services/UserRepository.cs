using Microsoft.Data.Sqlite;
using SkillUp.Models;

namespace SkillUp.Services;

/// <summary>
/// Доступ к таблице Users (SQLite).
/// </summary>
public sealed class UserRepository
{
    private readonly DatabaseService _db;

    public UserRepository(DatabaseService db) => _db = db;

    public bool EmailExists(string email)
    {
        using var conn = _db.OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT COUNT(*) FROM Users WHERE Email = $e";
        cmd.Parameters.AddWithValue("$e", NormalizeEmail(email));
        return (long)cmd.ExecuteScalar()! > 0;
    }

    public User? FindByEmail(string email)
    {
        using var conn = _db.OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT * FROM Users WHERE Email = $e LIMIT 1";
        cmd.Parameters.AddWithValue("$e", NormalizeEmail(email));
        using var reader = cmd.ExecuteReader();
        return reader.Read() ? Map(reader) : null;
    }

    public User? GetById(int id)
    {
        using var conn = _db.OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT * FROM Users WHERE Id = $id LIMIT 1";
        cmd.Parameters.AddWithValue("$id", id);
        using var reader = cmd.ExecuteReader();
        return reader.Read() ? Map(reader) : null;
    }

    public User Create(string name, string email, string passwordHash, string passwordSalt, UserRole role, int? grade)
    {
        using var conn = _db.OpenConnection();
        long id;
        using (var cmd = conn.CreateCommand())
        {
            cmd.CommandText = """
                INSERT INTO Users (Name, Email, PasswordHash, PasswordSalt, Role, Grade, CreatedAt)
                VALUES ($n, $e, $h, $s, $r, $g, datetime('now'));
                SELECT last_insert_rowid();
                """;
            cmd.Parameters.AddWithValue("$n", name);
            cmd.Parameters.AddWithValue("$e", NormalizeEmail(email));
            cmd.Parameters.AddWithValue("$h", passwordHash);
            cmd.Parameters.AddWithValue("$s", passwordSalt);
            cmd.Parameters.AddWithValue("$r", (int)role);
            cmd.Parameters.AddWithValue("$g", (object?)grade ?? DBNull.Value);
            id = (long)cmd.ExecuteScalar()!;
        }

        return GetById((int)id)!;
    }

    /// <summary>Проверить, что email занят ДРУГИМ пользователем.</summary>
    public bool EmailExistsForOther(string email, int id)
    {
        using var conn = _db.OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT COUNT(*) FROM Users WHERE Email = $e AND Id <> $id";
        cmd.Parameters.AddWithValue("$e", NormalizeEmail(email));
        cmd.Parameters.AddWithValue("$id", id);
        return (long)cmd.ExecuteScalar()! > 0;
    }

    /// <summary>Обновить email. Схему не меняет.</summary>
    public void UpdateEmail(int id, string email)
    {
        using var conn = _db.OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "UPDATE Users SET Email = $e WHERE Id = $id";
        cmd.Parameters.AddWithValue("$e", NormalizeEmail(email));
        cmd.Parameters.AddWithValue("$id", id);
        cmd.ExecuteNonQuery();
    }

    /// <summary>Обновить хеш+соль пароля. Схему не меняет.</summary>
    public void UpdatePassword(int id, string passwordHash, string passwordSalt)
    {
        using var conn = _db.OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "UPDATE Users SET PasswordHash = $h, PasswordSalt = $s WHERE Id = $id";
        cmd.Parameters.AddWithValue("$h", passwordHash);
        cmd.Parameters.AddWithValue("$s", passwordSalt);
        cmd.Parameters.AddWithValue("$id", id);
        cmd.ExecuteNonQuery();
    }

    /// <summary>Обновить редактируемые поля профиля (имя + класс). Схему не меняет.</summary>
    public void UpdateProfile(int id, string name, int? grade)
    {
        using var conn = _db.OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "UPDATE Users SET Name = $n, Grade = $g WHERE Id = $id";
        cmd.Parameters.AddWithValue("$n", name);
        cmd.Parameters.AddWithValue("$g", (object?)grade ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$id", id);
        cmd.ExecuteNonQuery();
    }

    /// <summary>Обновить ключ аватара пользователя. Схему не меняет.</summary>
    public void UpdateAvatar(int id, string avatarKey)
    {
        using var conn = _db.OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "UPDATE Users SET AvatarKey = $a WHERE Id = $id";
        cmd.Parameters.AddWithValue("$a", avatarKey ?? string.Empty);
        cmd.Parameters.AddWithValue("$id", id);
        cmd.ExecuteNonQuery();
    }

    private static User Map(SqliteDataReader r) => new()
    {
        Id = r.GetInt32(r.GetOrdinal("Id")),
        Name = r.GetString(r.GetOrdinal("Name")),
        Email = r.GetString(r.GetOrdinal("Email")),
        PasswordHash = r.GetString(r.GetOrdinal("PasswordHash")),
        PasswordSalt = r.GetString(r.GetOrdinal("PasswordSalt")),
        Role = (UserRole)r.GetInt32(r.GetOrdinal("Role")),
        Grade = r.IsDBNull(r.GetOrdinal("Grade")) ? null : r.GetInt32(r.GetOrdinal("Grade")),
        AvatarKey = ReadAvatarKey(r),
        CreatedAt = DateTime.Parse(r.GetString(r.GetOrdinal("CreatedAt"))),
    };

    private static string ReadAvatarKey(SqliteDataReader r)
    {
        try
        {
            var ordinal = r.GetOrdinal("AvatarKey");
            return r.IsDBNull(ordinal) ? string.Empty : r.GetString(ordinal);
        }
        catch (IndexOutOfRangeException)
        {
            return string.Empty;
        }
    }

    private static string NormalizeEmail(string email) => email.Trim().ToLowerInvariant();
}
