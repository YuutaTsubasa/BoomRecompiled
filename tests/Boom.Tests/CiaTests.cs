using System.Security.Cryptography;
using Boom.Formats.Ctr;
using Boom.Launcher;
using static Boom.Tests.Check;
using static System.Buffers.Binary.BinaryPrimitives;

namespace Boom.Tests;

internal static class CiaTests
{
    private const int HEADER = 0x2020, BITMAP = 0x20, CERT = 8, TICKET = 12, METADATA = 16, TOTAL = 24;
    private const int TMD = 0x20C0, TMD_SIZE = 0xB64, TITLE = TMD + 0x18C, COUNT = TMD + 0x1DE;
    private const int FIRST = TMD + 0xB04, NEXT = FIRST + 0x30, INDEX = 4, TYPE = 6, SIZE = 8;
    private const int CONTENT = 0x2C40, BLOCK = 0x200, APP_SIZE = 6 * BLOCK, EXTRA = BLOCK;
    private const int MAGIC = CONTENT + 0x100, BLOCKS = CONTENT + 0x104, PROGRAM = CONTENT + 0x118;
    private const int FLAGS = CONTENT + 0x18F, HEADER_SIZE = 0x800;
    private const ulong GAME = 123456;
    private static readonly byte[] SIGNATURE = "NCCH"u8.ToArray();
    private const string ID = "test";

    internal static void Archives()
    {
        const int version = 0, application = 0;
        var path = Path.GetTempFileName();
        try
        {
            var bytes = _Archive();
            File.WriteAllBytes(path, bytes);
            using (var card = new Ncsd(path))
            {
                Equal(true, card.IsArchive);
                Equal(GAME, card.MediaId);
                Equal(((long)CONTENT, (long)APP_SIZE), card.Partitions.Single());
                var app = card.OpenPartition(application);
                Equal(GAME, app.ProgramId);
                Equal(HEADER_SIZE, app.ReadExHeader().Raw.Length);
            }

            var digest = Convert.ToHexStringLower(SHA256.HashData(bytes.AsSpan(CONTENT, APP_SIZE)));
            var profile = new CardProfile(ID, version, GAME, bytes.Length, string.Empty, string.Empty, digest, false);
            profile.Verify(path);
            bytes[CONTENT + BLOCK]++;
            File.WriteAllBytes(path, bytes);
            _Reject(() => profile.Verify(path));
            _BadMetadata(path);
        }
        finally { File.Delete(path); }
    }

    internal static void WrongGame()
    {
        const int european = 2;
        const string launcher = "launcher", binding = ".json", image = "card.cia", previous = """{"Image":"moved.cci"}""";
        var root = Directory.CreateTempSubdirectory();
        try
        {
            var library = new Library(root.FullName);
            var folder = Directory.CreateDirectory(Path.Combine(root.FullName, launcher));
            var path = Path.Combine(root.FullName, image);
            var cards = Game.All.Where(game => !game.WiiU).ToArray();
            Array.ForEach(cards, target =>
            {
                var other = cards.Single(game => game != target);
                var link = Path.Combine(folder.FullName, target.Id + binding);
                Equal(false, library.HasBinding(target));
                File.WriteAllText(link, previous);
                Equal(true, library.HasBinding(target));
                Equal(true, library.Load(target) == null);
                Array.ForEach(new[] { other.ProgramId, CardProfile.Get(other.Id, european).Program }, id =>
                {
                    File.WriteAllBytes(path, _Archive(id));
                    var message = _Reject(() => library.Bind(target, new GameFiles(path)));
                    Equal(true, message.Contains(other.Name));
                    Equal(true, message.Contains(target.Name));
                    Equal(previous, File.ReadAllText(link));
                });
            });
        }
        finally { root.Delete(true); }
    }

    private static byte[] _Archive(ulong program = GAME)
    {
        const int certSize = 1, ticketSize = 15, records = 2, manual = 1;
        const byte contents = 0xC0, plain = 4;
        const uint signature = 0x10004;
        var bytes = new byte[CONTENT + APP_SIZE + EXTRA];
        WriteUInt32LittleEndian(bytes, HEADER);
        WriteUInt32LittleEndian(bytes.AsSpan(CERT), certSize);
        WriteUInt32LittleEndian(bytes.AsSpan(TICKET), ticketSize);
        WriteUInt32LittleEndian(bytes.AsSpan(METADATA), TMD_SIZE);
        WriteInt64LittleEndian(bytes.AsSpan(TOTAL), APP_SIZE + EXTRA);
        bytes[BITMAP] = contents;
        WriteUInt32BigEndian(bytes.AsSpan(TMD), signature);
        WriteUInt64BigEndian(bytes.AsSpan(TITLE), program);
        WriteUInt16BigEndian(bytes.AsSpan(COUNT), records);
        WriteUInt64BigEndian(bytes.AsSpan(FIRST + SIZE), APP_SIZE);
        WriteUInt16BigEndian(bytes.AsSpan(NEXT + INDEX), manual);
        WriteUInt64BigEndian(bytes.AsSpan(NEXT + SIZE), EXTRA);
        SIGNATURE.CopyTo(bytes.AsSpan(MAGIC));
        WriteUInt32LittleEndian(bytes.AsSpan(BLOCKS), APP_SIZE / BLOCK);
        WriteUInt64LittleEndian(bytes.AsSpan(PROGRAM), program);
        bytes[FLAGS] = plain;
        return bytes;
    }

    private static void _BadMetadata(string path)
    {
        const byte encrypted = 0, manualOnly = 0x40;
        const ushort protectedContent = 1;
        const int last = 1;
        Action<byte[]>[] damage =
        [
            b => b[FLAGS] = encrypted,
            b => WriteUInt16BigEndian(b.AsSpan(FIRST + TYPE), protectedContent),
            b => b[PROGRAM]++,
            b => b[BITMAP] = manualOnly,
            b => b[BLOCKS]++,
            b => b[MAGIC]++,
            b => b[COUNT]++,
            b => b[NEXT + INDEX]++,
            b => WriteUInt64BigEndian(b.AsSpan(FIRST + SIZE), ulong.MaxValue),
            b => WriteUInt64LittleEndian(b.AsSpan(TOTAL), ulong.MaxValue),
            b => WriteUInt32LittleEndian(b.AsSpan(TICKET), uint.MaxValue)
        ];
        Array.ForEach(damage, mutate =>
        {
            var bytes = _Archive();
            mutate(bytes);
            File.WriteAllBytes(path, bytes);
            _Reject(() => new Ncsd(path).Dispose());
        });
        File.WriteAllBytes(path, _Archive()[..^last]);
        _Reject(() => new Ncsd(path).Dispose());
    }

    private static string _Reject(Action action)
    {
        string? message = null;
        try { action(); }
        catch (InvalidDataException error) { message = error.Message; }

        Equal(true, message != null);
        return message!;
    }
}
