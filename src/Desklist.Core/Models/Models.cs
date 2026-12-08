namespace Desklist.Core.Models;

/// <summary>Lifecycle of a recorded session, mirrors the recording state machine's terminal states.</summary>
public enum SessionStatus { Recording, Completed, Interrupted, Failed, Imported }

/// <summary>Background processing progress for a session (transcription + notes).</summary>
public enum ProcessingStatus { None, Queued, Transcribing, Summarizing, Done, Failed }

/// <summary>Where a piece of speech came from. Mic = the user, System = other participants.</summary>
public enum AudioSource { Mic, System, Imported }

public sealed record Session(
    string Id,
    string Title,
    DateTimeOffset StartedAt,
    DateTimeOffset? EndedAt,
    long DurationMs,
    SessionStatus Status,
    ProcessingStatus ProcessingStatus,
    string? ProcessingError,
    string AudioDir,
    string? Language)
{
    public TimeSpan Duration => TimeSpan.FromMilliseconds(DurationMs);
}

public sealed record Speaker(long Id, string SessionId, string DisplayName, AudioSource Source, string ModelLabel, bool Renamed);

/// <summary>One transcribed utterance. <see cref="OriginalText"/> keeps the machine output after user edits.</summary>
public sealed record TranscriptSegment(
    long Id,
    string SessionId,
    long StartMs,
    long EndMs,
    long? SpeakerId,
    string? SpeakerName,
    AudioSource Source,
    string Text,
    string OriginalText,
    double? Confidence,
    bool Edited);

/// <summary>A segment to insert. Speakers are resolved (upserted) by <c>(Source, SpeakerLabel)</c>.</summary>
public sealed record NewSegment(long StartMs, long EndMs, AudioSource Source, string SpeakerLabel, string Text, double? Confidence = null);

public sealed record SearchHit(string SessionId, string SessionTitle, long SegmentId, long StartMs, string Snippet);
