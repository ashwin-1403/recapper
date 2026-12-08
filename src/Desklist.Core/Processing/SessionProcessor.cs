using Desklist.Core.Models;
using Desklist.Core.Notes;
using Desklist.Core.Storage;
using Desklist.Core.Transcription;

namespace Desklist.Core.Processing;

/// <summary>
/// The after-recording pipeline shared by the web and desktop apps:
/// transcribe the session's audio, then generate notes. Status and errors are written to the
/// session row so any UI can show progress and a failure never loses the recording.
/// </summary>
public sealed class SessionProcessor(DesklistStore store, INotesGenerator notes, Func<ITranscriber?> transcriberFactory)
{
    public async Task TranscribeAsync(string sessionId, IProgress<string>? progress = null, CancellationToken ct = default)
    {
        var session = store.GetSession(sessionId) ?? throw new KeyNotFoundException($"Session {sessionId} not found.");
        var transcriber = transcriberFactory()
            ?? throw new InvalidOperationException("No Whisper model is configured. Set the model path in Settings.");
        try
        {
            store.SetProcessing(sessionId, ProcessingStatus.Transcribing);
            var segments = await new SessionTranscriber(transcriber).TranscribeSessionAsync(session.AudioDir, session.Language, progress, ct);
            store.ReplaceSegments(sessionId, segments);
            store.SetProcessing(sessionId, ProcessingStatus.Done);
        }
        catch (OperationCanceledException)
        {
            store.SetProcessing(sessionId, ProcessingStatus.None);
            throw;
        }
        catch (Exception ex)
        {
            store.SetProcessing(sessionId, ProcessingStatus.Failed, ex.Message);
            throw;
        }
        finally
        {
            (transcriber as IDisposable)?.Dispose();
        }
    }

    public async Task<StructuredNotes> GenerateNotesAsync(string sessionId, CancellationToken ct = default)
    {
        var segments = store.GetSegments(sessionId);
        if (segments.Count == 0) throw new InvalidOperationException("This session has no transcript yet.");
        try
        {
            store.SetProcessing(sessionId, ProcessingStatus.Summarizing);
            var result = await notes.GenerateAsync(segments, ct);
            store.SaveNotes(sessionId, result, notes.ModelName);
            store.SetProcessing(sessionId, ProcessingStatus.Done);
            return result;
        }
        catch (OperationCanceledException)
        {
            store.SetProcessing(sessionId, ProcessingStatus.Done);
            throw;
        }
        catch (Exception ex)
        {
            store.SetProcessing(sessionId, ProcessingStatus.Failed, ex.Message);
            throw;
        }
    }
}
