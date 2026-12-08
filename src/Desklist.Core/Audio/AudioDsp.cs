namespace Desklist.Core.Audio;

/// <summary>Pure DSP helpers, no devices. Whisper needs 16 kHz mono.</summary>
public static class AudioDsp
{
    public const int WhisperSampleRate = 16_000;

    public static float[] Downmix(float[] interleaved, int channels)
    {
        if (channels <= 1) return interleaved;
        var mono = new float[interleaved.Length / channels];
        for (int f = 0; f < mono.Length; f++)
        {
            float sum = 0;
            for (int c = 0; c < channels; c++) sum += interleaved[f * channels + c];
            mono[f] = sum / channels;
        }
        return mono;
    }

    /// <summary>Linear-interpolation resampler. Good enough for speech recognition input.</summary>
    public static float[] Resample(float[] mono, int fromRate, int toRate)
    {
        if (fromRate == toRate || mono.Length == 0) return mono;
        long outLen = (long)Math.Floor((double)mono.Length * toRate / fromRate);
        var output = new float[outLen];
        double step = (double)fromRate / toRate;
        for (long i = 0; i < outLen; i++)
        {
            double pos = i * step;
            int idx = (int)pos;
            double frac = pos - idx;
            float a = mono[idx];
            float b = idx + 1 < mono.Length ? mono[idx + 1] : a;
            output[i] = (float)(a + (b - a) * frac);
        }
        return output;
    }

    public static float[] ToWhisperInput(AudioBuffer audio) => Resample(Downmix(audio.Samples, audio.Channels), audio.SampleRate, WhisperSampleRate);

    /// <summary>Mixes two mono tracks of possibly different length (for a single playback file).</summary>
    public static float[] Mix(float[] a, float[] b)
    {
        var o = new float[Math.Max(a.Length, b.Length)];
        for (int i = 0; i < o.Length; i++)
        {
            float x = i < a.Length ? a[i] : 0, y = i < b.Length ? b[i] : 0;
            o[i] = Math.Clamp((x + y) * 0.5f * 1.4f, -1f, 1f);
        }
        return o;
    }

    /// <summary>RMS level in dBFS, used for the live level meters.</summary>
    public static double RmsDb(ReadOnlySpan<float> samples)
    {
        if (samples.Length == 0) return -100;
        double sum = 0;
        foreach (var s in samples) sum += s * s;
        var rms = Math.Sqrt(sum / samples.Length);
        return rms <= 1e-5 ? -100 : 20 * Math.Log10(rms);
    }
}
