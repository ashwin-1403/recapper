using System.Buffers.Binary;
using System.Text;

namespace Desklist.Core.Audio;

/// <summary>Decoded audio: interleaved float samples in [-1, 1].</summary>
public sealed record AudioBuffer(float[] Samples, int SampleRate, int Channels)
{
    public TimeSpan Duration => TimeSpan.FromSeconds((double)Samples.Length / Channels / SampleRate);
}

/// <summary>Minimal WAV reader/writer: PCM 16/24/32-bit and IEEE float 32-bit, incl. WAVE_FORMAT_EXTENSIBLE.</summary>
public static class WavFile
{
    public static AudioBuffer Read(string path)
    {
        using var fs = File.OpenRead(path);
        return Read(fs);
    }

    public static AudioBuffer Read(Stream stream)
    {
        using var r = new BinaryReader(stream, Encoding.ASCII, leaveOpen: true);
        if (new string(r.ReadChars(4)) != "RIFF") throw new InvalidDataException("Not a RIFF file.");
        r.ReadUInt32();
        if (new string(r.ReadChars(4)) != "WAVE") throw new InvalidDataException("Not a WAVE file.");

        int format = 0, channels = 0, rate = 0, bits = 0;
        while (stream.Position + 8 <= stream.Length)
        {
            var id = new string(r.ReadChars(4));
            long size = r.ReadUInt32();
            if (id == "fmt ")
            {
                format = r.ReadUInt16(); channels = r.ReadUInt16(); rate = r.ReadInt32();
                r.ReadInt32(); r.ReadUInt16(); bits = r.ReadUInt16();
                var rest = (int)size - 16;
                if (format == 0xFFFE && rest >= 10) { r.ReadBytes(8); format = r.ReadUInt16(); rest -= 10; }
                if (rest > 0) r.ReadBytes(rest);
            }
            else if (id == "data")
            {
                if (channels == 0) throw new InvalidDataException("WAV data before fmt chunk.");
                // A recording cut off by a crash can have a size of 0 or 0xFFFFFFFF: read to the end.
                long available = stream.Length - stream.Position;
                if (size == 0 || size > available) size = available;
                var bytes = r.ReadBytes((int)size);
                return new AudioBuffer(Decode(bytes, format, bits), rate, channels);
            }
            else
            {
                stream.Seek(size + (size & 1), SeekOrigin.Current);
            }
        }
        throw new InvalidDataException("WAV has no data chunk.");
    }

    private static float[] Decode(byte[] b, int format, int bits)
    {
        switch (format, bits)
        {
            case (1, 16):
            {
                var o = new float[b.Length / 2];
                for (int i = 0; i < o.Length; i++) o[i] = BinaryPrimitives.ReadInt16LittleEndian(b.AsSpan(i * 2)) / 32768f;
                return o;
            }
            case (1, 24):
            {
                var o = new float[b.Length / 3];
                for (int i = 0; i < o.Length; i++) o[i] = ((b[i * 3] << 8 | b[i * 3 + 1] << 16 | b[i * 3 + 2] << 24) >> 8) / 8388608f;
                return o;
            }
            case (1, 32):
            {
                var o = new float[b.Length / 4];
                for (int i = 0; i < o.Length; i++) o[i] = BinaryPrimitives.ReadInt32LittleEndian(b.AsSpan(i * 4)) / 2147483648f;
                return o;
            }
            case (3, 32):
            {
                var o = new float[b.Length / 4];
                for (int i = 0; i < o.Length; i++) o[i] = BinaryPrimitives.ReadSingleLittleEndian(b.AsSpan(i * 4));
                return o;
            }
            default:
                throw new NotSupportedException($"Unsupported WAV encoding: format {format}, {bits} bits.");
        }
    }

    /// <summary>Writes 16-bit PCM.</summary>
    public static void Write(Stream stream, AudioBuffer audio)
    {
        using var w = new BinaryWriter(stream, Encoding.ASCII, leaveOpen: true);
        int dataBytes = audio.Samples.Length * 2;
        w.Write("RIFF"u8); w.Write(36 + dataBytes); w.Write("WAVE"u8);
        w.Write("fmt "u8); w.Write(16); w.Write((short)1); w.Write((short)audio.Channels); w.Write(audio.SampleRate);
        w.Write(audio.SampleRate * audio.Channels * 2); w.Write((short)(audio.Channels * 2)); w.Write((short)16);
        w.Write("data"u8); w.Write(dataBytes);
        foreach (var s in audio.Samples) w.Write((short)Math.Round(Math.Clamp(s, -1f, 1f) * 32767f));
    }

    public static void Write(string path, AudioBuffer audio)
    {
        using var fs = File.Create(path);
        Write(fs, audio);
    }
}
