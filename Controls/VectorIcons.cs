using System;
using System.Collections.Generic;
using Avalonia;
using Avalonia.Media;

namespace SkillUp.Controls;

/// <summary>
/// Набор векторных иконок и иллюстраций SKILLUP.
/// Все иконки рисуются в координатной сетке 24×24 и предназначены для отрисовки
/// контуром (Stroke) через <see cref="Avalonia.Controls.Shapes.Path"/>.
/// </summary>
public static class VectorIcons
{
    private static Geometry Circle(double cx, double cy, double r)
        => new EllipseGeometry(new Rect(cx - r, cy - r, r * 2, r * 2));

    private static Geometry RoundRect(double x, double y, double w, double h, double r)
        => new RectangleGeometry(new Rect(x, y, w, h), r, r);

    private static Geometry Poly(bool closed, params (double X, double Y)[] pts)
    {
        var g = new StreamGeometry();
        using (var ctx = g.Open())
        {
            ctx.BeginFigure(new Point(pts[0].X, pts[0].Y), closed);
            for (int i = 1; i < pts.Length; i++)
                ctx.LineTo(new Point(pts[i].X, pts[i].Y));
            ctx.EndFigure(closed);
        }
        return g;
    }

    private static Geometry Group(params Geometry[] items)
    {
        var g = new GeometryGroup { FillRule = FillRule.NonZero };
        foreach (var it in items) g.Children.Add(it);
        return g;
    }

    private static Geometry Rotated(Geometry g, double deg, double cx = 12, double cy = 12)
    {
        g.Transform = new RotateTransform(deg, cx, cy);
        return g;
    }

    private static Point Pt(double cx, double cy, double r, double deg)
    {
        var a = deg * Math.PI / 180.0;
        return new Point(cx + r * Math.Cos(a), cy + r * Math.Sin(a));
    }

    private static Geometry Arc(double cx, double cy, double r, double startDeg, double sweepDeg)
    {
        var start = Pt(cx, cy, r, startDeg);
        var end = Pt(cx, cy, r, startDeg + sweepDeg);
        var g = new StreamGeometry();
        using (var ctx = g.Open())
        {
            ctx.BeginFigure(start, false);
            ctx.ArcTo(end, new Size(r, r), 0, Math.Abs(sweepDeg) > 180,
                sweepDeg >= 0 ? SweepDirection.Clockwise : SweepDirection.CounterClockwise);
            ctx.EndFigure(false);
        }
        return g;
    }

    // ---------------- Navigation ----------------
    public static Geometry Home => Group(
        Poly(false, (3, 11), (12, 3.5), (21, 11)),
        Poly(false, (5.5, 9.5), (5.5, 20.5), (18.5, 20.5), (18.5, 9.5)),
        RoundRect(10, 14, 4, 6.5, 1));

    public static Geometry Catalog => Group(
        RoundRect(3.5, 3.5, 7, 7, 2),
        RoundRect(13.5, 3.5, 7, 7, 2),
        RoundRect(3.5, 13.5, 7, 7, 2),
        RoundRect(13.5, 13.5, 7, 7, 2));

    public static Geometry Subjects => Group(
        Poly(true, (12, 3), (21, 8), (12, 13), (3, 8)),
        Poly(false, (3, 12), (12, 17), (21, 12)),
        Poly(false, (3, 16), (12, 21), (21, 16)));

    public static Geometry Learning => Group(
        Circle(12, 12, 9),
        Poly(true, (10.2, 8), (16.5, 12), (10.2, 16)));

    public static Geometry Tests => Group(
        RoundRect(5, 4, 14, 17, 3),
        RoundRect(9, 2.5, 6, 4, 1.5),
        Poly(false, (8.5, 12.5), (11, 15), (16, 9.5)));

    public static Geometry Results => Group(
        Poly(false, (3.5, 20.5), (20.5, 20.5)),
        Poly(false, (6.5, 20.5), (6.5, 12)),
        Poly(false, (12, 20.5), (12, 6.5)),
        Poly(false, (17.5, 20.5), (17.5, 14.5)));

    public static Geometry Achievements => Poly(true,
        (12, 3), (14.6, 8.4), (20.5, 9.3), (16.2, 13.4),
        (17.3, 19.3), (12, 16.5), (6.7, 19.3), (7.8, 13.4),
        (3.5, 9.3), (9.4, 8.4));

    public static Geometry Profile => Group(
        Circle(12, 8, 4),
        Poly(false, (4.5, 20.5), (4.5, 19), (7, 16.5), (17, 16.5), (19.5, 19), (19.5, 20.5)));

    public static Geometry Review => Group(
        Arc(12, 12, 8, -40, 300),
        Poly(false, (14.6, 1.7), (16.6, 5.4), (12.6, 6.4)));

