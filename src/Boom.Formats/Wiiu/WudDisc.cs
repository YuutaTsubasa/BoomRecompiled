using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;

namespace Boom.Formats.Wiiu;

public readonly record struct WudPartition(string Name, long Offset);

public readonly record struct FstSection(long Address, long Size, ulong OwnerId, byte HashType);

public readonly record struct FstFile(string Path, long Offset, long Size, int Section, ushort Flags);

public sealed class WudDisc(WuxImage image, byte[] discKey)
{
    public const int SECTOR_SIZE = 0x8000;
    private const int AES_BLOCK = 16, TITLE_ID = 0x1DC, ID_BYTES = 8;
    private const int HASHED = 2, BLOCK_BYTES = 0x10000, HASH_BYTES = 0x400;
    private const int PAYLOAD_BYTES = BLOCK_BYTES - HASH_BYTES;

    public static int SectorSize => SECTOR_SIZE;
    public WuxImage Image { get; } = image;

    public (Fst Files, byte[] Key) OpenGame(byte[] commonKey)
    {
        const string systemName = "SI", gamePrefix = "GM00050000", ticketPath = "/title.tik";
        const int idStart = 2, idEnd = 18;
        var parts = ReadPartitions();
        var si = ReadFst(parts.First(p => p.Name == systemName), discKey);
        var game = parts.First(p => p.Name.StartsWith(gamePrefix, StringComparison.Ordinal));
        var ticket = si.Files.Where(f => f.Path.EndsWith(ticketPath, StringComparison.Ordinal))
            .Select(file => _ReadTicket(si, file))
            .FirstOrDefault(bytes => Convert.ToHexString(bytes.AsSpan(TITLE_ID, ID_BYTES))
                .Equals(game.Name[idStart..idEnd], StringComparison.OrdinalIgnoreCase))
            ?? throw new InvalidDataException("No ticket for the game partition.");

        var key = TitleKeyFromTicket(ticket, commonKey);
        return (ReadFst(game, key), key);
    }

    private byte[] _ReadTicket(Fst system, FstFile file)
    {
        using var ms = new MemoryStream();
        ReadFile(system, file, discKey, ms);
        return ms.ToArray();
    }

    public IReadOnlyList<WudPartition> ReadPartitions()
    {
        var table = Image.TryDecryptPartitionTable(discKey) ?? throw new InvalidDataException("Disc key does not match.");

        return ParsePartitions(table).ToArray();
    }

    public static IEnumerable<WudPartition> ParsePartitions(byte[] table)
    {
        const int countField = 0x1C, entries = 0x800, entrySize = 0x80, nameLength = 0x1F, address = 0x20;
        const char terminator = '\0';
        var count = BinaryPrimitives.ReadUInt32BigEndian(table.AsSpan(countField));
        if (count > (table.Length - entries) / entrySize) throw new InvalidDataException("Incomplete partition table.");

        return Enumerable.Range(0, (int)count).Select(i =>
        {
            var entry = table.AsSpan(entries + i * entrySize, entrySize);
            return new WudPartition(Encoding.ASCII.GetString(entry[..nameLength]).TrimEnd(terminator),
                (long)BinaryPrimitives.ReadUInt32BigEndian(entry[address..]) * SECTOR_SIZE);
        });
    }

    public byte[] ReadRaw(long offset, int length)
    {
        var data = new byte[length];
        Image.Read(offset, data);
        return data;
    }

    public static byte[] Decrypt(byte[] key, byte[] iv, ReadOnlySpan<byte> data)
    {
        using var aes = Aes.Create();
        aes.Key = key;
        return aes.DecryptCbc(data, iv, PaddingMode.None);
    }

    public Fst ReadFst(WudPartition partition, byte[] key)
    {
        const int headerBytes = 0x20, sizeField = 4, nameAllowance = 0x100000;
        const uint partitionMagic = 0xCC93A4F5, fstMagic = 0x46535400;
        var header = ReadRaw(partition.Offset, headerBytes);
        var magic = BinaryPrimitives.ReadUInt32BigEndian(header);
        if (magic != partitionMagic) throw new InvalidDataException($"Partition {partition.Name}: bad header magic {magic:X8}.");

        var headerSize = BinaryPrimitives.ReadUInt32BigEndian(header.AsSpan(sizeField));
        var start = partition.Offset + headerSize;

        var first = Decrypt(key, new byte[AES_BLOCK], ReadRaw(start, SectorSize));
        if (BinaryPrimitives.ReadUInt32BigEndian(first) != fstMagic)
            throw new InvalidDataException($"Partition {partition.Name}: FST did not decrypt (wrong key?).");

        var needed = Fst.NamesStart(first) + nameAllowance;
        var size = (needed + SectorSize - 1) / SectorSize * SectorSize;
        var fst = size <= first.Length ? first : Decrypt(key, new byte[AES_BLOCK], ReadRaw(start, size));
        return new Fst(partition, headerSize, fst);
    }

    public void ReadFile(Fst fst, FstFile file, byte[] key, Stream output)
    {
        var section = fst.Sections[file.Section];
        var sectionStart = fst.Partition.Offset + section.Address;
        if (section.HashType == HASHED)
        {
            _CopyHashed(sectionStart, file, key, output);
            return;
        }

        _CopyContiguous(sectionStart, file, key, output);
    }

