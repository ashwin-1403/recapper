namespace Desklist.Core.Recording;

/// <summary>Active recording time: wall time minus pauses. The clock source is injectable for tests.</summary>
public sealed class SessionClock(Func<TimeSpan> now)
{
    private readonly Lock _gate = new();
    private TimeSpan _startedAt, _pausedAt, _pausedTotal;
    private bool _running, _paused;

    public SessionClock() : this(StopwatchNow()) { }

    private static Func<TimeSpan> StopwatchNow()
    {
        var sw = System.Diagnostics.Stopwatch.StartNew();
        return () => sw.Elapsed;
    }

    public bool IsPaused { get { lock (_gate) return _paused; } }

    public void Start() { lock (_gate) { _startedAt = now(); _pausedTotal = TimeSpan.Zero; _running = true; _paused = false; } }

    public void Pause() { lock (_gate) { if (_running && !_paused) { _paused = true; _pausedAt = now(); } } }

    public void Resume() { lock (_gate) { if (_paused) { _pausedTotal += now() - _pausedAt; _paused = false; } } }

    public TimeSpan Elapsed
    {
        get
        {
            lock (_gate)
            {
                if (!_running) return TimeSpan.Zero;
                var end = _paused ? _pausedAt : now();
                return end - _startedAt - _pausedTotal;
            }
        }
    }
}

/// <summary>
/// Keeps a track aligned to the session clock. Windows loopback capture delivers nothing while the
/// computer is silent, so without this the system track would drift ahead of the mic track.
/// Gaps longer than the tolerance are filled with silence, and <see cref="PadTo"/> evens out the ends.
/// </summary>
public sealed class TrackAligner(int sampleRate, int gapToleranceMs = 120)
{
    public long FramesWritten { get; private set; }

    /// <summary>Silent frames to write before a chunk that started at <paramref name="chunkStart"/> (active time).</summary>
    public long SilenceBefore(TimeSpan chunkStart)
    {
        long expected = (long)(chunkStart.TotalSeconds * sampleRate);
        long gap = expected - FramesWritten;
        return gap > (long)gapToleranceMs * sampleRate / 1000 ? gap : 0;
    }

    public void Advance(long frames) => FramesWritten += frames;

    /// <summary>Frames of silence needed so the track is exactly <paramref name="sessionLength"/> long.</summary>
    public long PadTo(TimeSpan sessionLength) => Math.Max(0, (long)(sessionLength.TotalSeconds * sampleRate) - FramesWritten);
}
