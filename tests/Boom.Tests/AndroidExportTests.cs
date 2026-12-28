using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using Boom.Launcher;
using static Boom.Tests.Check;

namespace Boom.Tests;

internal static class AndroidExportTests
{
    internal static void Run()
    {
        const string header = "BOOMPK01", name = "sample", dash = "-";
        const char padding = '\0';
        const int headerOffset = 0, lengthBytes = sizeof(long);
        const int codeLength = 16, prefix = 11, card = 4, disc = 5;
        var root = Directory.CreateTempSubdirectory();
        try
        {
            var file = Path.Combine(root.FullName, name);
            var payload = Encoding.ASCII.GetBytes(name);
            File.WriteAllBytes(file, payload);
            Array.ForEach(Game.All, game =>
            {
                using var stream = new MemoryStream();
                var paths = Enumerable.Repeat(file, game.WiiU ? disc : card).ToArray();
                var code = AndroidExport.Write(stream, game, paths);
                var data = stream.ToArray();
                Equal(Convert.ToHexString(SHA256.HashData(data))[..codeLength], code.Replace(dash, string.Empty));
                Equal(header + game.Id, Encoding.ASCII.GetString(data, headerOffset, prefix).TrimEnd(padding));
                var offset = prefix;
                Array.ForEach(paths, _ =>
                {
                    Equal((long)payload.Length, BinaryPrimitives.ReadInt64BigEndian(data.AsSpan(offset)));
                    offset += lengthBytes;
                    Equal(true, data.AsSpan(offset, SHA256.HashSizeInBytes).SequenceEqual(SHA256.HashData(payload)));
                    offset += SHA256.HashSizeInBytes;
                    Equal(true, data.AsSpan(offset, payload.Length).SequenceEqual(payload));
                    offset += payload.Length;
                });
                Equal(data.Length, offset);
            });
        }
        finally { root.Delete(true); }
    }
}
