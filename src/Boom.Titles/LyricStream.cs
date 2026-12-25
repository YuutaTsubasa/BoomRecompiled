using System.Runtime.InteropServices;
using Boom.Titles.Assets;

namespace Boom.Titles;

// One bounded pipe per RoL scene. A complete looping music clip precedes
// the continuous full-range IYUV stream. The renderer controls backpressure.
public static class LyricStream
{
    private const uint Magic = 0x314C4F52; // ROL1
    private const int Channels = 2, MaxFrames = 8192 * 1024;
    private const int Warmup = 5;

    public static void Write(Stream output, ITitleSource files, Func<ReadOnlyMemory<byte>, short[]> decode,
        int width, int height, int rate, int divisor, Action<byte[]> readFrame)
    {
        PcmClip? music = null;
        try { music = TitleTheme.Lyric(files, decode); }
        catch (Exception ex) { Console.Error.WriteLine("RoL music: " + ex.Message); }
        WriteHeader(output, width, height, rate, divisor, music);

        // Initial frames can include JIT work that exceeds a frame interval.
        var frames = new byte[Warmup][];
        for (int i = 0; i < frames.Length; i++)
        {
            frames[i] = new byte[checked(width * height * 3 / 2)];
            readFrame(frames[i]);
        }

        // Decode on the guest thread while the preceding frame drains to the
        // picker. Never reuse a buffer until its write has finished.
        var spare = new byte[frames[0].Length];
        for (int i = 0; ; i = (i + 1) % frames.Length)
        {
            var frame = frames[i];
            var write = Task.Run(() => output.Write(frame));
            readFrame(spare);
            write.GetAwaiter().GetResult();
            frames[i] = spare;
            spare = frame;
        }
    }

    internal static void WriteHeader(Stream output, int width, int height, int rate, int divisor, PcmClip? music)
    {
        using var writer = new BinaryWriter(output, System.Text.Encoding.UTF8, leaveOpen: true);
        writer.Write(Magic);
        writer.Write(width);
        writer.Write(height);
        writer.Write(rate);
        writer.Write(divisor);

        if (music is { } clip)
        {
            writer.Write(clip.Samples.Length / Channels);
            writer.Write(clip.Rate);
            writer.Write(clip.LoopStart);
            writer.Write(clip.LoopEnd ?? clip.Samples.Length / Channels);
            output.Write(MemoryMarshal.AsBytes(clip.Samples.AsSpan()));
        }
        else writer.Write(0);
    }

    internal static (int Width, int Height, double FrameSeconds, PcmClip? Music) ReadHeader(Stream stream)
    {
        using var reader = new BinaryReader(stream, System.Text.Encoding.UTF8, leaveOpen: true);
        if (reader.ReadUInt32() != Magic) throw new InvalidDataException("Invalid RoL title stream.");
        int width = reader.ReadInt32(), height = reader.ReadInt32();
        int rate = reader.ReadInt32(), divisor = reader.ReadInt32();
        if (width is <= 0 or > 4096 || height is <= 0 or > 4096 || (width | height) % 2 != 0 ||
            rate <= 0 || divisor <= 0)
            throw new InvalidDataException("Invalid RoL video format.");

        int frames = reader.ReadInt32();
        if (frames == 0) return (width, height, (double)divisor / rate, null);
        int hz = reader.ReadInt32(), start = reader.ReadInt32(), end = reader.ReadInt32();
        if (frames is < 0 or > MaxFrames || hz is <= 0 or > 192000 || start < 0 || end <= start || end > frames)
            throw new InvalidDataException("Invalid RoL music format.");

        var samples = new short[frames * Channels];
        stream.ReadExactly(MemoryMarshal.AsBytes(samples.AsSpan()));
        return (width, height, (double)divisor / rate, new PcmClip(hz, Channels, samples, start, end));
    }
}
