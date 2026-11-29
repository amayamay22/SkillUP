namespace SkillUp.Models;

public class Course
{
    public int Id { get; set; }
    public int SubjectId { get; set; }
    public string Title { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public int Grade { get; set; } = 8;        // школьный класс
    public string Topic { get; set; } = string.Empty;
    public int? TeacherId { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
