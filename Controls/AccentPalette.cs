using System;
using Avalonia;
using Avalonia.Media;

namespace SkillUp.Controls;

/// <summary>
/// Производные акцентной палитры: оттенки, градиенты, свечения и контрастный текст.
/// Все цвета вычисляются из одного выбранного пользователем акцента.
/// </summary>
public static class AccentPalette
{
    public readonly record struct Derived(
        Color Base,
        Color Hover,
        Color Pressed,
        Color Secondary,
        Color GradientEnd,
        Color OnAccent,
        Color Text);

    public static Derived Derive(Color color, bool isDark)
    {
        // Акцент всегда непрозрачный: прозрачность из ColorPicker не должна ломать заливки.
        var baseColor = Color.FromArgb(255, color.R, color.G, color.B);
        var (h, s, l) = ToHsl(baseColor);

        // Насыщенность растёт только у цветных акцентов; серый/белый/чёрный остаются нейтральными.
        var saturationBoost = Math.Min(1.0, s / 0.35);

        var gradientEnd = FromHsl(
            h + 32,
            Math.Clamp(Math.Max(s * 1.05, 0.35 * saturationBoost), 0, 1),
            Math.Clamp(l, 0.48, 0.68));

        var secondary = FromHsl(
            h - 46,
            Math.Clamp(Math.Max(s, 0.70 * saturationBoost), 0, 0.95),
            isDark ? Math.Clamp(l, 0.60, 0.68) : Math.Clamp(l, 0.36, 0.44));

        var hover = FromHsl(h, s, Math.Min(l + 0.07, 0.92));
        var pressed = FromHsl(h, s, Math.Clamp(l - 0.12, 0.04, 1));

        var onAccent = Luminance(Mix(baseColor, gradientEnd, 0.35)) > 0.52
            ? Color.Parse("#0B1220")
            : Colors.White;

        // Отдельный оттенок для текста/иконок: слишком светлый акцент на светлом фоне
        // (или слишком тёмный на тёмном) затемняется/осветляется до читаемого контраста.
        var textColor = EnsureContrast(baseColor, isDark);

        return new Derived(baseColor, hover, pressed, secondary, gradientEnd, onAccent, textColor);
    }

    private static Color EnsureContrast(Color color, bool isDark)
    {
        var lum = Luminance(color);
        if (!isDark && lum > 0.18)
        {
            var (h, s, l) = ToHsl(color);
            double lo = 0, hi = l;
            for (var i = 0; i < 24; i++)
            {
                var mid = (lo + hi) / 2;
                if (Luminance(FromHsl(h, s, mid)) > 0.18) hi = mid;
                else lo = mid;
            }
            return FromHsl(h, s, hi);
        }

        if (isDark && lum < 0.20)
        {
            var (h, s, l) = ToHsl(color);
            double lo = l, hi = 1;
            for (var i = 0; i < 24; i++)
            {
                var mid = (lo + hi) / 2;
                if (Luminance(FromHsl(h, s, mid)) < 0.20) lo = mid;
                else hi = mid;
            }
            return FromHsl(h, s, hi);
        }

        return color;
    }

    public static LinearGradientBrush Linear(Color from, Color to)
        => new()
        {
            StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
            EndPoint = new RelativePoint(1, 1, RelativeUnit.Relative),
            GradientStops =
            {
                new GradientStop(from, 0),
                new GradientStop(to, 1),
            },
        };

    public static RadialGradientBrush RadialGlow(Color color, byte centerAlpha)
        => new()
        {
            GradientStops =
            {
                new GradientStop(Color.FromArgb(centerAlpha, color.R, color.G, color.B), 0),
                new GradientStop(Color.FromArgb(0, color.R, color.G, color.B), 1),
            },
        };

    public static LinearGradientBrush HeroGradient(Color accent, Color gradientEnd, bool isDark)
    {
        Color a, b, c;
        if (isDark)
        {
            a = Mix(Color.Parse("#101222"), accent, 0.10);
            b = Mix(Color.Parse("#13152A"), accent, 0.18);
            c = Mix(Color.Parse("#17152C"), gradientEnd, 0.22);
        }
        else
        {
            a = Mix(Color.Parse("#F7F8FE"), accent, 0.08);
            b = Mix(Color.Parse("#FFFFFF"), accent, 0.12);
            c = Mix(Color.Parse("#FFFFFF"), gradientEnd, 0.14);
        }

        return new LinearGradientBrush
        {
            StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
            EndPoint = new RelativePoint(1, 1, RelativeUnit.Relative),
            GradientStops =
            {
                new GradientStop(a, 0),
                new GradientStop(b, 0.5),
                new GradientStop(c, 1),
            },
        };
    }

    public static Color Mix(Color a, Color b, double amount)
    {
        amount = Math.Clamp(amount, 0, 1);
        return Color.FromArgb(
            255,
            (byte)Math.Round(a.R + (b.R - a.R) * amount),
            (byte)Math.Round(a.G + (b.G - a.G) * amount),
            (byte)Math.Round(a.B + (b.B - a.B) * amount));
    }

    public static Color WithAlpha(Color color, byte alpha)
        => Color.FromArgb(alpha, color.R, color.G, color.B);

    public static string ToHex(Color color, byte? alpha = null)
        => $"#{(alpha ?? color.A):X2}{color.R:X2}{color.G:X2}{color.B:X2}";

    private static (double H, double S, double L) ToHsl(Color c)
    {
        var r = c.R / 255.0;
        var g = c.G / 255.0;
        var b = c.B / 255.0;
        var max = Math.Max(r, Math.Max(g, b));
        var min = Math.Min(r, Math.Min(g, b));
        var l = (max + min) / 2.0;
        double h = 0, s = 0;

        if (max - min > 1e-9)
        {
            var d = max - min;
            s = l > 0.5 ? d / (2.0 - max - min) : d / (max + min);
            if (Math.Abs(max - r) < 1e-9)
                h = (g - b) / d + (g < b ? 6 : 0);
            else if (Math.Abs(max - g) < 1e-9)
                h = (b - r) / d + 2;
            else
                h = (r - g) / d + 4;
            h *= 60;
        }

        return (h, s, l);
    }

    private static Color FromHsl(double h, double s, double l)
    {
        h = ((h % 360) + 360) % 360;
        s = Math.Clamp(s, 0, 1);
        l = Math.Clamp(l, 0, 1);

        var c = (1 - Math.Abs(2 * l - 1)) * s;
        var x = c * (1 - Math.Abs((h / 60.0) % 2 - 1));
        var m = l - c / 2;
        double r = 0, g = 0, b = 0;

        if (h < 60) { r = c; g = x; }
        else if (h < 120) { r = x; g = c; }
        else if (h < 180) { g = c; b = x; }
        else if (h < 240) { g = x; b = c; }
        else if (h < 300) { r = x; b = c; }
        else { r = c; b = x; }

        return Color.FromArgb(255, ToByte(r + m), ToByte(g + m), ToByte(b + m));
    }

    private static byte ToByte(double value) => (byte)Math.Clamp(Math.Round(value * 255), 0, 255);

    private static double Luminance(Color c)
    {
        static double Channel(byte v)
        {
            var s = v / 255.0;
            return s <= 0.03928 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4);
        }

        return 0.2126 * Channel(c.R) + 0.7152 * Channel(c.G) + 0.0722 * Channel(c.B);
    }
}
