using System.Globalization;
using Desklist.Core.Models;

namespace Desklist.Web.Infrastructure;

/// <summary>Display helpers shared by the views: status chips, speaker colours, durations.</summary>
public static class Ui
{
    private static readonly string[] Palette = ["#6C5CE7", "#00A6A6", "#E67E22", "#D63384", "#2E86DE", "#27AE60", "#8E44AD", "#C0392B"];

    public static (string Text, string Css) Status(Session s) => s.ProcessingStatus switch
    {
        ProcessingStatus.Queued => ("Queued", "chip-queued"),
        ProcessingStatus.Transcribing => ("Transcribing", "chip-busy"),
        ProcessingStatus.Summarizing => ("Writing notes", "chip-busy"),
        ProcessingStatus.Done => ("Ready", "chip-done"),
        ProcessingStatus.Failed => ("Failed", "chip-failed"),
        _ => (s.Status == SessionStatus.Recording ? "Recording" : "Not processed", "chip-none"),
    };

    public static bool IsBusy(Session s) => s.ProcessingStatus is ProcessingStatus.Queued or ProcessingStatus.Transcribing or ProcessingStatus.Summarizing;

    /// <summary>Stable colour per speaker name (string.GetHashCode is randomised per process).</summary>
    public static string SpeakerColor(string? name)
    {
        int sum = 0;
        foreach (var ch in name ?? "") sum = unchecked(sum * 31 + ch);
        return Palette[(int)((uint)sum % Palette.Length)];
    }

    public static string Initials(string? name)
    {
        var parts = (name ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return parts.Length switch
        {
            0 => "?",
            1 => parts[0][..1].ToUpperInvariant(),
            _ => (parts[0][..1] + parts[^1][..1]).ToUpperInvariant(),
        };
    }

    /// <summary>"45 s", "3 min 5 s", "1 h 05 min".</summary>
    public static string Duration(long ms)
    {
        var t = TimeSpan.FromMilliseconds(Math.Max(0, ms));
        if (t.TotalHours >= 1) return string.Create(CultureInfo.InvariantCulture, $"{(int)t.TotalHours} h {t.Minutes:00} min");
        if (t.TotalMinutes >= 1) return t.Seconds == 0 ? $"{t.Minutes} min" : $"{t.Minutes} min {t.Seconds} s";
        return $"{t.Seconds} s";
    }

    public static string SourceLabel(AudioSource source) => source switch
    {
        AudioSource.Mic => "Your microphone",
        AudioSource.System => "Other participants",
        _ => "Imported",
    };

    public static int Words(string text) => text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Length;
}