    public static Geometry Settings => Group(
        Poly(false, (3.5, 7), (20.5, 7)),
        Poly(false, (3.5, 12), (20.5, 12)),
        Poly(false, (3.5, 17), (20.5, 17)),
        Circle(9, 7, 2.2),
        Circle(15, 12, 2.2),
        Circle(8, 17, 2.2));

    public static Geometry Teacher => Group(
        RoundRect(3, 4, 18, 12, 2),
        Poly(false, (7.5, 20.5), (10, 16)),
        Poly(false, (16.5, 20.5), (14, 16)),
        Poly(false, (7, 20.5), (17, 20.5)));

    // ---------------- Statistics ----------------
    public static Geometry StatCourses => Group(
        Poly(false, (4, 6), (4, 20), (18, 20)),
        RoundRect(7, 3.5, 13, 12, 2),
        Poly(false, (10, 8), (17, 8)),
        Poly(false, (10, 11.5), (15, 11.5)));

    public static Geometry StatProgress => Group(
        Poly(false, (3.5, 17), (9, 11.5), (13, 15.5), (20.5, 8)),
        Poly(false, (15.5, 8), (20.5, 8), (20.5, 13)));

    public static Geometry StatTests => Tests;

    public static Geometry StatAchievements => Achievements;

    // ---------------- Subjects ----------------
    public static Geometry Mathematics => Group(
        Poly(true, (12, 3.5), (2.8, 20.5), (21.2, 20.5)),
        Circle(12, 14.5, 2.6));

    public static Geometry Physics => Group(
        Circle(12, 12, 2),
        Rotated(new EllipseGeometry(new Rect(2, 8, 20, 8)), 0),
        Rotated(new EllipseGeometry(new Rect(2, 8, 20, 8)), 60),
        Rotated(new EllipseGeometry(new Rect(2, 8, 20, 8)), 120));

    public static Geometry Chemistry => Group(
        Poly(false, (9.5, 3), (9.5, 9), (4.5, 20), (19.5, 20), (14.5, 9), (14.5, 3)),
        Poly(false, (8.5, 3), (15.5, 3)),
        Circle(10.5, 15, 1.1),
        Circle(14, 17.2, 0.9));

    public static Geometry English => Group(
        RoundRect(3, 4.5, 18, 12, 4),
        Poly(false, (8.5, 16.5), (8.5, 21), (13.5, 16.5)),
        Circle(8.5, 10.5, 0.9),
        Circle(12, 10.5, 0.9),
        Circle(15.5, 10.5, 0.9));

    public static Geometry Biology => Group(
        Circle(12, 12, 9),
        Circle(12, 12, 3),
        Circle(7, 9.5, 0.9),
        Circle(16.5, 8.5, 0.9),
        Circle(8.2, 16, 0.9),
        Circle(16, 16.5, 0.9));

    public static Geometry History => Group(
        RoundRect(3, 4.5, 18, 2, 1),
        RoundRect(3, 18.5, 18, 2, 1),
        RoundRect(5.5, 7.5, 2.6, 10, 1),
        RoundRect(10.7, 7.5, 2.6, 10, 1),
        RoundRect(15.9, 7.5, 2.6, 10, 1));

    public static Geometry Geography => Group(
        Circle(12, 12, 9),
        Rotated(new EllipseGeometry(new Rect(8.5, 3, 7, 18)), 0),
        Poly(false, (3.2, 12), (20.8, 12)));

    public static Geometry Russian => Group(
        Poly(true, (12, 6.5), (4, 5), (4, 18), (12, 19.5)),
        Poly(true, (12, 6.5), (20, 5), (20, 18), (12, 19.5)),
        Poly(false, (12, 6.5), (12, 19.5)),
        Poly(false, (6.5, 9), (9.5, 9.8)),
        Poly(false, (14.5, 9.8), (17.5, 9)),
        Poly(false, (6.5, 12.5), (9.5, 13.3)),
        Poly(false, (14.5, 13.3), (17.5, 12.5)));

    public static Geometry DefaultSubject => Subjects;

    // ---------------- Achievements ----------------
    public static Geometry GradCap => Group(
        Poly(true, (12, 4.5), (22, 9.5), (12, 14.5), (2, 9.5)),
        Poly(false, (6, 11.8), (6, 17.5), (12, 20.5), (18, 17.5), (18, 11.8)),
        Poly(false, (21.2, 10), (21.2, 16)));

