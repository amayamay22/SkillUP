namespace SkillUp.Server.Models;

/// <summary>
/// Пользователь в центральной базе сервера.
/// Пароль хранится только как PBKDF2-хеш + соль.
/// </summary>
public sealed class UserRecord
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string PasswordHash { get; set; } = string.Empty;
    public string PasswordSalt { get; set; } = string.Empty;
    public int Role { get; set; }
    public int? Grade { get; set; }
    public string AvatarKey { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
}
