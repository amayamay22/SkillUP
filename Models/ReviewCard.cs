namespace SkillUp.Models;

/// <summary>Карточка для spaced repetition (SM-2). Аддитивная таблица ReviewCards.</summary>
public class ReviewCard
{
    public int Id { get; set; }
    public int UserId { get; set; }
    public string Kind { get; set; } = "Question";   // Question | Lesson | Custom
    public int? SourceId { get; set; }
    public string Front { get; set; } = string.Empty;
    public string Back { get; set; } = string.Empty;
    public double EaseFactor { get; set; } = 2.5;
    public int IntervalDays { get; set; }
    public int Repetitions { get; set; }
    public DateOnly DueAt { get; set; } = DateOnly.FromDateTime(DateTime.Today);
    public DateTime? LastReviewedAt { get; set; }
    public int? LastQuality { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
