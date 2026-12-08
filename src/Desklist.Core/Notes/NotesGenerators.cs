using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Desklist.Core.Models;

namespace Desklist.Core.Notes;

public interface INotesGenerator
{
    /// <summary>Short name stored with the notes, e.g. "extractive" or the LLM model id.</summary>
    string ModelName { get; }

    Task<StructuredNotes> GenerateAsync(IReadOnlyList<TranscriptSegment> transcript, CancellationToken ct = default);
}

/// <summary>Renders a transcript as "[mm:ss] Speaker: text" lines, the format both generators read.</summary>
public static class TranscriptText
{
    public static string Render(IEnumerable<TranscriptSegment> segments)
    {
        var sb = new StringBuilder();
        foreach (var s in segments)
        {
            var t = TimeSpan.FromMilliseconds(s.StartMs);
            sb.Append('[').Append(((int)t.TotalMinutes).ToString("00")).Append(':').Append(t.Seconds.ToString("00")).Append("] ")
              .Append(s.SpeakerName ?? "Unknown").Append(": ").Append(s.Text.Trim()).Append('\n');
        }
        return sb.ToString();
    }
}

/// <summary>
/// Offline, deterministic notes built from keyword rules. No model needed, so it always works
/// and it is what the tests and the "no LLM configured" path use.
/// </summary>
public sealed partial class ExtractiveNotesGenerator : INotesGenerator
{
    public string ModelName => "extractive";

    [GeneratedRegex(@"\b(we (decided|agreed)|decision is|let's go with|we('ll| will) go with|agreed to)\b", RegexOptions.IgnoreCase)]
    private static partial Regex DecisionRx();

    [GeneratedRegex(@"\b(I('ll| will)|we('ll| will)|you('ll| will)|can you|could you|please|action item|todo|to-do|need to|follow up)\b", RegexOptions.IgnoreCase)]
    private static partial Regex ActionRx();

    [GeneratedRegex(@"\b(by|before|on) (monday|tuesday|wednesday|thursday|friday|saturday|sunday|tomorrow|today|end of (the )?(day|week|month)|next week|eod|eow)\b", RegexOptions.IgnoreCase)]
    private static partial Regex DueRx();

    [GeneratedRegex(@"(?<=[.!?])\s+(?=[A-Z0-9""'])")]
    private static partial Regex SentenceRx();

    public Task<StructuredNotes> GenerateAsync(IReadOnlyList<TranscriptSegment> transcript, CancellationToken ct = default)
    {
        // Whisper often puts several sentences in one segment; the rules work per sentence.
        var segs = transcript.Where(s => !string.IsNullOrWhiteSpace(s.Text)).OrderBy(s => s.StartMs)
            .SelectMany(s => SentenceRx().Split(s.Text.Trim()).Where(t => t.Length > 0).Select(t => s with { Text = t }))
            .ToList();
        if (segs.Count == 0) return Task.FromResult(new StructuredNotes { Summary = "The transcript is empty." });

        var speakers = segs.Select(s => s.SpeakerName ?? "Unknown").Distinct().ToList();
        var duration = TimeSpan.FromMilliseconds(segs[^1].EndMs);

        var decisions = segs.Where(s => DecisionRx().IsMatch(s.Text)).Select(s => s.Text.Trim()).Distinct().ToList();

        var questions = new List<QuestionAnswer>();
        var open = new List<string>();
        for (int i = 0; i < segs.Count; i++)
        {
            ct.ThrowIfCancellationRequested();
            if (!segs[i].Text.TrimEnd().EndsWith('?')) continue;
            // The answer is the next thing said by someone else.
            var answer = segs.Skip(i + 1).FirstOrDefault(n => n.SpeakerName != segs[i].SpeakerName && !n.Text.TrimEnd().EndsWith('?'));
            if (answer is null) open.Add(segs[i].Text.Trim());
            else questions.Add(new QuestionAnswer(segs[i].Text.Trim(), answer.Text.Trim()));
        }

        var actions = segs
            .Where(s => !s.Text.TrimEnd().EndsWith('?') && ActionRx().IsMatch(s.Text) && !DecisionRx().IsMatch(s.Text))
            .Select(s => new ActionItem(s.Text.Trim(), s.SpeakerName, DueRx().Match(s.Text) is { Success: true } m ? m.Value : null))
            .ToList();

        // Key points: the longest statements, in the order they were said.
        var keyPoints = segs
            .Where(s => !s.Text.TrimEnd().EndsWith('?'))
            .OrderByDescending(s => s.Text.Length).Take(5)
            .OrderBy(s => s.StartMs).Select(s => s.Text.Trim()).ToList();

        var summary = $"{speakers.Count} speaker(s) ({string.Join(", ", speakers)}) over {(int)duration.TotalMinutes} min {duration.Seconds} s. " +
                      $"{decisions.Count} decision(s), {actions.Count} action item(s), {questions.Count + open.Count} question(s).";

        return Task.FromResult(new StructuredNotes
        {
            Summary = summary,
            KeyPoints = keyPoints,
            Decisions = decisions,
            Questions = questions,
            ActionItems = actions,
            OpenQuestions = open,
        });
    }
}

