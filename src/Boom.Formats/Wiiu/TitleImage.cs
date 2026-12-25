using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text.Json;

namespace Boom.Formats.Wiiu;

// A local derivative of the player's RPX. The title worker needs relocated data
// and imports, but never the full code, relocation or function tables.
public sealed record TitleImage(uint DataStart, uint Sda, uint Sda2, RpxImport[] Imports,
    Dictionary<string, uint> Symbols)
{
    private static ReadOnlySpan<byte> Magic => "ROLTITLE1"u8;
    private const int MaxMetadata = 1024 * 1024, MaxData = 32 * 1024 * 1024;
    private const int HashSize = SHA256.HashSizeInBytes;

    public static TitleImage Prepare(string path, byte[] rpx, RpxImage image)
    {
        var symbols = new Dictionary<string, uint>(StringComparer.Ordinal);
        foreach (var s in image.Rpl.Symbols())
            if (s.Name.StartsWith("Bink", StringComparison.Ordinal) || s.Name.StartsWith("HCADecoder_", StringComparison.Ordinal)
                || s.Name is "_SDA_BASE_" or "_SDA2_BASE_")
                symbols.TryAdd(s.Name, s.Value);

        var info = new TitleImage(image.DataStart, symbols.GetValueOrDefault("_SDA_BASE_"),
            symbols.GetValueOrDefault("_SDA2_BASE_"), image.Imports.Values.ToArray(), symbols);
        try { info.Save(path, rpx, image.Data); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Console.Error.WriteLine("Cannot save optional title cache: " + ex.Message);
        }
        return info;
    }

    private void Save(string path, byte[] rpx, byte[] data)
    {
        var metadata = JsonSerializer.SerializeToUtf8Bytes(this);
        var cache = path + ".title";
        var temp = cache + "." + Guid.NewGuid().ToString("N");
        try
        {
            using (var stream = File.Create(temp))
            using (var writer = new BinaryWriter(stream))
            {
                writer.Write(Magic);
                writer.Write(SHA256.HashData(rpx));
                writer.Write(metadata.Length);
                writer.Write(metadata);
                writer.Write(data);
                writer.Flush();
                stream.Position = 0;
                var digest = SHA256.HashData(stream);
                writer.Write(digest);
            }
            File.Move(temp, cache, overwrite: true);
        }
        finally { File.Delete(temp); }
    }

    public static (TitleImage Info, ReadOnlyMemory<byte> Data) Load(string path)
    {
        var cache = path + ".title";
        using var file = File.OpenRead(path);
        var source = SHA256.HashData(file);
        if (File.Exists(cache) && new FileInfo(cache).Length <= MaxData + MaxMetadata)
        {
            var bytes = File.ReadAllBytes(cache);
            if (TryRead(bytes, source) is { } hit) return hit;
        }

        // Old local builds and a replaced RPX can repair their cache on first use.
        file.Position = 0;
        var rpx = new byte[checked((int)file.Length)];
        file.ReadExactly(rpx);
        var image = new RpxImage(new Rpl(rpx), dataOnly: true);
        return (Prepare(path, rpx, image), image.Data);
    }

    private static (TitleImage, ReadOnlyMemory<byte>)? TryRead(byte[] bytes, byte[] source)
    {
        var start = Magic.Length + HashSize;
        var span = bytes.AsSpan();
        if (bytes.Length <= start + sizeof(int) + HashSize || !span.StartsWith(Magic)
            || !span.Slice(Magic.Length, HashSize).SequenceEqual(source)
            || !span[^HashSize..].SequenceEqual(SHA256.HashData(span[..^HashSize]))) return null;

        var length = BinaryPrimitives.ReadInt32LittleEndian(span[start..]);
        start += sizeof(int);
        if (length is <= 0 or > MaxMetadata || length >= bytes.Length - start - HashSize) return null;
        var data = bytes.AsMemory(start + length, bytes.Length - start - length - HashSize);
        if (data.Length > MaxData) return null;
        var info = JsonSerializer.Deserialize<TitleImage>(span.Slice(start, length));
        return info == null ? null : (info, data);
    }
}
