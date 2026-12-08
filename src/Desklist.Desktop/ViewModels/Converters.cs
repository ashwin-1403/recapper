using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Media;
using Desklist.Core.Models;

namespace Desklist.Desktop.ViewModels;

/// <summary>Shows a stored (UTC) timestamp in the user's local time zone. Parameter: a .NET format string.</summary>
public sealed class LocalTimeConverter : IValueConverter
{
    public static readonly LocalTimeConverter Instance = new();

    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) => value switch
    {
        DateTimeOffset dto => dto.ToLocalTime().ToString(parameter as string ?? "g", culture),
        DateTime dt => dt.ToLocalTime().ToString(parameter as string ?? "g", culture),
        _ => "",
    };

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

/// <summary>Milliseconds as a short human duration: "45 s", "3 min", "1 h 05 min".</summary>
public sealed class DurationConverter : IValueConverter
{
    public static readonly DurationConverter Instance = new();

    public static string Format(long ms)
    {
        var t = TimeSpan.FromMilliseconds(Math.Max(0, ms));
        if (t.TotalHours >= 1) return $"{(int)t.TotalHours} h {t.Minutes:00} min";
        if (t.TotalMinutes >= 1) return t.Seconds == 0 ? $"{t.Minutes} min" : $"{t.Minutes} min {t.Seconds} s";
        return $"{t.Seconds} s";
    }

    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        value is long ms ? Format(ms) : "";

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

/// <summary>Processing status as a chip: parameter "bg", "fg" or "text".</summary>
public sealed class StatusChipConverter : IValueConverter
{
    public static readonly StatusChipConverter Instance = new();

    private static readonly Dictionary<ProcessingStatus, (string Bg, string Fg, string Text)> Map = new()
    {
        [ProcessingStatus.None] = ("#33394F", "#AEB3C7", "Not processed"),
        [ProcessingStatus.Queued] = ("#1E3A5F", "#7CB6FF", "Queued"),
        [ProcessingStatus.Transcribing] = ("#4A3A12", "#F5C451", "Transcribing"),
        [ProcessingStatus.Summarizing] = ("#4A3A12", "#F5C451", "Writing notes"),
        [ProcessingStatus.Done] = ("#173D2C", "#5BD69A", "Ready"),
        [ProcessingStatus.Failed] = ("#4B1D22", "#FF8A8E", "Failed"),
    };

    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        var entry = value is ProcessingStatus s && Map.TryGetValue(s, out var e) ? e : Map[ProcessingStatus.None];
        return (parameter as string) switch
        {
            "bg" => Brush(entry.Bg),
            "fg" => Brush(entry.Fg),
            _ => entry.Text,
        };
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        throw new NotSupportedException();

    internal static SolidColorBrush Brush(string hex)
    {
        var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
        b.Freeze();
        return b;
    }
}

/// <summary>A stable colour per speaker name, so the same person keeps the same avatar colour.</summary>
public sealed class NameBrushConverter : IValueConverter
{
    public static readonly NameBrushConverter Instance = new();

    private static readonly SolidColorBrush[] Palette =
        [.. new[] { "#6C5CE7", "#00A6A6", "#E67E22", "#D63384", "#2E86DE", "#27AE60", "#8E44AD", "#C0392B" }.Select(StatusChipConverter.Brush)];

    public static SolidColorBrush For(string? name)
    {
        // string.GetHashCode is randomised per process; a simple sum keeps colours stable between runs.
        int sum = 0;
        foreach (var ch in name ?? "") sum = unchecked(sum * 31 + ch);
        return Palette[(int)((uint)sum % Palette.Length)];
    }

    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) => For(value as string);

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

/// <summary>"Alice Smith" → "AS", "bob" → "B".</summary>
public sealed class InitialsConverter : IValueConverter
{
    public static readonly InitialsConverter Instance = new();

    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        var parts = (value as string ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return parts.Length switch
        {
            0 => "?",
            1 => parts[0][..1].ToUpperInvariant(),
            _ => (parts[0][..1] + parts[^1][..1]).ToUpperInvariant(),
        };
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

/// <summary>Bool → Visibility. Parameter "invert" flips it.</summary>
public sealed class BoolToVisibleConverter : IValueConverter
{
    public static readonly BoolToVisibleConverter Instance = new();

    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        bool v = value is true;
        if (parameter as string == "invert") v = !v;
        return v ? Visibility.Visible : Visibility.Collapsed;
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

/// <summary>Who an audio source is, from the user's point of view.</summary>
public sealed class SourceLabelConverter : IValueConverter
{
    public static readonly SourceLabelConverter Instance = new();

    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) => value switch
    {
        AudioSource.Mic => "Your microphone",
        AudioSource.System => "Other participants",
        _ => "Imported",
    };

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

/// <summary>
/// Renders a search snippet whose matches SQLite wrapped in [brackets] as bold, highlighted runs.
/// Usage: <c>vm:Highlight.Snippet="{Binding Snippet}"</c> on a TextBlock.
/// </summary>
public static class Highlight
{
    public static readonly DependencyProperty SnippetProperty = DependencyProperty.RegisterAttached(
        "Snippet", typeof(string), typeof(Highlight), new PropertyMetadata(null, OnSnippetChanged));

    public static string? GetSnippet(DependencyObject d) => (string?)d.GetValue(SnippetProperty);
    public static void SetSnippet(DependencyObject d, string? value) => d.SetValue(SnippetProperty, value);

    private static readonly SolidColorBrush MatchBackground = StatusChipConverter.Brush("#5B4BD8");

    private static void OnSnippetChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not TextBlock tb) return;
        tb.Inlines.Clear();
        var text = e.NewValue as string ?? "";
        int i = 0;
        while (i < text.Length)
        {
            int open = text.IndexOf('[', i);
            int close = open < 0 ? -1 : text.IndexOf(']', open + 1);
            if (open < 0 || close < 0)
            {
                tb.Inlines.Add(new Run(text[i..]));
                break;
            }
            if (open > i) tb.Inlines.Add(new Run(text[i..open]));
            tb.Inlines.Add(new Run(text[(open + 1)..close]) { FontWeight = FontWeights.SemiBold, Background = MatchBackground, Foreground = Brushes.White });
            i = close + 1;
        }
    }
}

/// <summary>Picks one of two icon glyphs from a bool (e.g. play vs pause).</summary>
public sealed class BoolToGlyphConverter : IValueConverter
{
    public string TrueGlyph { get; set; } = "";
    public string FalseGlyph { get; set; } = "";

    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) => value is true ? TrueGlyph : FalseGlyph;

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

/// <summary>A row in the keyboard shortcuts list on the Settings page.</summary>
public sealed class Shortcut
{
    public string Keys { get; set; } = "";
    public string Description { get; set; } = "";
}