/// <summary>
/// Notes from a local LLM through any OpenAI-compatible chat endpoint
/// (llama.cpp <c>llama-server</c>, Ollama, LM Studio). Keeps data on the machine like the original app.
/// Falls back to <see cref="ExtractiveNotesGenerator"/> if the model returns unusable JSON.
/// </summary>
public sealed class LocalLlmNotesGenerator(HttpClient http, string model, INotesGenerator? fallback = null) : INotesGenerator
{
    /// <summary>Characters per request; long meetings are summarised chunk by chunk and then merged.</summary>
    public const int ChunkChars = 24_000;

    private readonly INotesGenerator _fallback = fallback ?? new ExtractiveNotesGenerator();

    public string ModelName => model;

    internal const string SystemPrompt =
        """
        You write meeting notes from a transcript. Reply with ONE JSON object and nothing else, with keys:
        summary (string), key_points (string[]), decisions (string[]),
        questions ({question, answer|null}[]), action_items ({task, owner|null, due|null}[]),
        open_questions (string[]), follow_ups (string[]).
        Use only facts in the transcript. Never invent names, dates or numbers. Use [] when there is nothing.
        """;

    public async Task<StructuredNotes> GenerateAsync(IReadOnlyList<TranscriptSegment> transcript, CancellationToken ct = default)
    {
        var text = TranscriptText.Render(transcript);
        var chunks = Chunk(text, ChunkChars);
        var partials = new List<StructuredNotes>();
        foreach (var chunk in chunks)
        {
            var notes = StructuredNotes.TryParse(await CompleteAsync(chunk, ct));
            if (notes is null) return await _fallback.GenerateAsync(transcript, ct);
            partials.Add(notes);
        }
        return Merge(partials);
    }

    private async Task<string?> CompleteAsync(string transcript, CancellationToken ct)
    {
        var request = new
        {
            model,
            temperature = 0.2,
            response_format = new { type = "json_object" },
            messages = new object[]
            {
                new { role = "system", content = SystemPrompt },
                new { role = "user", content = "Transcript:\n" + transcript },
            },
        };
        using var resp = await http.PostAsJsonAsync("chat/completions", request, ct);
        resp.EnsureSuccessStatusCode();
        using var doc = await JsonDocument.ParseAsync(await resp.Content.ReadAsStreamAsync(ct), cancellationToken: ct);
        return doc.RootElement.GetProperty("choices")[0].GetProperty("message").GetProperty("content").GetString();
    }

    /// <summary>Splits on line boundaries so no utterance is cut in half.</summary>
    public static List<string> Chunk(string text, int maxChars)
    {
        var chunks = new List<string>();
        var sb = new StringBuilder();
        int pos = 0;
        while (pos < text.Length)
        {
            int nl = text.IndexOf('\n', pos);
            var line = nl < 0 ? text[pos..] : text[pos..(nl + 1)]; // keeps its own '\n'
            pos += line.Length;
            if (sb.Length > 0 && sb.Length + line.Length > maxChars)
            {
                chunks.Add(sb.ToString());
                sb.Clear();
            }
            sb.Append(line);
        }
        if (sb.Length > 0 && !string.IsNullOrWhiteSpace(sb.ToString())) chunks.Add(sb.ToString());
        return chunks;
    }

    public static StructuredNotes Merge(IReadOnlyList<StructuredNotes> parts) => parts.Count == 1 ? parts[0] : new StructuredNotes
    {
        Summary = string.Join(" ", parts.Select(p => p.Summary).Where(s => s.Length > 0)),
        KeyPoints = parts.SelectMany(p => p.KeyPoints).Distinct().ToList(),
        Decisions = parts.SelectMany(p => p.Decisions).Distinct().ToList(),
        Questions = parts.SelectMany(p => p.Questions).ToList(),
        ActionItems = parts.SelectMany(p => p.ActionItems).ToList(),
        OpenQuestions = parts.SelectMany(p => p.OpenQuestions).Distinct().ToList(),
        FollowUps = parts.SelectMany(p => p.FollowUps).Distinct().ToList(),
    };
}
