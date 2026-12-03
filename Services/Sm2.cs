namespace SkillUp.Services;

/// <summary>
/// SM-2 (SuperMemo 2) — классический алгоритм spaced repetition. Без AI/внешних сервисов.
///
/// quality 0..5:
///   0 — совсем забыл; 1 — неверно (что-то вспомнилось); 2 — неверно, но проще;
///   3 — верно с трудом; 4 — верно; 5 — верно легко.
/// Если quality >= 3 — прогресс; иначе карточка начинается заново.
/// </summary>
public static class Sm2
{
    public const double MinEase = 1.3;
    public const double InitialEase = 2.5;

    public record Result(int Repetitions, int IntervalDays, double EaseFactor, DateOnly DueAt, int Quality);

    public static Result Calculate(int repetitions, int intervalDays, double easeFactor, int quality, DateOnly today)
    {
        quality = Math.Clamp(quality, 0, 5);
        double ease = easeFactor <= 0 ? InitialEase : easeFactor;

        int newReps;
        int newInterval;

        if (quality >= 3)
        {
            newReps = repetitions + 1;
            if (newReps == 1) newInterval = 1;
            else if (newReps == 2) newInterval = 6;
            else newInterval = (int)Math.Round(intervalDays * ease);
            if (newInterval < 1) newInterval = 1;
        }
        else
        {
            newReps = 0;
            newInterval = 1;
        }

        // EF' = EF + (0.1 - (5 - q) * (0.08 + (5 - q) * 0.02)); EF >= 1.3
        double newEase = ease + (0.1 - (5 - quality) * (0.08 + (5 - quality) * 0.02));
        if (newEase < MinEase) newEase = MinEase;
        newEase = Math.Round(newEase, 4);

        var due = today.AddDays(newInterval);
        return new Result(newReps, newInterval, newEase, due, quality);
    }
}
