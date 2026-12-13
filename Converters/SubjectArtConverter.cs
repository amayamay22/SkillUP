using System;
using System.Globalization;
using Avalonia.Data.Converters;
using SkillUp.Controls;

namespace SkillUp.Converters;

/// <summary>Превращает название предмета в векторную иллюстрацию (Geometry для Path).</summary>
public sealed class SubjectArtConverter : IValueConverter
{
    public static readonly SubjectArtConverter Instance = new();

    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
        => VectorIcons.Subject(value as string);

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => throw new NotSupportedException();
}
