using Boom.Formats.Wiiu;
using System.IO.Compression;
using Boom.Titles.Collections;
using static System.Buffers.Binary.BinaryPrimitives;

namespace Boom.Titles.Assets;

internal sealed partial class LyricFont
{
    private readonly record struct Glyph(ReadOnlyMemory<byte> Shape, int Advance);
    private const string STREAM = "/content/Sonic_Crytek/global_textures.wiiu.stream", MOVIE = "libs/ui/fonts/fonts_en.gfx";
    private const string INVALID = "Unsupported heading font.";
    private const int LIMIT = 8 * 1024 * 1024, HEADER = 8, LENGTH = 4, RECT_BITS = 5, BYTE_BITS = 8;
    private const int FRAME_INFO = 4, RECT_FIELDS = 4, RECT_SHIFT = 3, MAX_TAGS = 512;
    private const int SIZE_BITS = 6, LONG_SIZE = 63, FONT_TAG = 75, END = 0;
    private const int ORIGIN = 0, FLAGS = 2, NAME_LENGTH = 4, NAME = 5, LAYOUT_WIDE = 140;
    private const int LINE_METRICS = 6, MAX_SHAPE = 8192, MAX_ADVANCE = 30720;
    private const int WORD_BYTES = sizeof(ushort), OFFSET_BYTES = sizeof(int), EOF = -1;
    private static readonly byte[] SIGNATURE = "CFX"u8.ToArray();
    private const char FIRST = ' ', LAST = '~';
    private static readonly byte[] FACE = "IwataKabelHybrid\0"u8.ToArray();
    private readonly Dictionary<char, Glyph> _letters = [];

    internal static LyricFont? Load(GameDisc disc) => Read(() =>
    {
        var pack = disc.Find(STREAM);
        if (pack.Bytes is <= ORIGIN or > LIMIT) return null;

        var entry = CryStream.DefaultAssets(pack).FirstOrDefault(asset => asset.Name == MOVIE);
        if (entry == null || entry.Size is <= HEADER or > LIMIT) return null;

        return entry.Decode();
    });

    internal static LyricFont? Read(Func<byte[]?> load)
    {
        try { return load() is { } movie ? _Decode(movie) : null; }
        catch (Exception ex) when (ex is IOException or InvalidDataException or InvalidOperationException or
            ArgumentException or OverflowException or UnauthorizedAccessException) { return null; }
    }

    private static LyricFont? _Decode(byte[] movie)
    {
        if (movie.Length is <= HEADER or > LIMIT || !movie.AsSpan().StartsWith(SIGNATURE)) return null;

        var length = ReadInt32LittleEndian(movie.AsSpan(LENGTH));
        if (length is <= HEADER or > LIMIT) return null;

        using var source = new MemoryStream(movie, HEADER, movie.Length - HEADER);
        using var compressed = new ZLibStream(source, CompressionMode.Decompress);
        var decoded = new byte[length - HEADER];
        compressed.ReadExactly(decoded);
        if (compressed.ReadByte() != EOF) return null;

        var tags = new CryCursor(decoded);
        var bits = RECT_BITS + RECT_FIELDS * BitHelper.ShiftRight(decoded[ORIGIN], RECT_SHIFT);
        tags.Take((bits + BYTE_BITS - 1) / BYTE_BITS + FRAME_INFO);
        LyricFont? result = null;
        Sequence.Repeat(MAX_TAGS, () =>
        {
            var header = ReadUInt16LittleEndian(tags.Take(WORD_BYTES).Span);
            var type = BitHelper.ShiftRight(header, SIZE_BITS);
            if (type == END) return false;

            int size = BitHelper.Mask(header, LONG_SIZE);
            var tag = tags.Take(size == LONG_SIZE ? ReadInt32LittleEndian(tags.Take(OFFSET_BYTES).Span) : size);
            if (type != FONT_TAG || !_Matches(tag.Span)) return true;

            result = new LyricFont(tag[(NAME + FACE.Length)..]);
            return false;
        });
        return result;
    }

    private static bool _Matches(ReadOnlySpan<byte> tag) =>
        tag.Length >= NAME + FACE.Length && BitHelper.Mask(tag[FLAGS], LAYOUT_WIDE) == LAYOUT_WIDE &&
        tag[NAME_LENGTH] == FACE.Length && tag[NAME..].StartsWith(FACE);

    private LyricFont(ReadOnlyMemory<byte> tag)
    {
        int count = ReadUInt16LittleEndian(tag.Span);
        var table = tag[WORD_BYTES..];
        int Offset(int i) => ReadInt32LittleEndian(table.Span[(i * OFFSET_BYTES)..]);
        var codes = Offset(count);
        var advances = checked(codes + count * WORD_BYTES + LINE_METRICS);
        if (count == ORIGIN || codes < (count + 1) * OFFSET_BYTES || advances > table.Length - count * WORD_BYTES)
            throw new InvalidDataException(INVALID);

        Sequence.Range(count, i =>
        {
            var letter = (char)ReadUInt16LittleEndian(table.Span[(codes + i * WORD_BYTES)..]);
            if (letter is < FIRST or > LAST) return;

            var start = Offset(i);
            var end = Offset(i + 1);
            var advance = (int)ReadInt16LittleEndian(table.Span[(advances + i * WORD_BYTES)..]);
            if (start < (count + 1) * OFFSET_BYTES || end > codes || end < start || end - start > MAX_SHAPE ||
                advance is <= ORIGIN or > MAX_ADVANCE || !_letters.TryAdd(letter, new(table[start..end].ToArray(), advance)))
                throw new InvalidDataException(INVALID);
        });
    }
}
