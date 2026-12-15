namespace SkillUp.Models;

public class User
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string PasswordHash { get; set; } = string.Empty;
    public string PasswordSalt { get; set; } = string.Empty;
    public UserRole Role { get; set; } = UserRole.Student;
    public int? Grade { get; set; }            // школьный класс (1..11)
    public string AvatarKey { get; set; } = string.Empty; // ключ пресета аватара ("" = инициалы)
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
