namespace SkillUp.Models;

public class TestResult
{
    public int Id { get; set; }
    public int UserId { get; set; }
    public int TestId { get; set; }
    public int Score { get; set; }
    public int MaxScore { get; set; }
    public double Percent { get; set; }
    public bool Passed { get; set; }
    public string AnswersJson { get; set; } = "{}";
    public DateTime TakenAt { get; set; } = DateTime.UtcNow;
}
