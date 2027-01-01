using System.Buffers.Binary;
using Boom.Formats.Wiiu;
using Boom.Launcher;

namespace Boom.Wiiu;

internal sealed class LyricPortraits(WindowIcon sonic, WindowIcon tails, WindowIcon knuckles, WindowIcon amy)
{
    internal sealed class Reader(Action<LyricPortraits> publish)
    {
        private const string NAME = "libs/ui/gfx/synergyhud_i1.dds";
        private const char TERMINATOR = '\0';
        private const int HEADER = 16, SIZE = 4, START = 0, MISSING = -1;
        private static readonly byte[] PATH = System.Text.Encoding.ASCII.GetBytes(NAME + TERMINATOR);
        private static readonly int PREFIX = HEADER + PATH.Length;
        private readonly byte[] _boundary = new byte[PREFIX + PREFIX];
        private readonly Lock _gate = new();
        private int _tail, _written;
        private long _next;
        private byte[]? _payload;
        private bool _compressed;

        internal bool Read(long position, ReadOnlySpan<byte> data)
        {
            lock (_gate) return _Read(position, data);
        }

        private bool _Read(long position, ReadOnlySpan<byte> data)
        {
            if (position != _next)
            {
                _tail = _written = START;
                _payload = null;
            }

            _next = position + data.Length;
            if (_payload == null)
            {
                var offset = _Find(data);
                if (offset == MISSING) return false;

                data = data[offset..];
            }

            int count = Math.Min(data.Length, _payload!.Length - _written);
            data[..count].CopyTo(_payload.AsSpan(_written));
            _written += count;
            if (_written < _payload.Length) return false;

            try
            {
                var atlas = _compressed ? new CryEntry(NAME, BYTES, _payload, true, START).Decode() : _payload;
                if (_Decode(atlas) is { } icons) publish(icons);
            }
            catch (Exception e) when (e is InvalidDataException or OverflowException) { }

            return true;
        }

        private int _Find(ReadOnlySpan<byte> data)
        {
            int head = Math.Min(data.Length, PREFIX);
            data[..head].CopyTo(_boundary.AsSpan(_tail));
            var joined = _boundary.AsSpan(START, _tail + head);
            var end = _Match(joined);
            if (end != MISSING) return end - _tail;

            end = _Match(data);
            if (end != MISSING) return end;

            ReadOnlySpan<byte> source = data.Length >= PREFIX ? data : joined;
            _tail = Math.Min(PREFIX - 1, source.Length);
            source[^_tail..].CopyTo(_boundary);
            return MISSING;
        }

        private int _Match(ReadOnlySpan<byte> data)
        {
            var index = data.IndexOf(PATH);
            if (index < HEADER) return MISSING;

            var header = data.Slice(index - HEADER, HEADER);
            var packed = BinaryPrimitives.ReadInt32BigEndian(header);
            if (packed is < START or > BYTES || BinaryPrimitives.ReadInt32BigEndian(header[SIZE..]) != BYTES)
                return MISSING;

            _compressed = packed > START;
            _payload = new byte[_compressed ? packed : BYTES];
            return index + PATH.Length;
        }
    }

    internal readonly WindowIcon Sonic = sonic, Tails = tails, Knuckles = knuckles, Amy = amy;
    private static readonly byte[] MAGIC = "DDS "u8.ToArray();
    private const int WIDTH = 1024, HEIGHT = 512, PIXEL = 4, STRIDE = WIDTH * PIXEL, HEADER = 128;
    private const int BYTES = HEADER + HEIGHT * STRIDE;

    private static LyricPortraits? _Decode(byte[] atlas)
    {
        const int width = 16, height = 12, pitch = 20, format = 80, depth = 88, red = 92, alpha = 104;
        const uint rgba = 0x41, bits = 32, redMask = 0x00ff0000, alphaMask = 0xff000000;
        uint Word(int offset) => BinaryPrimitives.ReadUInt32LittleEndian(atlas.AsSpan(offset));
        if (!atlas.AsSpan().StartsWith(MAGIC) || Word(width) != WIDTH || Word(height) != HEIGHT ||
            Word(pitch) != STRIDE || Word(format) != rgba || Word(depth) != bits ||
            Word(red) != redMask || Word(alpha) != alphaMask) return null;

        const int sonicX = 432, sonicY = 163, tailsX = 534, tailsY = 173;
        const int knucklesX = 920, amyX = 681, topY = 49, radius = WindowIcon.SIDE / 2;
        WindowIcon Face(int cx, int cy) => WindowIcon.Round((x, y) =>
            Word(HEADER + (cy + y - radius) * STRIDE + (cx + x - radius) * PIXEL));
        return new(Face(sonicX, sonicY), Face(tailsX, tailsY), Face(knucklesX, topY), Face(amyX, topY));
    }
}