    private void _CopyHashed(long sectionStart, FstFile file, byte[] key, Stream output)
    {
        if (file.Size <= 0) return;

        var first = file.Offset / PAYLOAD_BYTES;
        var last = (file.Offset + file.Size - 1) / PAYLOAD_BYTES;
        Enumerable.Range(0, (int)(last - first + 1)).ToList().ForEach(relative =>
        {
            var index = first + relative;
            var plain = _DecodeBlock(sectionStart, index, key);
            var start = Math.Max(file.Offset, index * PAYLOAD_BYTES);
            var end = Math.Min(file.Offset + file.Size, (index + 1) * PAYLOAD_BYTES);
            output.Write(plain, (int)(start % PAYLOAD_BYTES), (int)(end - start));
        });
    }

    private byte[] _InitialVector(long sectionStart, long aligned, int section)
    {
        if (aligned != 0) return ReadRaw(sectionStart + aligned - AES_BLOCK, AES_BLOCK);

        var iv = new byte[AES_BLOCK];
        BinaryPrimitives.WriteUInt16BigEndian(iv, (ushort)section);
        return iv;
    }

    private static long _AlignedLength(long length) => (length + AES_BLOCK - 1) / AES_BLOCK * AES_BLOCK;

    private void _CopyContiguous(long sectionStart, FstFile file, byte[] key, Stream output)
    {
        const int chunk = 1048576;
        if (file.Size <= 0) return;

        var aligned = file.Offset / AES_BLOCK * AES_BLOCK;
        var iv = _InitialVector(sectionStart, aligned, file.Section);
        var total = _AlignedLength(file.Size + file.Offset - aligned);
        var chunks = (int)((total + chunk - 1) / chunk);
        Enumerable.Range(0, chunks).Aggregate(iv, (vector, i) =>
        {
            var offset = (long)i * chunk;
            var want = (int)Math.Min(chunk, total - offset);
            var raw = ReadRaw(sectionStart + aligned + offset, want);
            var plain = Decrypt(key, vector, raw);
            var start = Math.Max(file.Offset, aligned + offset);
            var end = Math.Min(file.Offset + file.Size, aligned + offset + want);
            output.Write(plain, (int)(start - aligned - offset), (int)(end - start));
            return raw.AsSpan(want - AES_BLOCK, AES_BLOCK).ToArray();
        });
    }

    private readonly Dictionary<(long, long), byte[]> _blockCache = new();
    private readonly LinkedList<(long, long)> _blockOrder = new();

    private byte[] _DecodeBlock(long sectionStart, long index, byte[] key)
    {
        const int hashCount = 16, hashStride = 0x14;
        var raw = ReadRaw(sectionStart + index * BLOCK_BYTES, BLOCK_BYTES);
        var hashes = Decrypt(key, new byte[AES_BLOCK], raw.AsSpan()[..HASH_BYTES]);
        var iv = hashes.AsSpan((int)(index % hashCount) * hashStride, AES_BLOCK).ToArray();
        return Decrypt(key, iv, raw.AsSpan(HASH_BYTES, PAYLOAD_BYTES));
    }

    private byte[] _HashedBlock(long sectionStart, long index, byte[] key)
    {
        lock (_blockCache)
        {
            if (_blockCache.TryGetValue((sectionStart, index), out var hit)) return hit;
        }

        const int cacheCapacity = 256;
        var plain = _DecodeBlock(sectionStart, index, key);
        lock (_blockCache)
        {
            _blockCache[(sectionStart, index)] = plain;
            _blockOrder.AddLast((sectionStart, index));
            if (_blockOrder.Count > cacheCapacity)
            {
                _blockCache.Remove(_blockOrder.First!.Value);
                _blockOrder.RemoveFirst();
            }
        }

        return plain;
    }

    public int ReadAt(Fst fst, FstFile file, byte[] key, long position, Span<byte> destination)
    {
        const int eof = 0;
        if (position >= file.Size || destination.IsEmpty) return eof;

        var length = (int)Math.Min(destination.Length, file.Size - position);
        destination = destination[..length];
        var section = fst.Sections[file.Section];
        var sectionStart = fst.Partition.Offset + section.Address;
        var pos = file.Offset + position;
        if (section.HashType == HASHED)
        {
            _ReadHashed(sectionStart, pos, key, destination);
            return length;
        }

        var aligned = pos / AES_BLOCK * AES_BLOCK;
        var skip = (int)(pos - aligned);
        var total = (int)_AlignedLength((long)skip + length);
        var iv = _InitialVector(sectionStart, aligned, file.Section);
        var plain = Decrypt(key, iv, ReadRaw(sectionStart + aligned, total));
        plain.AsSpan(skip, length).CopyTo(destination);
        return length;
    }

    private void _ReadHashed(long sectionStart, long pos, byte[] key, Span<byte> destination)
    {
        var split = BlockRange.Split(pos, destination.Length, PAYLOAD_BYTES);
        if (split > 0)
        {
            _ReadHashed(sectionStart, pos, key, destination[..split]);
            _ReadHashed(sectionStart, pos + split, key, destination[split..]);
            return;
        }

        var plain = _HashedBlock(sectionStart, pos / PAYLOAD_BYTES, key);
        plain.AsSpan((int)(pos % PAYLOAD_BYTES), destination.Length).CopyTo(destination);
    }

    public static byte[] TitleKeyFromTicket(ReadOnlySpan<byte> ticket, byte[] commonKey)
    {
        var iv = new byte[AES_BLOCK];
        const int keyField = 0x1BF;
        ticket.Slice(TITLE_ID, ID_BYTES).CopyTo(iv);
        return Decrypt(commonKey, iv, ticket.Slice(keyField, AES_BLOCK));
    }
}