    public static Geometry Trophy => Group(
        Poly(false, (7, 3.5), (17, 3.5), (16, 9.5)),
        Poly(false, (8, 9.5), (12, 13.5), (16, 9.5)),
        Poly(false, (12, 13.5), (12, 18)),
        Poly(false, (8, 20.5), (16, 20.5)),
        Poly(false, (9.5, 18), (14.5, 18), (15, 20.5), (9, 20.5), (9.5, 18)),
        Arc(6.8, 6.5, 3, -90, -170),
        Arc(17.2, 6.5, 3, -90, 170));

    public static Geometry Rocket => Group(
        Poly(true, (12, 2.5), (16.5, 9), (16.5, 15.5), (7.5, 15.5), (7.5, 9)),
        Circle(12, 9, 1.8),
        Poly(false, (7.5, 11), (4, 15.5), (7.5, 15.5)),
        Poly(false, (16.5, 11), (20, 15.5), (16.5, 15.5)),
        Poly(false, (9.8, 16), (9.8, 20), (12, 21.5), (14.2, 20), (14.2, 16)));

    public static Geometry BookOpen => Group(
        Poly(true, (12, 6.2), (3.5, 4), (3.5, 18.5), (12, 20.5)),
        Poly(true, (12, 6.2), (20.5, 4), (20.5, 18.5), (12, 20.5)),
        Poly(false, (12, 6.2), (12, 20.5)));

    public static Geometry Notebook => Group(
        RoundRect(5, 3.5, 14.5, 17, 2.5),
        Poly(false, (8.5, 8), (16, 8)),
        Poly(false, (8.5, 11.5), (16, 11.5)),
        Poly(false, (8.5, 15), (13, 15)),
        Poly(false, (2.5, 7), (2.5, 10)),
        Poly(false, (2.5, 13), (2.5, 16)));

    public static Geometry CheckCircle => Group(
        Circle(12, 12, 9),
        Poly(false, (7.8, 12.3), (10.8, 15.3), (16.4, 8.8)));

    public static Geometry StarBurst => Group(
        Achievements,
        Circle(12, 12, 1.6));

    public static Geometry Medal => Group(
        Circle(12, 14.5, 6.5),
        Circle(12, 14.5, 3.4),
        Poly(false, (7.5, 2.5), (10.5, 8.5), (13.5, 8.5), (16.5, 2.5)));

    public static Geometry Flame => Group(
        Poly(false, (12, 2.5), (16.5, 9), (17.5, 14), (15, 19.5), (9, 19.5), (6.5, 14), (8, 9)),
        Poly(false, (12, 11), (14, 14.5), (13, 17.5), (11, 17.5), (10, 14.5), (12, 11)));

    public static Geometry Briefcase => Group(
        RoundRect(3, 7.5, 18, 12.5, 2.5),
        Poly(false, (9, 7.5), (9, 5), (15, 5), (15, 7.5)),
        Poly(false, (3, 13), (21, 13)));

    public static Geometry Folder => Group(
        Poly(true, (3, 6.5), (9.5, 6.5), (11.5, 8.5), (21, 8.5), (21, 19), (3, 19)));

    public static Geometry Target => Group(
        Circle(12, 12, 9),
        Circle(12, 12, 5),
        Circle(12, 12, 1.4));

    // ---------------- Misc ----------------
    public static Geometry Search => Group(
        Circle(10.5, 10.5, 6.5),
        Poly(false, (15.2, 15.2), (21, 21)));

    public static Geometry Refresh => Review;

    public static Geometry Check => Poly(false, (4, 12.5), (9.5, 18), (20, 6.5));

    public static Geometry ArrowRight => Group(
        Poly(false, (4, 12), (20, 12)),
        Poly(false, (14, 6), (20, 12), (14, 18)));

    public static Geometry ArrowLeft => Group(
        Poly(false, (20, 12), (4, 12)),
        Poly(false, (10, 6), (4, 12), (10, 18)));

    public static Geometry Star => Achievements;

    public static Geometry Sparkle => Group(
        Poly(false, (12, 3), (12, 8)),
        Poly(false, (12, 16), (12, 21)),
        Poly(false, (3, 12), (8, 12)),
        Poly(false, (16, 12), (21, 12)),
        Poly(false, (6, 6), (9, 9)),
        Poly(false, (15, 15), (18, 18)),
        Poly(false, (18, 6), (15, 9)),
        Poly(false, (9, 15), (6, 18)));

    /// <summary>Иконка «солнце» — переключение на светлую тему.</summary>
    public static Geometry Sun => Group(
        Circle(12, 12, 4.2),
        Poly(false, (12, 2.5), (12, 5)),
        Poly(false, (12, 19), (12, 21.5)),
        Poly(false, (2.5, 12), (5, 12)),
        Poly(false, (19, 12), (21.5, 12)),
        Poly(false, (5.2, 5.2), (7, 7)),
        Poly(false, (17, 17), (18.8, 18.8)),
        Poly(false, (18.8, 5.2), (17, 7)),
        Poly(false, (7, 17), (5.2, 18.8)));

