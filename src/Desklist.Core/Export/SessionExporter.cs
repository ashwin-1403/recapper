using System.Globalization;
using System.Text;
using Desklist.Core.Models;

namespace Desklist.Core.Export;

public enum ExportFormat { Markdown, Text, Srt }

public static class SessionExporter
{
    public static string FileExtension(ExportFormat f) => f switch
    {
        ExportFormat.Markdown => ".md",
        ExportFormat.Text => ".txt",
        ExportFormat.Srt => ".srt",
        _ => throw new ArgumentOutOfRangeException(nameof(f)),
    };

    public static string Export(ExportFormat format, Session session, IReadOnlyList<TranscriptSegment> segments, string? notesMarkdown) => format switch
    {
        ExportFormat.Markdown => ToMarkdown(session, segments, notesMarkdown),
        ExportFormat.Text => ToText(segments),
        ExportFormat.Srt => ToSrt(segments),
        _ => throw new ArgumentOutOfRangeException(nameof(format)),
    };

    public static string ToMarkdown(Session session, IReadOnlyList<TranscriptSegment> segments, string? notesMarkdown)
    {
        var md = new StringBuilder();
        md.Append("# ").Append(session.Title).Append("\n\n");
        md.Append("- **Date:** ").Append(session.StartedAt.ToLocalTime().ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)).Append('\n');
        md.Append("- **Duration:** ").Append(Clock(session.DurationMs)).Append('\n');
        var speakers = segments.Select(s => s.SpeakerName).Where(n => n is not null).Distinct().ToList();
        if (speakers.Count > 0) md.Append("- **Speakers:** ").Append(string.Join(", ", speakers)).Append('\n');
        md.Append('\n');
        if (!string.IsNullOrWhiteSpace(notesMarkdown)) md.Append(notesMarkdown.TrimEnd()).Append("\n\n");
        md.Append("## Transcript\n\n");
        foreach (var s in segments)
            md.Append("**[").Append(Clock(s.StartMs)).Append("] ").Append(s.SpeakerName ?? "Unknown").Append(":** ").Append(s.Text).Append("\n\n");
        return md.ToString().TrimEnd() + "\n";
    }

    public static string ToText(IReadOnlyList<TranscriptSegment> segments) =>
        string.Concat(segments.Select(s => $"[{Clock(s.StartMs)}] {s.SpeakerName ?? "Unknown"}: {s.Text}\n"));

    public static string ToSrt(IReadOnlyList<TranscriptSegment> segments)
    {
        var sb = new StringBuilder();
        for (int i = 0; i < segments.Count; i++)
        {
            var s = segments[i];
            sb.Append(i + 1).Append('\n')
              .Append(SrtTime(s.StartMs)).Append(" --> ").Append(SrtTime(Math.Max(s.EndMs, s.StartMs))).Append('\n')
              .Append(s.SpeakerName ?? "Unknown").Append(": ").Append(s.Text).Append("\n\n");
        }
        return sb.ToString();
    }

    public static string Clock(long ms)
    {
        var t = TimeSpan.FromMilliseconds(ms);
        return t.TotalHours >= 1 ? t.ToString(@"h\:mm\:ss", CultureInfo.InvariantCulture) : t.ToString(@"mm\:ss", CultureInfo.InvariantCulture);
    }

    private static string SrtTime(long ms) => TimeSpan.FromMilliseconds(ms).ToString(@"hh\:mm\:ss\,fff", CultureInfo.InvariantCulture);

    /// <summary>File name safe on Windows and macOS.</summary>
    public static string SafeFileName(string title)
    {
        var invalid = Path.GetInvalidFileNameChars().Concat(['<', '>', ':', '"', '/', '\\', '|', '?', '*']).ToHashSet();
        var cleaned = new string(title.Select(ch => invalid.Contains(ch) ? '_' : ch).ToArray()).Trim().TrimEnd('.');
        return cleaned.Length == 0 ? "session" : cleaned[..Math.Min(cleaned.Length, 100)];
    }
}
