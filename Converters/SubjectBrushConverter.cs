using System;
using System.Globalization;
using Avalonia.Data.Converters;
using SkillUp.Controls;

namespace SkillUp.Converters;

/// <summary>Градиентная кисть-обложка по названию предмета.</summary>
public sealed class SubjectBrushConverter : IValueConverter
{
    public static readonly SubjectBrushConverter Instance = new();

    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
        => ArtPalette.ForSubject(value as string);

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => throw new NotSupportedException();
}
