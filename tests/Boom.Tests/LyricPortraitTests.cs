using System.Buffers.Binary;
using Boom.Launcher;
using Boom.Wiiu;
using static Boom.Tests.Check;

namespace Boom.Tests;

internal static class LyricPortraitTests
{
    internal const uint SONIC = 0xff0044de, TAILS = 0xffffbb00;
    private const uint KNUCKLES = 0xffcf2021, AMY = 0xffff55ab;
    private const int START = 0, WIDTH = 1024, HEIGHT = 512, HEADER = 128, ROW = WIDTH * sizeof(uint);
    private const int BYTES = HEADER + ROW * HEIGHT, PREFIX = 16, SIZE = 4;
    private static readonly byte[] MAGIC = "DDS "u8.ToArray();
    private static readonly byte[] NAME = "libs/ui/gfx/synergyhud_i1.dds\0"u8.ToArray();

    internal static uint Center(WindowIcon icon)
    {
        const int middle = WindowIcon.SIDE / 2;
        return icon.Pixels[middle * WindowIcon.SIDE + middle];
    }

    private static byte[] _Stream()
    {
        const int width = 16, height = 12, pitch = 20, format = 80, depth = 88, red = 92, alpha = 104;
        const uint rgba = 0x41, bits = 32, redMask = 0x00ff0000, alphaMask = 0xff000000;
        var offset = PREFIX + NAME.Length;
        var data = new byte[offset + BYTES];
        BinaryPrimitives.WriteInt32BigEndian(data.AsSpan(SIZE), BYTES);
        NAME.CopyTo(data, PREFIX);
        MAGIC.CopyTo(data, offset);
        void Write(int index, uint value) => BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(offset + index), value);
        Write(width, WIDTH);
        Write(height, HEIGHT);
        Write(pitch, ROW);
        Write(format, rgba);
        Write(depth, bits);
        Write(red, redMask);
        Write(alpha, alphaMask);
        const int sonic = 432, tails = 534, knuckles = 920, amy = 681, top = 49, left = 163, right = 173;
        Write(HEADER + left * ROW + sonic * SIZE, SONIC);
        Write(HEADER + right * ROW + tails * SIZE, TAILS);
        Write(HEADER + top * ROW + knuckles * SIZE, KNUCKLES);
        Write(HEADER + top * ROW + amy * SIZE, AMY);
        return data;
    }

    internal static void Load(LyricPortraits.Reader reader)
    {
        const int split = 29, next = 991;
        var bytes = _Stream();
        Equal(false, reader.Read(START, bytes.AsSpan(START, split)));
        Equal(false, reader.Read(split, bytes.AsSpan(split, next - split)));
        Equal(true, reader.Read(next, bytes.AsSpan(next)));
    }

    internal static void LevelPortraits()
    {
        LyricPortraits? icons = null;
        Load(new(value => icons = value));
        Equal(SONIC, Center(icons!.Sonic));
        Equal(TAILS, Center(icons.Tails));
        Equal(KNUCKLES, Center(icons.Knuckles));
        Equal(AMY, Center(icons.Amy));

        icons = null;
        var reader = new LyricPortraits.Reader(value => icons = value);
        var bytes = _Stream();
        const int split = 120, gap = 2, invalid = 1;
        Equal(false, reader.Read(START, bytes.AsSpan(START, split)));
        Equal(false, reader.Read(split + gap, bytes.AsSpan(split)));
        bytes[PREFIX + NAME.Length] = invalid;
        Equal(true, reader.Read(START, bytes));
        BinaryPrimitives.WriteInt32BigEndian(bytes, invalid);
        Equal(true, reader.Read(START, bytes));
        Equal(true, icons == null);
    }
}
