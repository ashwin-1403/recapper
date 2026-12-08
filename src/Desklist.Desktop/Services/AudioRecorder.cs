using System.IO;
using Desklist.Core.Audio;
using Desklist.Core.Recording;
using Desklist.Core.Transcription;
using NAudio.CoreAudioApi;
using NAudio.Wave;

namespace Desklist.Desktop.Services;

/// <summary>
/// Records the microphone (you) and WASAPI loopback (everyone else) into two aligned WAV files.
/// Each track is written as the device delivers it (usually 48 kHz float); conversion to 16 kHz happens at transcription time.
/// </summary>
public sealed class AudioRecorder : IDisposable
{
    private readonly RecordingStateMachine _state;
    private readonly SessionClock _clock = new();
    private Track? _mic, _system;

    public AudioRecorder(RecordingStateMachine state) => _state = state;

    /// <summary>Latest RMS level per source in dBFS, for the meters.</summary>
    public double MicLevelDb => _mic?.LevelDb ?? -100;
    public double SystemLevelDb => _system?.LevelDb ?? -100;
    public TimeSpan Elapsed => _clock.Elapsed;

    /// <summary>Starts both sources. If either fails, nothing keeps running and the error is rethrown.</summary>
    public void Start(string sessionDir)
    {
        _state.TransitionTo(RecordingState.Initializing);
        try
        {
            Directory.CreateDirectory(sessionDir);
            _clock.Start();
            _mic = new Track(new WasapiCapture(), Path.Combine(sessionDir, SessionTranscriber.MicFile), _clock);
            _system = new Track(new WasapiLoopbackCapture(), Path.Combine(sessionDir, SessionTranscriber.SystemFile), _clock);
            _mic.Start();
            _system.Start();
            _state.TransitionTo(RecordingState.Recording);
        }
        catch
        {
            DisposeTracks();
            _state.TryTransitionTo(RecordingState.Failed);
            _state.TryTransitionTo(RecordingState.Idle);
            throw;
        }
    }

    public void Pause()
    {
        _state.TransitionTo(RecordingState.Paused);
        _clock.Pause();
    }

    public void Resume()
    {
        _state.TransitionTo(RecordingState.Recording);
        _clock.Resume();
    }

    /// <summary>Stops capture, pads both tracks to the same length and closes the files. Returns the active duration.</summary>
    public TimeSpan Stop()
    {
        _state.TransitionTo(RecordingState.Finalizing);
        var length = _clock.Elapsed;
        try
        {
            _mic?.Stop(length);
            _system?.Stop(length);
            _state.TransitionTo(RecordingState.Completed);
            return length;
        }
        catch
        {
            _state.TryTransitionTo(RecordingState.Failed);
            throw;
        }
        finally
        {
            DisposeTracks();
            _state.TryTransitionTo(RecordingState.Idle);
        }
    }

    private void DisposeTracks()
    {
        _mic?.Dispose();
        _system?.Dispose();
        _mic = _system = null;
    }

    public void Dispose() => DisposeTracks();

    /// <summary>One capture device writing one WAV file, aligned to the shared session clock.</summary>
    private sealed class Track : IDisposable
    {
        private readonly IWaveIn _capture;
        private readonly WaveFileWriter _writer;
        private readonly SessionClock _clock;
        private readonly TrackAligner _aligner;
        private readonly int _blockAlign;
        private readonly Lock _gate = new();
        private readonly ManualResetEventSlim _stopped = new(false);

        public double LevelDb { get; private set; } = -100;

        public Track(IWaveIn capture, string path, SessionClock clock)
        {
            _capture = capture;
            _clock = clock;
            _writer = new WaveFileWriter(path, capture.WaveFormat);
            _blockAlign = capture.WaveFormat.BlockAlign;
            _aligner = new TrackAligner(capture.WaveFormat.SampleRate);
            _capture.DataAvailable += OnData;
            _capture.RecordingStopped += (_, _) => _stopped.Set();
        }

        public void Start() => _capture.StartRecording();

        private void OnData(object? sender, WaveInEventArgs e)
        {
            if (_clock.IsPaused || e.BytesRecorded == 0) return; // audio captured while paused is discarded
            lock (_gate)
            {
                long frames = e.BytesRecorded / _blockAlign;
                var chunkStart = _clock.Elapsed - TimeSpan.FromSeconds((double)frames / _capture.WaveFormat.SampleRate);
                WriteSilence(_aligner.SilenceBefore(chunkStart));
                _writer.Write(e.Buffer, 0, e.BytesRecorded);
                _aligner.Advance(frames);
                _writer.Flush(); // header rewritten, so a crash loses almost nothing
                if (_capture.WaveFormat.Encoding == WaveFormatEncoding.IeeeFloat)
                    LevelDb = AudioDsp.RmsDb(System.Runtime.InteropServices.MemoryMarshal.Cast<byte, float>(e.Buffer.AsSpan(0, e.BytesRecorded)));
            }
        }

        private void WriteSilence(long frames)
        {
            var zeros = new byte[Math.Min(frames, 48_000) * _blockAlign];
            while (frames > 0)
            {
                long n = Math.Min(frames, zeros.Length / _blockAlign);
                _writer.Write(zeros, 0, (int)(n * _blockAlign));
                _aligner.Advance(n);
                frames -= n;
            }
        }

        public void Stop(TimeSpan sessionLength)
        {
            _capture.StopRecording();
            _stopped.Wait(TimeSpan.FromSeconds(3));
            lock (_gate) WriteSilence(_aligner.PadTo(sessionLength));
        }

        public void Dispose()
        {
            _capture.DataAvailable -= OnData;
            _capture.Dispose();
            lock (_gate) _writer.Dispose();
            _stopped.Dispose();
        }
    }
}
