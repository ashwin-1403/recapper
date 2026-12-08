using Desklist.Core.Audio;
using Desklist.Core.Models;
using Whisper.net;

namespace Desklist.Core.Transcription;

public sealed record TranscribedSpan(long StartMs, long EndMs, string Text, double? Confidence);

public interface ITranscriber
{
    /// <summary>Transcribes 16 kHz mono samples.</summary>
    Task<IReadOnlyList<TranscribedSpan>> TranscribeAsync(float[] samples16kMono, string? language, CancellationToken ct = default);
}

/// <summary>Local speech-to-text with whisper.cpp through Whisper.net. Model: a ggml file such as ggml-base.en.bin.</summary>
public sealed class WhisperTranscriber : ITranscriber, IDisposable
{
    private readonly WhisperFactory _factory;

    public WhisperTranscriber(string modelPath)
    {
        if (!File.Exists(modelPath)) throw new FileNotFoundException("Whisper model not found. Download a ggml model first.", modelPath);
        _factory = WhisperFactory.FromPath(modelPath);
    }

    public async Task<IReadOnlyList<TranscribedSpan>> TranscribeAsync(float[] samples16kMono, string? language, CancellationToken ct = default)
    {
        await using var processor = _factory.CreateBuilder().WithLanguage(string.IsNullOrWhiteSpace(language) ? "auto" : language).Build();
        var spans = new List<TranscribedSpan>();
        await foreach (var r in processor.ProcessAsync(samples16kMono, ct))
        {
            var text = r.Text.Trim();
            // Whisper emits these for silence or music; they are not speech.
            if (text.Length == 0 || text is "[BLANK_AUDIO]" or "(silence)" or "[Music]") continue;
            spans.Add(new TranscribedSpan((long)r.Start.TotalMilliseconds, (long)r.End.TotalMilliseconds, text, r.Probability));
        }
        return spans;
    }

    public void Dispose() => _factory.Dispose();
}

/// <summary>
/// Turns a session folder (mic.wav = you, system.wav = everyone else) into labelled segments.
/// Tracks are transcribed separately, which is how "who said what" works without diarization.
/// </summary>
public sealed class SessionTranscriber(ITranscriber transcriber)
{
    public const string MicFile = "mic.wav";
    public const string SystemFile = "system.wav";
    public const string YouLabel = "You";
    public const string RemoteLabel = "Remote";

    public async Task<IReadOnlyList<NewSegment>> TranscribeSessionAsync(string audioDir, string? language, IProgress<string>? progress = null, CancellationToken ct = default)
    {
        var tracks = new (string File, AudioSource Source, string Label)[]
        {
            (MicFile, AudioSource.Mic, YouLabel),
            (SystemFile, AudioSource.System, RemoteLabel),
        };
        var segments = new List<NewSegment>();
        foreach (var (file, source, label) in tracks)
        {
            var path = Path.Combine(audioDir, file);
            if (!File.Exists(path) || new FileInfo(path).Length <= 44) continue;
            progress?.Report($"Transcribing {label.ToLowerInvariant()} track…");
            var samples = AudioDsp.ToWhisperInput(WavFile.Read(path));
            if (AudioDsp.RmsDb(samples) < -60) continue; // track is silent, skip it
            foreach (var s in await transcriber.TranscribeAsync(samples, language, ct))
                segments.Add(new NewSegment(s.StartMs, s.EndMs, source, label, s.Text, s.Confidence));
        }
        return segments.OrderBy(s => s.StartMs).ToList();
    }

    /// <summary>Transcribes one uploaded audio file (used by the web app).</summary>
    public async Task<IReadOnlyList<NewSegment>> TranscribeFileAsync(Stream wav, string? language, CancellationToken ct = default)
    {
        var samples = AudioDsp.ToWhisperInput(WavFile.Read(wav));
        return (await transcriber.TranscribeAsync(samples, language, ct))
            .Select(s => new NewSegment(s.StartMs, s.EndMs, AudioSource.Imported, "Speaker", s.Text, s.Confidence)).ToList();
    }
}
