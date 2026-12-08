using System.Globalization;
using Desklist.Core.Models;
using Desklist.Core.Notes;
using Microsoft.Data.Sqlite;

namespace Desklist.Core.Storage;

/// <summary>
/// SQLite storage: sessions, speakers, transcript segments (with FTS5 search), notes and settings.
/// A new connection is opened per call, so one instance is safe to share across threads
/// (ASP.NET Core requests, the WPF UI thread and background processing).
/// </summary>
public sealed class DesklistStore
{
    private readonly string _connectionString;

    public DesklistStore(string databasePath)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(databasePath))!);
        _connectionString = new SqliteConnectionStringBuilder
        {
            DataSource = databasePath,
            ForeignKeys = true,
            Pooling = true,
        }.ToString();
        using var c = Open();
        Migrations.Run(c);
    }

    private SqliteConnection Open()
    {
        var c = new SqliteConnection(_connectionString);
        c.Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = "PRAGMA journal_mode=WAL; PRAGMA busy_timeout=5000;";
        cmd.ExecuteNonQuery();
        return c;
    }

    // ---------- sessions ----------

    public Session CreateSession(string title, string audioDir, SessionStatus status = SessionStatus.Recording, DateTimeOffset? startedAt = null)
    {
        var now = DateTimeOffset.UtcNow;
        var s = new Session(Guid.NewGuid().ToString("N"), string.IsNullOrWhiteSpace(title) ? DefaultTitle(startedAt ?? now) : title.Trim(),
            startedAt ?? now, null, 0, status, ProcessingStatus.None, null, audioDir, null);
        using var c = Open();
        Exec(c, """
            INSERT INTO sessions(id, title, started_at, duration_ms, status, processing_status, audio_dir, created_at, updated_at)
            VALUES ($id, $title, $started, 0, $status, 'none', $dir, $now, $now)
            """,
            ("$id", s.Id), ("$title", s.Title), ("$started", Iso(s.StartedAt)), ("$status", Enc(s.Status)), ("$dir", audioDir), ("$now", Iso(now)));
        return s;
    }

    public static string DefaultTitle(DateTimeOffset at) => "Conversation " + at.ToLocalTime().ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);

    public void CompleteSession(string id, long durationMs, SessionStatus status = SessionStatus.Completed)
    {
        using var c = Open();
        Exec(c, "UPDATE sessions SET ended_at=$now, duration_ms=$d, status=$s, updated_at=$now WHERE id=$id",
            ("$id", id), ("$d", durationMs), ("$s", Enc(status)), ("$now", Iso(DateTimeOffset.UtcNow)));
    }

    public void SetProcessing(string id, ProcessingStatus status, string? error = null)
    {
        using var c = Open();
        Exec(c, "UPDATE sessions SET processing_status=$p, processing_error=$e, updated_at=$now WHERE id=$id",
            ("$id", id), ("$p", Enc(status)), ("$e", error), ("$now", Iso(DateTimeOffset.UtcNow)));
    }

    public void RenameSession(string id, string title)
    {
        if (string.IsNullOrWhiteSpace(title)) throw new ArgumentException("Title is required.", nameof(title));
        using var c = Open();
        Exec(c, "UPDATE sessions SET title=$t, updated_at=$now WHERE id=$id", ("$id", id), ("$t", title.Trim()), ("$now", Iso(DateTimeOffset.UtcNow)));
    }

    public IReadOnlyList<Session> ListSessions()
    {
        using var c = Open();
        return Query(c, "SELECT * FROM sessions ORDER BY started_at DESC", ReadSession);
    }

    public Session? GetSession(string id)
    {
        using var c = Open();
        return Query(c, "SELECT * FROM sessions WHERE id=$id", ReadSession, ("$id", id)).FirstOrDefault();
    }

    /// <summary>Deletes the session row (speakers, segments, notes cascade) and its audio folder.</summary>
    public void DeleteSession(string id)
    {
        var s = GetSession(id);
        using (var c = Open()) Exec(c, "DELETE FROM sessions WHERE id=$id", ("$id", id));
        if (s is not null && Directory.Exists(s.AudioDir)) Directory.Delete(s.AudioDir, recursive: true);
    }

    // ---------- transcript ----------

    /// <summary>
    /// Replaces the machine transcript of a session. Speakers are upserted by (source, label), so names
    /// the user already gave them survive re-transcription (same rule as the original app).
    /// </summary>
    public void ReplaceSegments(string sessionId, IEnumerable<NewSegment> segments)
    {
        using var c = Open();
        using var tx = c.BeginTransaction();
        Exec(c, "DELETE FROM transcript_segments WHERE session_id=$id", ("$id", sessionId));
        var speakerIds = new Dictionary<(AudioSource, string), long>();
        foreach (var seg in segments.OrderBy(s => s.StartMs))
        {
            if (string.IsNullOrWhiteSpace(seg.Text)) continue;
            var key = (seg.Source, seg.SpeakerLabel);
            if (!speakerIds.TryGetValue(key, out var speakerId))
            {
                Exec(c, """
                    INSERT INTO speakers(session_id, display_name, source, model_label) VALUES ($s, $l, $src, $l)
                    ON CONFLICT(session_id, source, model_label) DO NOTHING
                    """, ("$s", sessionId), ("$l", seg.SpeakerLabel), ("$src", Enc(seg.Source)));
                speakerId = Scalar<long>(c, "SELECT id FROM speakers WHERE session_id=$s AND source=$src AND model_label=$l",
                    ("$s", sessionId), ("$l", seg.SpeakerLabel), ("$src", Enc(seg.Source)));
                speakerIds[key] = speakerId;
            }
            Exec(c, """
                INSERT INTO transcript_segments(session_id, start_ms, end_ms, speaker_id, source, text, original_text, confidence)
                VALUES ($s, $start, $end, $spk, $src, $t, $t, $conf)
                """, ("$s", sessionId), ("$start", seg.StartMs), ("$end", seg.EndMs), ("$spk", speakerId), ("$src", Enc(seg.Source)),
                ("$t", seg.Text.Trim()), ("$conf", seg.Confidence));
        }
        tx.Commit();
    }

    public IReadOnlyList<TranscriptSegment> GetSegments(string sessionId)
    {
        using var c = Open();
        return Query(c, """
            SELECT t.*, sp.display_name FROM transcript_segments t
            LEFT JOIN speakers sp ON sp.id = t.speaker_id
            WHERE t.session_id=$id ORDER BY t.start_ms, t.id
            """, r => new TranscriptSegment(
                r.GetInt64(r.GetOrdinal("id")), r.GetString(r.GetOrdinal("session_id")),
                r.GetInt64(r.GetOrdinal("start_ms")), r.GetInt64(r.GetOrdinal("end_ms")),
                NullableLong(r, "speaker_id"), NullableString(r, "display_name"),
                Dec<AudioSource>(r.GetString(r.GetOrdinal("source"))),
                r.GetString(r.GetOrdinal("text")), r.GetString(r.GetOrdinal("original_text")),
                r.IsDBNull(r.GetOrdinal("confidence")) ? null : r.GetDouble(r.GetOrdinal("confidence")),
                r.GetInt64(r.GetOrdinal("edited")) != 0), ("$id", sessionId));
    }

    public void EditSegment(long segmentId, string text)
    {
        using var c = Open();
        Exec(c, "UPDATE transcript_segments SET text=$t, edited=1 WHERE id=$id", ("$id", segmentId), ("$t", text.Trim()));
    }

    public IReadOnlyList<Speaker> GetSpeakers(string sessionId)
    {
        using var c = Open();
        return Query(c, "SELECT * FROM speakers WHERE session_id=$id ORDER BY id", r => new Speaker(
            r.GetInt64(r.GetOrdinal("id")), r.GetString(r.GetOrdinal("session_id")), r.GetString(r.GetOrdinal("display_name")),
            Dec<AudioSource>(r.GetString(r.GetOrdinal("source"))), r.GetString(r.GetOrdinal("model_label")),
            r.GetInt64(r.GetOrdinal("renamed")) != 0), ("$id", sessionId));
    }

    public void RenameSpeaker(long speakerId, string name)
    {
        if (string.IsNullOrWhiteSpace(name)) throw new ArgumentException("Name is required.", nameof(name));
        using var c = Open();
        Exec(c, "UPDATE speakers SET display_name=$n, renamed=1 WHERE id=$id", ("$id", speakerId), ("$n", name.Trim()));
    }

    /// <summary>Full-text search across all transcripts. Each word is matched as a prefix.</summary>
    public IReadOnlyList<SearchHit> Search(string query, int limit = 50)
    {
        var fts = ToFtsQuery(query);
        if (fts.Length == 0) return [];
        using var c = Open();
        return Query(c, """
            SELECT t.session_id, s.title, t.id, t.start_ms,
                   snippet(segments_fts, 0, '[', ']', '…', 12) AS snip
            FROM segments_fts
            JOIN transcript_segments t ON t.id = segments_fts.rowid
            JOIN sessions s ON s.id = t.session_id
            WHERE segments_fts MATCH $q
            ORDER BY rank LIMIT $limit
            """, r => new SearchHit(r.GetString(0), r.GetString(1), r.GetInt64(2), r.GetInt64(3), r.GetString(4)),
            ("$q", fts), ("$limit", limit));
    }

    /// <summary>Turns user input into a safe FTS5 query: quoted prefix terms, so operators in the input are inert.</summary>
    public static string ToFtsQuery(string input) =>
        string.Join(' ', (input ?? "")
            .Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)
            .Select(w => new string(w.Where(ch => char.IsLetterOrDigit(ch) || ch == '\'').ToArray()))
            .Where(w => w.Length > 0)
            .Select(w => "\"" + w.Replace("\"", "") + "\"*"));

    // ---------- notes ----------

    public void SaveNotes(string sessionId, StructuredNotes notes, string model)
    {
        using var c = Open();
        var now = Iso(DateTimeOffset.UtcNow);
        Exec(c, """
            INSERT INTO notes(session_id, content_json, content_md, model, generated_at, edited, updated_at)
            VALUES ($id, $json, $md, $model, $now, 0, $now)
            ON CONFLICT(session_id) DO UPDATE SET content_json=excluded.content_json, content_md=excluded.content_md,
              model=excluded.model, generated_at=excluded.generated_at, edited=0, updated_at=excluded.updated_at
            """, ("$id", sessionId), ("$json", notes.ToJson()), ("$md", notes.ToMarkdown()), ("$model", model), ("$now", now));
    }

    /// <summary>Saves notes the user edited by hand (Markdown only; the structured JSON is kept as generated).</summary>
    public void SaveEditedNotes(string sessionId, string markdown)
    {
        using var c = Open();
        var now = Iso(DateTimeOffset.UtcNow);
        Exec(c, """
            INSERT INTO notes(session_id, content_md, edited, updated_at) VALUES ($id, $md, 1, $now)
            ON CONFLICT(session_id) DO UPDATE SET content_md=excluded.content_md, edited=1, updated_at=excluded.updated_at
            """, ("$id", sessionId), ("$md", markdown), ("$now", now));
    }

    public (string Markdown, StructuredNotes? Structured, string? Model, bool Edited)? GetNotes(string sessionId)
    {
        using var c = Open();
        return Query(c, "SELECT content_md, content_json, model, edited FROM notes WHERE session_id=$id",
            r => (r.GetString(0), r.IsDBNull(1) ? null : StructuredNotes.TryParse(r.GetString(1)), r.IsDBNull(2) ? null : r.GetString(2), r.GetInt64(3) != 0),
            ("$id", sessionId)).Select(x => ((string, StructuredNotes?, string?, bool)?)x).FirstOrDefault();
    }

    // ---------- settings ----------

    public string? GetSetting(string key)
    {
        using var c = Open();
        return Query(c, "SELECT value FROM settings WHERE key=$k", r => r.GetString(0), ("$k", key)).FirstOrDefault();
    }

    public void SetSetting(string key, string value)
    {
        using var c = Open();
        Exec(c, "INSERT INTO settings(key, value) VALUES ($k, $v) ON CONFLICT(key) DO UPDATE SET value=excluded.value", ("$k", key), ("$v", value));
    }

    // ---------- helpers ----------

    private static Session ReadSession(SqliteDataReader r) => new(
        r.GetString(r.GetOrdinal("id")), r.GetString(r.GetOrdinal("title")),
        DateTimeOffset.Parse(r.GetString(r.GetOrdinal("started_at")), CultureInfo.InvariantCulture),
        NullableString(r, "ended_at") is { } e ? DateTimeOffset.Parse(e, CultureInfo.InvariantCulture) : null,
        r.GetInt64(r.GetOrdinal("duration_ms")),
        Dec<SessionStatus>(r.GetString(r.GetOrdinal("status"))),
        Dec<ProcessingStatus>(r.GetString(r.GetOrdinal("processing_status"))),
        NullableString(r, "processing_error"),
        r.GetString(r.GetOrdinal("audio_dir")),
        NullableString(r, "language"));

    private static string? NullableString(SqliteDataReader r, string col) { var i = r.GetOrdinal(col); return r.IsDBNull(i) ? null : r.GetString(i); }
    private static long? NullableLong(SqliteDataReader r, string col) { var i = r.GetOrdinal(col); return r.IsDBNull(i) ? null : r.GetInt64(i); }

    internal static string Iso(DateTimeOffset t) => t.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture);
    internal static string Enc<T>(T value) where T : struct, Enum => value.ToString().ToLowerInvariant();
    internal static T Dec<T>(string value) where T : struct, Enum => Enum.Parse<T>(value, ignoreCase: true);

    private static void Bind(SqliteCommand cmd, (string Name, object? Value)[] ps)
    {
        foreach (var (n, v) in ps) cmd.Parameters.AddWithValue(n, v ?? DBNull.Value);
    }

    internal static int Exec(SqliteConnection c, string sql, params (string, object?)[] ps)
    {
        using var cmd = c.CreateCommand();
        cmd.CommandText = sql;
        Bind(cmd, ps);
        return cmd.ExecuteNonQuery();
    }

    private static T Scalar<T>(SqliteConnection c, string sql, params (string, object?)[] ps)
    {
        using var cmd = c.CreateCommand();
        cmd.CommandText = sql;
        Bind(cmd, ps);
        return (T)Convert.ChangeType(cmd.ExecuteScalar()!, typeof(T), CultureInfo.InvariantCulture);
    }

    private static List<T> Query<T>(SqliteConnection c, string sql, Func<SqliteDataReader, T> map, params (string, object?)[] ps)
    {
        using var cmd = c.CreateCommand();
        cmd.CommandText = sql;
        Bind(cmd, ps);
        using var r = cmd.ExecuteReader();
        var list = new List<T>();
        while (r.Read()) list.Add(map(r));
        return list;
    }
}
