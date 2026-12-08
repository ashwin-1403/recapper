using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Desklist.Core.Notes;

public sealed record QuestionAnswer(string Question, string? Answer);

public sealed record ActionItem(string Task, string? Owner, string? Due);

/// <summary>The notes generated for a session. Same shape as the original Desklist app.</summary>
public sealed record StructuredNotes
{
    public string Summary { get; init; } = "";
    public IReadOnlyList<string> KeyPoints { get; init; } = [];
    public IReadOnlyList<string> Decisions { get; init; } = [];
    public IReadOnlyList<QuestionAnswer> Questions { get; init; } = [];
    public IReadOnlyList<ActionItem> ActionItems { get; init; } = [];
    public IReadOnlyList<string> OpenQuestions { get; init; } = [];
    public IReadOnlyList<string> FollowUps { get; init; } = [];

    public static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    public string ToJson() => JsonSerializer.Serialize(this, JsonOptions);

    /// <summary>
    /// Parses model output into notes. Tolerates Markdown code fences and text around the JSON object,
    /// which local models often add. Returns null when no usable object is found.
    /// </summary>
    public static StructuredNotes? TryParse(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;
        int start = raw.IndexOf('{');
        int end = raw.LastIndexOf('}');
        if (start < 0 || end <= start) return null;
        try
        {
            var notes = JsonSerializer.Deserialize<StructuredNotes>(raw[start..(end + 1)], JsonOptions);
            return notes is null ? null : notes.Normalize();
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>Removes blanks and nulls a model may emit, so the UI never shows empty bullets.</summary>
    public StructuredNotes Normalize()
    {
        static IReadOnlyList<string> Clean(IReadOnlyList<string>? xs) =>
            (xs ?? []).Where(x => !string.IsNullOrWhiteSpace(x)).Select(x => x.Trim()).ToList();

        return this with
        {
            Summary = (Summary ?? "").Trim(),
            KeyPoints = Clean(KeyPoints),
            Decisions = Clean(Decisions),
            OpenQuestions = Clean(OpenQuestions),
            FollowUps = Clean(FollowUps),
            Questions = (Questions ?? []).Where(q => !string.IsNullOrWhiteSpace(q?.Question)).ToList(),
            ActionItems = (ActionItems ?? []).Where(a => !string.IsNullOrWhiteSpace(a?.Task)).ToList(),
        };
    }

    public string ToMarkdown()
    {
        var md = new StringBuilder();
        md.Append("## Summary\n\n").Append(string.IsNullOrWhiteSpace(Summary) ? "_None._" : Summary).Append("\n\n");
        Bullets(md, "Key points", KeyPoints);
        Bullets(md, "Decisions", Decisions);

        md.Append("## Questions & answers\n\n");
        if (Questions.Count == 0) md.Append("_None._\n");
        foreach (var q in Questions)
        {
            md.Append("- **Q:** ").Append(q.Question).Append('\n');
            md.Append("  **A:** ").Append(string.IsNullOrWhiteSpace(q.Answer) ? "_Not answered._" : q.Answer).Append('\n');
        }
        md.Append('\n');

        md.Append("## Action items\n\n");
        if (ActionItems.Count == 0) md.Append("_None._\n");
        foreach (var a in ActionItems)
        {
            md.Append("- [ ] ").Append(a.Task);
            if (!string.IsNullOrWhiteSpace(a.Owner)) md.Append(" — ").Append(a.Owner);
            if (!string.IsNullOrWhiteSpace(a.Due)) md.Append(" (due ").Append(a.Due).Append(')');
            md.Append('\n');
        }
        md.Append('\n');

        Bullets(md, "Open questions", OpenQuestions);
        Bullets(md, "Follow-up topics", FollowUps);
        return md.ToString().TrimEnd() + "\n";
    }

    private static void Bullets(StringBuilder md, string heading, IReadOnlyList<string> items)
    {
        md.Append("## ").Append(heading).Append("\n\n");
        if (items.Count == 0) md.Append("_None._\n");
        foreach (var i in items) md.Append("- ").Append(i).Append('\n');
        md.Append('\n');
    }
}
