using System.Threading.Channels;
using Desklist.Core.Models;
using Desklist.Core.Processing;
using Desklist.Core.Storage;

namespace Desklist.Web.Services;

public enum JobKind { Transcribe, Notes, TranscribeThenNotes }

public sealed record ProcessingJob(string SessionId, JobKind Kind);

/// <summary>
/// One background worker that runs transcription and notes jobs in order, so a request never waits
/// on Whisper or the LLM and two jobs never fight over the CPU. Progress is stored on the session row.
/// </summary>
public sealed class ProcessingQueue(SessionProcessor processor, DesklistStore store, ILogger<ProcessingQueue> log) : BackgroundService
{
    private readonly Channel<ProcessingJob> _jobs = Channel.CreateUnbounded<ProcessingJob>(new() { SingleReader = true });

    public void Enqueue(ProcessingJob job)
    {
        store.SetProcessing(job.SessionId, ProcessingStatus.Queued);
        _jobs.Writer.TryWrite(job);
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await foreach (var job in _jobs.Reader.ReadAllAsync(stoppingToken))
        {
            try
            {
                if (job.Kind is JobKind.Transcribe or JobKind.TranscribeThenNotes)
                    await processor.TranscribeAsync(job.SessionId, ct: stoppingToken);
                if (job.Kind is JobKind.Notes or JobKind.TranscribeThenNotes)
                    await processor.GenerateNotesAsync(job.SessionId, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                // SessionProcessor already stored the error on the session; log for the operator.
                log.LogError(ex, "Processing job {Kind} failed for session {SessionId}", job.Kind, job.SessionId);
            }
        }
    }
}
