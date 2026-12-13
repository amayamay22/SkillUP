using System;
using System.Globalization;
using Avalonia.Data.Converters;
using Avalonia.Media;
using SkillUp.Controls;

namespace SkillUp.Converters;

/// <summary>Эмодзи достижения → векторная иконка (Geometry для Path).</summary>
public sealed class AchievementArtConverter : IValueConverter
{
    public static readonly AchievementArtConverter Instance = new();

    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
        => VectorIcons.Achievement(value as string);

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => throw new NotSupportedException();
}

/// <summary>Эмодзи достижения → градиентная кисть награды.</summary>
public sealed class AchievementBrushConverter : IValueConverter
{
    public static readonly AchievementBrushConverter Instance = new();

    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
        => ArtPalette.ForAchievement(value as string);

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => throw new NotSupportedException();
}

/// <summary>Любая строка-эмодзи → векторная иконка общего назначения.</summary>
public sealed class GlyphArtConverter : IValueConverter
{
    public static readonly GlyphArtConverter Instance = new();

    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        var g = value as string ?? string.Empty;
        if (g.Contains("✓") || g.Contains("✔")) return VectorIcons.Check;
        if (g.Contains("★") || g.Contains("⭐")) return VectorIcons.Star;
        if (g.Contains("▶") || g.Contains("▸")) return VectorIcons.Play;
        if (g.Contains("←")) return VectorIcons.ArrowLeft;
        return VectorIcons.Sparkle;
    }

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => throw new NotSupportedException();
}