    /// <summary>Иконка «луна» — переключение на тёмную тему.</summary>
    public static Geometry Moon => Poly(false,
        (20.5, 14.2), (18.2, 16.5), (15.2, 17.3), (12.2, 16.6), (9.6, 14.6),
        (8, 11.7), (7.8, 8.7), (9.2, 5.8), (11.5, 3.8), (10, 3.2), (6.5, 4),
        (4, 6.8), (3, 10.5), (3.8, 14.2), (6.2, 17.3), (9.8, 19.2), (13.7, 19.3),
        (17.2, 18), (20.5, 14.2));

    public static Geometry Bolt => Poly(true, (13, 2), (4.5, 13.5), (11, 13.5), (10, 22), (19.5, 10.5), (13, 10.5));

    public static Geometry Clock => Group(Circle(12, 12, 9), Poly(false, (12, 7), (12, 12), (16, 14)));

    public static Geometry Camera => Group(
        RoundRect(3, 6.5, 18, 13.5, 3),
        Poly(false, (8, 6.5), (9.5, 4), (14.5, 4), (16, 6.5)),
        Circle(12, 13.2, 3.6));

    /// <summary>Сервер/облачная синхронизация.</summary>
    public static Geometry Server => Group(
        RoundRect(3, 4, 18, 6.2, 2),
        RoundRect(3, 13.8, 18, 6.2, 2),
        Circle(7, 7.1, 0.9),
        Circle(7, 16.9, 0.9),
        Poly(false, (11, 7.1), (17, 7.1)),
        Poly(false, (11, 16.9), (17, 16.9)));

    public static Geometry Shield => Group(
        Poly(true, (12, 2.8), (20, 6.3), (20, 12.3), (17.8, 17), (12, 21.2),
            (6.2, 17), (4, 12.3), (4, 6.3)),
        Poly(false, (8.6, 12), (11, 14.4), (15.6, 9.4)));

    public static Geometry Lock => Group(
        RoundRect(4.5, 10.5, 15, 10, 2.6),
        Arc(12, 10.5, 4.5, 180, 180),
        Circle(12, 15.5, 1.4));

    public static Geometry Eye => Group(
        new EllipseGeometry(new Rect(2, 6.5, 20, 11)),
        Circle(12, 12, 3));

    public static Geometry Book => StatCourses;

    public static Geometry Play => Poly(true, (8, 5.5), (19, 12), (8, 18.5));

    // ---------------- Lookups ----------------
    public static Geometry Nav(string key) => key switch
    {
        "home" => Home,
        "catalog" => Catalog,
        "subjects" => Subjects,
        "learning" => Learning,
        "tests" => Tests,
        "results" => Results,
        "achievements" => Achievements,
        "profile" => Profile,
        "review" => Review,
        "settings" => Settings,
        "teacher" => Teacher,
        _ => Home,
    };

    /// <summary>Иллюстрация предмета по его названию.</summary>
    public static Geometry Subject(string? name)
    {
        var n = (name ?? string.Empty).ToLowerInvariant();
        if (n.Contains("матем")) return Mathematics;
        if (n.Contains("физик")) return Physics;
        if (n.Contains("хими")) return Chemistry;
        if (n.Contains("англ") || n.Contains("english")) return English;
        if (n.Contains("биол")) return Biology;
        if (n.Contains("истор")) return History;
        if (n.Contains("геогр")) return Geography;
        if (n.Contains("рус")) return Russian;
        return DefaultSubject;
    }

    /// <summary>Иконка достижения по эмодзи из базы (совместимо со старыми seed-данными).</summary>
    public static Geometry Achievement(string? glyph)
    {
        var g = glyph ?? string.Empty;
        if (g.Contains("🎓") || g.Contains("🎉")) return GradCap;
        if (g.Contains("🏆") || g.Contains("🥇")) return Trophy;
        if (g.Contains("🚀")) return Rocket;
        if (g.Contains("📖")) return BookOpen;
        if (g.Contains("📚") || g.Contains("📘")) return Book;
        if (g.Contains("📝")) return Notebook;
        if (g.Contains("✅")) return CheckCircle;
        if (g.Contains("🌟") || g.Contains("⭐") || g.Contains("★")) return StarBurst;
        if (g.Contains("🧳")) return Briefcase;
        if (g.Contains("🗂") || g.Contains("📁")) return Folder;
        if (g.Contains("🔥")) return Flame;
        if (g.Contains("🏅")) return Medal;
        if (g.Contains("🎯")) return Target;
        return Achievements;
    }
}
