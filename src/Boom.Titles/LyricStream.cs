using System.Runtime.InteropServices;
using Boom.Formats;
using Boom.Titles.Assets;

namespace Boom.Titles;

public static class LyricStream
{
    internal const int CHROMA_SCALE = 2;
    private const int IYUV_BYTES_PER_PIXEL_PAIR = 3, PIXELS_PER_PAIR = 2, FIRST_FRAME = 0, FRAME_STEP = 1;
    private const int NO_AUDIO = 0, MAX_DIMENSION = 4096, MAX_SAMPLE_RATE = 192000;
    private const uint ROL1_MAGIC = 0x314C4F52;
    private const int CHANNELS = 2, MAX_FRAMES = 8192 * 1024;
    private const int WARMUP = 5;

    public static void Write(Stream output, ITitleSource files, Func<ReadOnlyMemory<byte>, short[]> decode,
        int width, int height, int rate, int divisor, Action<byte[]> readFrame, ModLibrary? mods = null)
    {
        PcmClip? music = null;
        try
        {
            var clip = TitleTheme.Lyric(files, decode, mods);
            if (clip.Rate is > NO_AUDIO and <= MAX_SAMPLE_RATE && clip.Channels == CHANNELS) music = clip;
        }
        catch (Exception ex) { Console.Error.WriteLine("RoL music: " + ex.Message); }

        WriteHeader(output, width, height, rate, divisor, music);

        var frameBytes = FrameBytes(width, height);
        var frames = Enumerable.Range(FIRST_FRAME, WARMUP).Select(_ => new byte[frameBytes]).ToArray();
        Array.ForEach(frames, readFrame);
        Enumerable.InfiniteSequence((long)FIRST_FRAME, (long)FRAME_STEP).Aggregate(new byte[frameBytes], (spare, index) =>
        {
            var slot = index % frames.Length;
            var frame = frames[slot];
            var write = Task.Run(() => output.Write(frame));
            readFrame(spare);
            write.GetAwaiter().GetResult();
            frames[slot] = spare;
            return frame;
        });
    }

    internal static int FrameBytes(int width, int height) => checked(width * height * IYUV_BYTES_PER_PIXEL_PAIR / PIXELS_PER_PAIR);

    internal static void WriteHeader(Stream output, int width, int height, int rate, int divisor, PcmClip? music)
    {
        using var writer = new BinaryWriter(output, System.Text.Encoding.UTF8, leaveOpen: true);
        writer.Write(ROL1_MAGIC);
        writer.Write(width);
        writer.Write(height);
        writer.Write(rate);
        writer.Write(divisor);

        if (music is { } clip)
        {
            writer.Write(clip.Samples.Length / CHANNELS);
            writer.Write(clip.Rate);
            writer.Write(clip.LoopStart);
            writer.Write(clip.LoopEnd ?? clip.Samples.Length / CHANNELS);
            output.Write(MemoryMarshal.AsBytes(clip.Samples.AsSpan()));
        }
        else writer.Write(NO_AUDIO);
    }

    internal static (int Width, int Height, double FrameSeconds, PcmClip? Music) ReadHeader(Stream stream)
    {
        using var reader = new BinaryReader(stream, System.Text.Encoding.UTF8, leaveOpen: true);
        if (reader.ReadUInt32() != ROL1_MAGIC) throw new InvalidDataException("Invalid RoL title stream.");

        int width = reader.ReadInt32(), height = reader.ReadInt32();
        int rate = reader.ReadInt32(), divisor = reader.ReadInt32();
        if (width is <= 0 or > MAX_DIMENSION || height is <= 0 or > MAX_DIMENSION ||
            !int.IsEvenInteger(width) || !int.IsEvenInteger(height) ||
            rate <= 0 || divisor <= 0)
            throw new InvalidDataException("Invalid RoL video format.");

        int frames = reader.ReadInt32();
        if (frames == NO_AUDIO) return (width, height, (double)divisor / rate, null);

        int hz = reader.ReadInt32(), start = reader.ReadInt32(), end = reader.ReadInt32();
        if (frames is < 0 or > MAX_FRAMES || hz is <= 0 or > MAX_SAMPLE_RATE || start < 0 || end <= start || end > frames)
            throw new InvalidDataException("Invalid RoL music format.");

        var samples = new short[frames * CHANNELS];
        stream.ReadExactly(MemoryMarshal.AsBytes(samples.AsSpan()));
        return (width, height, (double)divisor / rate, new PcmClip(hz, CHANNELS, samples, start, end));
    }
}
