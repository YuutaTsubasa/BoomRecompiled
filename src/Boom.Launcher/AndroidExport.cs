using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;

namespace Boom.Launcher;

internal static class AndroidExport
{
    internal const string SUFFIX = ".boomimport";
    private const string TEMP = ".tmp", VERIFY = ".txt", HEADER = "BOOMPK01", SEPARATOR = "-";
    private const int CODE_BYTES = 8, GROUP = 4, ID_BYTES = 3, BUFFER = 128 * 1024;
    private const long LIMIT = 12L * 1024 * 1024 * 1024;
    private const int START = 0, LENGTH = sizeof(long);
    private const char PADDING = '\0';
    private const string INVALID = "Invalid Android import input.";
    private const string EXISTS = "Move the previous Android export and its code before preparing another copy.";

    internal static string Save(string destination, Game game, string[] paths)
    {
        if (IosTransfer.InCI) throw new InvalidOperationException(INVALID);

        if (File.Exists(destination) || File.Exists(destination + VERIFY)) throw new InvalidOperationException(EXISTS);

        var temp = destination + Guid.NewGuid() + TEMP;
        try
        {
            string code;
            using (var file = File.Open(temp, FileMode.CreateNew, FileAccess.Write))
                code = Write(file, game, paths);

            File.Move(temp, destination);
            using var receipt = new StreamWriter(File.Open(destination + VERIFY, FileMode.CreateNew, FileAccess.Write));
            receipt.WriteLine(code);
            return code;
        }
        finally { File.Delete(temp); }
    }

    internal static string Write(Stream output, Game game, string[] paths)
    {
        const int cardFiles = 4, discFiles = 5;
        if (!Game.All.Contains(game) || paths.Length != (game.WiiU ? discFiles : cardFiles))
            throw new InvalidDataException(INVALID);

        using var digest = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        void Send(ReadOnlySpan<byte> data)
        {
            output.Write(data);
            digest.AppendData(data);
        }

        Send(Encoding.ASCII.GetBytes(HEADER + game.Id.PadRight(ID_BYTES, PADDING)));
        var buffer = new byte[BUFFER];
        Array.ForEach(paths, path =>
        {
            using var input = File.OpenRead(path);
            if (input.Length is <= 0 or > LIMIT) throw new InvalidDataException(INVALID);

            Span<byte> size = stackalloc byte[LENGTH];
            BinaryPrimitives.WriteInt64BigEndian(size, input.Length);
            Send(size);
            Send(SHA256.HashData(input));
            input.Position = START;
            var blocks = checked((int)((input.Length + BUFFER - 1) / BUFFER));
            Array.ForEach(Enumerable.Range(START, blocks).ToArray(), _ =>
            {
                var block = buffer.AsSpan(START, (int)Math.Min(BUFFER, input.Length - input.Position));
                input.ReadExactly(block);
                Send(block);
            });
        });
        var hex = Convert.ToHexString(digest.GetHashAndReset().AsSpan(START, CODE_BYTES));
        return string.Join(SEPARATOR, hex.Chunk(GROUP).Select(group => new string(group)));
    }
}
