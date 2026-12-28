using Boom.Formats.Wiiu;
using Boom.Titles.Collections;

namespace Boom.Titles.Assets;

internal static class CryStream
{
    private const short DEFAULT_VARIANT = 0;
    private const int FIRST_ENTRY = 0;
    private const int START = 0;
    private const int CONTENT_HASH_BYTES = sizeof(uint);
    public static IEnumerable<CryEntry> DefaultAssets(DiscAsset archive) => Open(archive)
        .GroupBy(e => e.Name, StringComparer.OrdinalIgnoreCase).Select(group => group.FirstOrDefault(e => e.Variant < DEFAULT_VARIANT) ?? group.First());

    private const int HEADER_BYTES = 4;
    private static readonly byte[] MAGIC = "strm"u8.ToArray();

    public static CryEntry[] Open(DiscAsset asset)
    {
        using var stream = new MemoryStream(checked((int)asset.Bytes));
        asset.Copy(stream);
        var cursor = new CryCursor(stream.GetBuffer().AsMemory(FIRST_ENTRY, checked((int)stream.Length)));
        if (!cursor.Take(HEADER_BYTES).Span.SequenceEqual(MAGIC))
            throw new InvalidDataException($"Missing stream header for {asset.Path}");

        return Sequence.Unfold<CryEntry>(checked((int)stream.Length), () =>
        {
            if (cursor.End)
                return (false, null!);

            var packed = cursor.BigEndian();
            var raw = cursor.BigEndian();
            cursor.Take(CONTENT_HASH_BYTES);
            var variant = unchecked((short)cursor.BigEndian());
            if (packed < START || raw < START)
                throw new InvalidDataException("Negative archive entry size");

            var name = cursor.Text();
            var compressed = packed > START;
            return (true, new(name, raw, cursor.Take(compressed ? packed : raw), compressed, variant));
        }).ToArray();
    }
}
