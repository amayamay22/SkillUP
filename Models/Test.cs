namespace SkillUp.Models;

public class Test
{
    public int Id { get; set; }
    public int CourseId { get; set; }
    public int? LessonId { get; set; }
    public string Title { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public int TimeLimitMinutes { get; set; } = 0; // 0 = без лимита
    public int PassingScore { get; set; } = 60;    // % для прохождения
}
