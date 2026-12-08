using Desklist.Core.Recording;

namespace Desklist.Core.Tests;

public class ClockTests
{
    private TimeSpan _now;
    private SessionClock NewClock() => new(() => _now);

    [Fact]
    public void Pauses_are_excluded_from_elapsed_time()
    {
        var clock = NewClock();
        clock.Start();
        _now += TimeSpan.FromSeconds(10);
        clock.Pause();
        _now += TimeSpan.FromSeconds(30);
        Assert.Equal(TimeSpan.FromSeconds(10), clock.Elapsed); // frozen while paused
        clock.Resume();
        _now += TimeSpan.FromSeconds(5);
        Assert.Equal(TimeSpan.FromSeconds(15), clock.Elapsed);
    }

    [Fact]
    public void Not_started_is_zero() => Assert.Equal(TimeSpan.Zero, NewClock().Elapsed);

    [Fact]
    public void Aligner_ignores_small_jitter_and_fills_real_gaps()
    {
        var a = new TrackAligner(16_000);
        a.Advance(16_000); // 1 s written
        Assert.Equal(0, a.SilenceBefore(TimeSpan.FromMilliseconds(1_100))); // 100 ms late: jitter
        Assert.Equal(16_000, a.SilenceBefore(TimeSpan.FromSeconds(2)));     // 1 s of silence missing
    }

    [Fact]
    public void Aligner_pads_the_end_to_session_length()
    {
        var a = new TrackAligner(48_000);
        a.Advance(48_000);
        Assert.Equal(96_000, a.PadTo(TimeSpan.FromSeconds(3)));
        Assert.Equal(0, a.PadTo(TimeSpan.FromSeconds(0.5)));
    }
}
