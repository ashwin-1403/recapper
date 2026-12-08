using System.Globalization;
using System.Text.RegularExpressions;
using Desklist.Core.Models;

namespace Desklist.Core.Import;

/// <summary>
/// Imports transcripts made elsewhere (Teams/Zoom/Meet exports, captions, or pasted notes):
/// SRT, WebVTT, or plain lines such as "Alice: hello" / "[00:01:05] Alice: hello".
/// </summary>
public static partial class TranscriptParser
{
    [GeneratedRegex(@"^(?:(\d{1,2}:)?(\d{1,2}):(\d{2})(?:[.,](\d{1,3}))?)\s*-->\s*(?:(\d{1,2}:)?(\d{1,2}):(\d{2})(?:[.,](\d{1,3}))?)")]
    private static partial Regex CueTimeRx();

    [GeneratedRegex(@"^\s*(?:\[?(?<ts>(?:\d{1,2}:)?\d{1,2}:\d{2})\]?\s*)?(?:(?<spk>[^:\[\]]{1,40}?):\s+)?(?<text>.+)$")]
    private static partial Regex PlainLineRx();

    [GeneratedRegex(@"^<v\s+([^>]+)>(.*?)(?:</v>)?$")]
    private static partial Regex VttVoiceRx();

    public const string UnknownSpeaker = "Speaker";

    public static IReadOnlyList<NewSegment> Parse(string content)
    {
        content = (content ?? "").Replace("\r\n", "\n").Replace('\r', '\n').TrimStart('﻿');
        return content.Contains("-->") ? ParseCues(content) : ParsePlain(content);
    }

    private static List<NewSegment> ParseCues(string content)
    {
        var result = new List<NewSegment>();
        foreach (var block in content.Split("\n\n", StringSplitOptions.RemoveEmptyEntries))
        {
            var lines = block.Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(l => l.Trim()).ToList();
            int timeLine = lines.FindIndex(l => CueTimeRx().IsMatch(l));
            if (timeLine < 0) continue;
            var m = CueTimeRx().Match(lines[timeLine]);
            long start = Ms(m.Groups[1].Value, m.Groups[2].Value, m.Groups[3].Value, m.Groups[4].Value);
            long end = Ms(m.Groups[5].Value, m.Groups[6].Value, m.Groups[7].Value, m.Groups[8].Value);
            var text = string.Join(' ', lines.Skip(timeLine + 1));
            if (string.IsNullOrWhiteSpace(text)) continue;

            string speaker = UnknownSpeaker;
            var voice = VttVoiceRx().Match(text);
            if (voice.Success) { speaker = voice.Groups[1].Value.Trim(); text = voice.Groups[2].Value; }
            else if (PlainLineRx().Match(text) is { Success: true } p && p.Groups["spk"].Success) { speaker = p.Groups["spk"].Value.Trim(); text = p.Groups["text"].Value; }

            text = Regex.Replace(text, "<[^>]+>", "").Trim();
            if (text.Length > 0) result.Add(new NewSegment(start, Math.Max(end, start), AudioSource.Imported, speaker, text));
        }
        return result;
    }

    private static List<NewSegment> ParsePlain(string content)
    {
        var result = new List<NewSegment>();
        long cursor = 0;
        foreach (var raw in content.Split('\n'))
        {
            var line = raw.Trim();
            if (line.Length == 0) continue;
            var m = PlainLineRx().Match(line);
            if (!m.Success) continue;
            var text = m.Groups["text"].Value.Trim();
            var speaker = m.Groups["spk"].Success ? m.Groups["spk"].Value.Trim() : UnknownSpeaker;
            long start = m.Groups["ts"].Success ? ParseClock(m.Groups["ts"].Value) : cursor;
            // No end times in plain text: estimate ~15 characters per second of speech.
            long end = start + Math.Max(1000, text.Length * 1000L / 15);
            if (result.Count > 0 && m.Groups["ts"].Success && result[^1].EndMs > start)
                result[^1] = result[^1] with { EndMs = start };
            result.Add(new NewSegment(start, end, AudioSource.Imported, speaker, text));
            cursor = end;
        }
        return result;
    }

    private static long ParseClock(string ts)
    {
        var parts = ts.Split(':').Select(p => int.Parse(p, CultureInfo.InvariantCulture)).ToArray();
        return parts.Length == 3 ? ((parts[0] * 60L + parts[1]) * 60 + parts[2]) * 1000 : (parts[0] * 60L + parts[1]) * 1000;
    }

    private static long Ms(string h, string m, string s, string frac)
    {
        long hours = h.Length > 0 ? long.Parse(h.TrimEnd(':'), CultureInfo.InvariantCulture) : 0;
        long ms = frac.Length > 0 ? long.Parse(frac.PadRight(3, '0'), CultureInfo.InvariantCulture) : 0;
        return ((hours * 60 + long.Parse(m, CultureInfo.InvariantCulture)) * 60 + long.Parse(s, CultureInfo.InvariantCulture)) * 1000 + ms;
    }
}
