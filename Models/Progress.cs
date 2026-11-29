namespace SkillUp.Models;

public class Progress
{
    public int Id { get; set; }
    public int UserId { get; set; }
    public int LessonId { get; set; }
    public bool Completed { get; set; }
    public DateTime? CompletedAt { get; set; }
}
