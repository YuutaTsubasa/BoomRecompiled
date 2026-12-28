using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text.Json;

namespace Boom.Formats.Wiiu;

public readonly record struct TitleImage(uint DataStart, uint Sda, uint Sda2, RpxImport[] Imports,
    Dictionary<string, uint> Symbols)
{
    private const int MAX_METADATA = 1024 * 1024, MAX_DATA = 32 * 1024 * 1024;
    private const int HASH_SIZE = SHA256.HashSizeInBytes, LENGTH_BYTES = sizeof(int);
    private const int FILE_START = 0, MIN_METADATA = 1;
    private const string SDA = "_SDA_BASE_", SDA2 = "_SDA2_BASE_";
    private const string VIDEO_PREFIX = "Bink", AUDIO_PREFIX = "HCADecoder_";
    private const string CACHE_SUFFIX = ".title", TEMP_SEPARATOR = ".", GUID_FORMAT = "N";
    private static readonly byte[] MAGIC = "ROLTITLE1"u8.ToArray();

    public static TitleImage Prepare(string path, byte[] rpx, RpxImage image)
    {
        var symbols = image.Rpl.Symbols()
            .Where(s => s.Name is SDA or SDA2 || s.Name.StartsWith(VIDEO_PREFIX, StringComparison.Ordinal)
                || s.Name.StartsWith(AUDIO_PREFIX, StringComparison.Ordinal))
            .DistinctBy(s => s.Name, StringComparer.Ordinal)
            .ToDictionary(s => s.Name, s => s.Value, StringComparer.Ordinal);
        var info = new TitleImage(image.DataStart, symbols.GetValueOrDefault(SDA),
            symbols.GetValueOrDefault(SDA2), image.Imports.Values.ToArray(), symbols);
        try { info._Save(path, rpx, image.Data); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Console.Error.WriteLine("Cannot save optional title cache: " + ex.Message);
        }

        return info;
    }

    private void _Save(string path, byte[] rpx, byte[] data)
    {
        var metadata = JsonSerializer.SerializeToUtf8Bytes(this);
        var cache = path + CACHE_SUFFIX;
        var temp = cache + TEMP_SEPARATOR + Guid.NewGuid().ToString(GUID_FORMAT);
        try
        {
            using (var stream = File.Create(temp))
            using (var writer = new BinaryWriter(stream))
            {
                writer.Write(MAGIC);
                writer.Write(SHA256.HashData(rpx));
                writer.Write(metadata.Length);
                writer.Write(metadata);
                writer.Write(data);
                writer.Flush();
                stream.Position = FILE_START;
                var digest = SHA256.HashData(stream);
                writer.Write(digest);
            }

            File.Move(temp, cache, overwrite: true);
        }
        finally { File.Delete(temp); }
    }

    public static (TitleImage Info, ReadOnlyMemory<byte> Data) Load(string path)
    {
        var cache = path + CACHE_SUFFIX;
        using var file = File.OpenRead(path);
        var source = SHA256.HashData(file);
        if (File.Exists(cache) && new FileInfo(cache).Length <= MAX_DATA + MAX_METADATA)
        {
            var bytes = File.ReadAllBytes(cache);
            if (_TryRead(bytes, source) is { } hit) return hit;
        }

        file.Position = FILE_START;
        var rpx = new byte[checked((int)file.Length)];
        file.ReadExactly(rpx);
        var image = new RpxImage(new Rpl(rpx), dataOnly: true);
        return (Prepare(path, rpx, image), image.Data);
    }

    private static (TitleImage, ReadOnlyMemory<byte>)? _TryRead(byte[] bytes, byte[] source)
    {
        var start = MAGIC.Length + HASH_SIZE;
        var span = bytes.AsSpan();
        if (bytes.Length <= start + LENGTH_BYTES + HASH_SIZE || !span.StartsWith(MAGIC)
            || !span.Slice(MAGIC.Length, HASH_SIZE).SequenceEqual(source)
            || !span[^HASH_SIZE..].SequenceEqual(SHA256.HashData(span[..^HASH_SIZE]))) return null;

        var length = BinaryPrimitives.ReadInt32LittleEndian(span[start..]);
        start += LENGTH_BYTES;
        if (length is < MIN_METADATA or > MAX_METADATA || length >= bytes.Length - start - HASH_SIZE) return null;

        var data = bytes.AsMemory(start + length, bytes.Length - start - length - HASH_SIZE);
        if (data.Length > MAX_DATA) return null;

        var info = JsonSerializer.Deserialize<TitleImage?>(span.Slice(start, length));
        return info is { } metadata ? (metadata, data) : null;
    }
}
