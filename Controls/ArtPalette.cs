using Avalonia;
using Avalonia.Media;

namespace SkillUp.Controls;

/// <summary>
/// Готовые градиентные палитры для «обложек» карточек и плиток по предмету.
/// Основная (фирменная) палитра следует за выбранным акцентом, остальные — цвета предметов.
/// </summary>
public static class ArtPalette
{
    private static LinearGradientBrush Gradient(string from, string to) => new()
    {
        StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
        EndPoint = new RelativePoint(1, 1, RelativeUnit.Relative),
        GradientStops =
        {
            new GradientStop(Color.Parse(from), 0),
            new GradientStop(Color.Parse(to), 1),
        },
    };

    // Фирменный градиент: обновляется из SettingsService при смене акцента.
    private static readonly LinearGradientBrush Indigo = Gradient("#6366F1", "#A855F7");

    /// <summary>Обновить фирменный градиент под текущий акцент.</summary>
    public static void SetAccent(Color from, Color to)
    {
        if (Indigo.GradientStops.Count >= 2)
        {
            Indigo.GradientStops[0].Color = from;
            Indigo.GradientStops[1].Color = to;
        }
        else
        {
            Indigo.GradientStops = new GradientStops
            {
                new GradientStop(from, 0),
                new GradientStop(to, 1),
            };
        }
    }
    private static readonly LinearGradientBrush Sky = Gradient("#0EA5E9", "#22D3EE");
    private static readonly LinearGradientBrush Mint = Gradient("#10B981", "#34D399");
    private static readonly LinearGradientBrush Amber = Gradient("#F59E0B", "#F97316");
    private static readonly LinearGradientBrush Rose = Gradient("#F43F5E", "#EC4899");
    private static readonly LinearGradientBrush Violet = Gradient("#8B5CF6", "#D946EF");
    private static readonly LinearGradientBrush Teal = Gradient("#14B8A6", "#06B6D4");
    private static readonly LinearGradientBrush Slate = Gradient("#64748B", "#94A3B8");

    /// <summary>Градиент-обложка по названию предмета.</summary>
    public static LinearGradientBrush ForSubject(string? name)
    {
        var n = (name ?? string.Empty).ToLowerInvariant();
        if (n.Contains("матем")) return Indigo;
        if (n.Contains("физик")) return Sky;
        if (n.Contains("хими")) return Mint;
        if (n.Contains("англ") || n.Contains("english")) return Amber;
        if (n.Contains("биол")) return Teal;
        if (n.Contains("истор")) return Rose;
        if (n.Contains("геогр")) return Sky;
        if (n.Contains("рус")) return Violet;
        return Slate;
    }

    /// <summary>Градиент-награда по эмодзи достижения.</summary>
    public static LinearGradientBrush ForAchievement(string? glyph)
    {
        var g = glyph ?? string.Empty;
        if (g.Contains("🎓")) return Indigo;
        if (g.Contains("🏆") || g.Contains("🏅") || g.Contains("🥇")) return Amber;
        if (g.Contains("🚀")) return Violet;
        if (g.Contains("📖") || g.Contains("📚") || g.Contains("📘")) return Sky;
        if (g.Contains("📝")) return Teal;
        if (g.Contains("✅")) return Mint;
        if (g.Contains("🌟") || g.Contains("⭐") || g.Contains("★")) return Rose;
        if (g.Contains("🔥")) return Amber;
        if (g.Contains("🧳") || g.Contains("🗂") || g.Contains("📁")) return Slate;
        if (g.Contains("🎯")) return Rose;
        return Indigo;
    }
}
