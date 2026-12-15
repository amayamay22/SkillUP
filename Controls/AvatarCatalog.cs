using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Media;

namespace SkillUp.Controls;

/// <summary>
/// Пресет аватара профиля: ключ для хранения в БД, название, иконка (null = инициалы) и градиент.
/// </summary>
public sealed class AvatarPreset
{
    public string Key { get; init; } = string.Empty;
    public string Name { get; init; } = string.Empty;
    public Geometry? Icon { get; init; }
    public IBrush Brush { get; init; } = Brushes.Transparent;
    public bool HasIcon => Icon is not null;
}

/// <summary>
/// Каталог аватаров профиля. Пресет с пустым ключом — инициалы на фирменном градиенте,
/// который следует за выбранным акцентом. Остальные пресеты имеют собственные градиенты.
/// </summary>
public static class AvatarCatalog
{
    private static readonly LinearGradientBrush AccentBrush = Gradient("#6366F1", "#A855F7");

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

    /// <summary>Все доступные аватары (первый — инициалы).</summary>
    public static IReadOnlyList<AvatarPreset> All { get; } = new List<AvatarPreset>
    {
        new() { Key = string.Empty, Name = "Инициалы", Icon = null, Brush = AccentBrush },
        new() { Key = "rocket", Name = "Ракета", Icon = VectorIcons.Rocket, Brush = Gradient("#7C3AED", "#DB2777") },
        new() { Key = "grad", Name = "Выпускник", Icon = VectorIcons.GradCap, Brush = Gradient("#2563EB", "#06B6D4") },
        new() { Key = "star", Name = "Звезда", Icon = VectorIcons.StarBurst, Brush = Gradient("#F59E0B", "#F97316") },
        new() { Key = "trophy", Name = "Чемпион", Icon = VectorIcons.Trophy, Brush = Gradient("#D97706", "#F59E0B") },
        new() { Key = "book", Name = "Эрудит", Icon = VectorIcons.BookOpen, Brush = Gradient("#059669", "#14B8A6") },
        new() { Key = "target", Name = "Цель", Icon = VectorIcons.Target, Brush = Gradient("#EC4899", "#8B5CF6") },
        new() { Key = "sparkle", Name = "Искра", Icon = VectorIcons.Sparkle, Brush = Gradient("#06B6D4", "#6366F1") },
        new() { Key = "bolt", Name = "Энергия", Icon = VectorIcons.Bolt, Brush = Gradient("#4F46E5", "#0EA5E9") },
        new() { Key = "flame", Name = "Огонь", Icon = VectorIcons.Flame, Brush = Gradient("#F43F5E", "#FB7185") },
        new() { Key = "medal", Name = "Медаль", Icon = VectorIcons.Medal, Brush = Gradient("#F97316", "#EC4899") },
        new() { Key = "clock", Name = "Время", Icon = VectorIcons.Clock, Brush = Gradient("#475569", "#64748B") },
    };

    /// <summary>Обновить фирменный градиент аватара-инициалов под текущий акцент.</summary>
    public static void SetAccent(Color from, Color to)
    {
        if (AccentBrush.GradientStops.Count >= 2)
        {
            AccentBrush.GradientStops[0].Color = from;
            AccentBrush.GradientStops[1].Color = to;
        }
        else
        {
            AccentBrush.GradientStops = new GradientStops
            {
                new GradientStop(from, 0),
                new GradientStop(to, 1),
            };
        }
    }

    /// <summary>Пресет по ключу; неизвестный ключ трактуется как инициалы.</summary>
    public static AvatarPreset For(string? key)
    {
        if (string.IsNullOrEmpty(key)) return All[0];
        return All.FirstOrDefault(p => string.Equals(p.Key, key, StringComparison.Ordinal)) ?? All[0];
    }

    /// <summary>Допустим ли ключ аватара (пустая строка = инициалы).</summary>
    public static bool IsValidKey(string? key)
        => string.IsNullOrEmpty(key) || All.Any(p => string.Equals(p.Key, key, StringComparison.Ordinal));
}
