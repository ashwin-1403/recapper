using Microsoft.Data.Sqlite;

namespace Desklist.Core.Storage;

/// <summary>
/// Forward-only schema migrations tracked with <c>PRAGMA user_version</c>.
/// Never edit a shipped migration; append a new one.
/// </summary>
internal static class Migrations
{
    private static readonly string[] Steps =
    [
        // 1: initial schema (same tables as the original Desklist app)
        """
        CREATE TABLE sessions (
            id TEXT PRIMARY KEY,
            title TEXT NOT NULL,
            started_at TEXT NOT NULL,
            ended_at TEXT,
            duration_ms INTEGER NOT NULL DEFAULT 0,
            status TEXT NOT NULL,
            processing_status TEXT NOT NULL DEFAULT 'none',
            processing_error TEXT,
            audio_dir TEXT NOT NULL,
            language TEXT,
            created_at TEXT NOT NULL,
            updated_at TEXT NOT NULL
        );
        CREATE INDEX idx_sessions_started ON sessions(started_at DESC);

        CREATE TABLE speakers (
            id INTEGER PRIMARY KEY AUTOINCREMENT,
            session_id TEXT NOT NULL REFERENCES sessions(id) ON DELETE CASCADE,
            display_name TEXT NOT NULL,
            source TEXT NOT NULL,
            model_label TEXT NOT NULL,
            renamed INTEGER NOT NULL DEFAULT 0,
            UNIQUE(session_id, source, model_label)
        );

        CREATE TABLE transcript_segments (
            id INTEGER PRIMARY KEY AUTOINCREMENT,
            session_id TEXT NOT NULL REFERENCES sessions(id) ON DELETE CASCADE,
            start_ms INTEGER NOT NULL,
            end_ms INTEGER NOT NULL,
            speaker_id INTEGER REFERENCES speakers(id) ON DELETE SET NULL,
            source TEXT NOT NULL,
            text TEXT NOT NULL,
            original_text TEXT NOT NULL,
            confidence REAL,
            edited INTEGER NOT NULL DEFAULT 0
        );
        CREATE INDEX idx_segments_session ON transcript_segments(session_id, start_ms);

        CREATE TABLE notes (
            session_id TEXT PRIMARY KEY REFERENCES sessions(id) ON DELETE CASCADE,
            content_json TEXT,
            content_md TEXT NOT NULL,
            model TEXT,
            generated_at TEXT,
            edited INTEGER NOT NULL DEFAULT 0,
            updated_at TEXT NOT NULL
        );

        CREATE TABLE settings (key TEXT PRIMARY KEY, value TEXT NOT NULL);

        CREATE VIRTUAL TABLE segments_fts USING fts5(text, content='transcript_segments', content_rowid='id');
        CREATE TRIGGER segments_ai AFTER INSERT ON transcript_segments BEGIN
            INSERT INTO segments_fts(rowid, text) VALUES (new.id, new.text);
        END;
        CREATE TRIGGER segments_ad AFTER DELETE ON transcript_segments BEGIN
            INSERT INTO segments_fts(segments_fts, rowid, text) VALUES ('delete', old.id, old.text);
        END;
        CREATE TRIGGER segments_au AFTER UPDATE OF text ON transcript_segments BEGIN
            INSERT INTO segments_fts(segments_fts, rowid, text) VALUES ('delete', old.id, old.text);
            INSERT INTO segments_fts(rowid, text) VALUES (new.id, new.text);
        END;
        """,
    ];

    public static int Latest => Steps.Length;

    public static void Run(SqliteConnection c)
    {
        using var get = c.CreateCommand();
        get.CommandText = "PRAGMA user_version";
        var version = Convert.ToInt32(get.ExecuteScalar());
        for (int v = version; v < Steps.Length; v++)
        {
            using var tx = c.BeginTransaction();
            DesklistStore.Exec(c, Steps[v]);
            DesklistStore.Exec(c, $"PRAGMA user_version = {v + 1}");
            tx.Commit();
        }
    }
}
