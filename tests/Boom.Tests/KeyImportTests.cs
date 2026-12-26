using System.Text;
using Boom.Launcher;
using static Boom.Tests.Check;

namespace Boom.Tests;

internal static class KeyImportTests
{
    internal static void KeyPaste()
    {
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            var library = new Library(folder.FullName);
            const int size = 16, split = 8, last = 1;
            const string prefix = " \t", line = "\r\n", space = " ", extra = "0", bad = "Z", terminator = "\0";
            var bytes = Enumerable.Range(0, size).Select(n => (byte)(byte.MaxValue - n)).ToArray();
            var hex = Convert.ToHexString(bytes);
            var mixed = Encoding.UTF8.GetBytes(prefix + hex[..split].ToLowerInvariant() + line + hex[split..] + space);
            using (var invalid = library.NewKeyImport())
            {
                string[] rejected = [string.Empty, space, hex[..^last], hex + extra, bad + hex[last..], hex + line + hex, hex + terminator];
                Array.ForEach(rejected, text => Equal<string?>(null, invalid.Paste(Encoding.UTF8.GetBytes(text))));

                Equal(false, folder.EnumerateFileSystemInfos().Any());
            }

            string linked;
            using (var keys = library.NewKeyImport())
            {
                linked = keys.Paste(mixed)!;
                Equal(true, KeyImport.Binary(linked));
                Equal(true, bytes.SequenceEqual(File.ReadAllBytes(linked)));
                Equal(false, linked.Contains(hex, StringComparison.OrdinalIgnoreCase));
                if (!OperatingSystem.IsWindows())
                {
                    var mode = File.GetUnixFileMode(linked);
                    Equal(true, mode.HasFlag(UnixFileMode.UserRead));
                    Equal(true, mode.HasFlag(UnixFileMode.UserWrite));
                    Equal(false, mode.HasFlag(UnixFileMode.OtherRead));
                    Equal(false, mode.HasFlag(UnixFileMode.GroupRead));
                }

                keys.Keep();
            }

            string pending;
            using (var keys = library.NewKeyImport())
            {
                pending = keys.Paste(mixed)!;
                Equal(false, linked == pending);
                keys.Discard();
                Equal(false, File.Exists(pending));
                pending = keys.Paste(mixed)!;
            }

            Equal(false, File.Exists(pending));
            Equal(true, File.Exists(linked));
            Equal(false, KeyImport.Binary(null));
            File.WriteAllText(linked, hex);
            Equal(false, KeyImport.Binary(linked));
        }
        finally { folder.Delete(recursive: true); }
    }
}
