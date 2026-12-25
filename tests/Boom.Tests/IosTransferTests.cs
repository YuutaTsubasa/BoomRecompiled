using System.IO.Compression;
using System.Security.Cryptography;
using Boom.Launcher;
using static Boom.Tests.Check;

namespace Boom.Tests;

internal static class IosTransferTests
{
    private const string SC = "sc", FI = "fi", ROL = "rol", UNKNOWN = "../unknown";
    private const string SAMPLE = "synthetic input", CHANGE = "changed";
    private const string IMPORT = "ios-import/Boom", TRUST = "ios-trust", BIN = "gen/bin/Release/net11.0";
    private const string ASSEMBLY = "ShatteredCrystal.dll", PIN = "sc.sha256", FILENAME = "test.data";
    private const string DISC_KEY = "image.disckey", RPX = "code/WiiULauncher.rpx";
    private const string KEY = "key", VALUE = "string", DICT = "dict", VERSION = "version", FORMAT = "1.0";
    private const string EXECUTABLE = "Payload/Test.app/Test";
    private static readonly byte[] CENTRAL = "PK\u0001\u0002"u8.ToArray();

    internal static void Run()
    {
        _Permissions();
        var root = Directory.CreateTempSubdirectory();
        try
        {
            var work = root.FullName;
            var source = Path.Combine(work, FILENAME);
            File.WriteAllText(source, SAMPLE);
            string[] card = [source, source, source, source];
            if (IosTransfer.InCI)
            {
                _Reject<InvalidOperationException>(() => IosTransfer.Prepare(work, SC, card));
                _Reject<InvalidOperationException>(() => IosTransfer.Personalize(work, source, [SC]));
                Equal(false, Directory.Exists(Path.Combine(work, IMPORT)));
                return;
            }

            _Reject<InvalidDataException>(() => IosTransfer.Prepare(work, UNKNOWN, card));
            _Reject<InvalidDataException>(() => IosTransfer.Prepare(work, ROL, card));
            IosTransfer.Prepare(work, SC, card);
            IosTransfer.Prepare(work, FI, card);
            IosTransfer.Prepare(work, ROL, [.. card, source]);
            _Reject<IOException>(() => IosTransfer.Prepare(work, SC, card));
            var disc = Path.Combine(work, IMPORT, ROL);
            Equal(SAMPLE, File.ReadAllText(Path.Combine(disc, DISC_KEY)));
            Equal(SAMPLE, File.ReadAllText(Path.Combine(disc, RPX)));

            var digest = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(source)));
            Equal(digest, File.ReadAllText(Path.Combine(work, TRUST, PIN)));
            var result = IosTransfer.Trust(work, [SC, ROL]);
            Equal(FORMAT, result.Attribute(VERSION)!.Value);
            var entries = result.Element(DICT)!;
            Equal(true, entries.Elements(KEY).Select(element => element.Value).SequenceEqual([SC, ROL]));
            Equal(true, entries.Elements(VALUE).Select(element => element.Value).SequenceEqual([digest, digest]));
            _Reject<InvalidDataException>(() => IosTransfer.Trust(work, [SC, SC]));
            _Reject<InvalidDataException>(() => IosTransfer.Trust(work, []));
            _Reject<InvalidDataException>(() => IosTransfer.Trust(work, [UNKNOWN]));

            var output = Path.Combine(work, IosTransfer.OUTPUT);
            _Reject<InvalidDataException>(() => IosTransfer.Personalize(work, source, [SC]));
            Equal(false, File.Exists(output));
            File.WriteAllText(output, SAMPLE);
            _Reject<IOException>(() => IosTransfer.Personalize(work, source, [SC]));
            Equal(SAMPLE, File.ReadAllText(output));
            File.WriteAllText(Path.Combine(work, IMPORT, SC, BIN, ASSEMBLY), CHANGE);
            _Reject<InvalidDataException>(() => IosTransfer.Trust(work, [SC]));
        }
        finally { root.Delete(true); }
    }

    private static void _Permissions()
    {
        const int executable = unchecked((int)0x81ED0000), creator = 5;
        const byte unix = 3;
        using var stream = new MemoryStream();
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
            zip.CreateEntry(EXECUTABLE).ExternalAttributes = executable;
        IosTransfer.RestoreUnixPermissions(stream);
        var bytes = stream.ToArray();
        var directory = bytes.AsSpan().IndexOf(CENTRAL);
        Equal(unix, bytes[directory + creator]);
        using var archive = new ZipArchive(stream, ZipArchiveMode.Read);
        Equal(executable, archive.GetEntry(EXECUTABLE)!.ExternalAttributes);
    }

    private static void _Reject<T>(Action action) where T : Exception
    {
        var rejected = false;
        try { action(); }
        catch (T) { rejected = true; }

        Equal(true, rejected);
    }
}
