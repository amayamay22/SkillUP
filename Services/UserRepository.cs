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

    private static User Map(SqliteDataReader r) => new()
    {
        Id = r.GetInt32(r.GetOrdinal("Id")),
        Name = r.GetString(r.GetOrdinal("Name")),
        Email = r.GetString(r.GetOrdinal("Email")),
        PasswordHash = r.GetString(r.GetOrdinal("PasswordHash")),
        PasswordSalt = r.GetString(r.GetOrdinal("PasswordSalt")),
        Role = (UserRole)r.GetInt32(r.GetOrdinal("Role")),
        Grade = r.IsDBNull(r.GetOrdinal("Grade")) ? null : r.GetInt32(r.GetOrdinal("Grade")),
        CreatedAt = DateTime.Parse(r.GetString(r.GetOrdinal("CreatedAt"))),
    };

    private static string NormalizeEmail(string email) => email.Trim().ToLowerInvariant();
}
