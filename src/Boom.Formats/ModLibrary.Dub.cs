using System.IO.Compression;

namespace Boom.Formats;

public sealed partial class ModLibrary
{
    private const string DUB = "Voice Dub", INSTRUCTIONS = "Instructions.txt", MOVIES = "Movies";
    private const string FRENCH = "French", GERMAN = "German", ITALIAN = "Italian", SPANISH = "Spanish";
    private const string EXERTIONS = "exertions", VOICE = "vo_", CUE = ".acb", BANK = ".awb", MOVIE = ".bk2";
    private const string BAD_DUB = "Check the voice and movie files in the Rise of Lyric ZIP.";
    private static readonly byte[] MOVIE_MAGIC = "KB2"u8.ToArray();

    private static void _UnpackDub(ZipArchiveEntry[] files, string stage, string name)
    {
        var names = new HashSet<string>(PATHS);
        if (!files.Any(entry => entry.Name.EndsWith(CUE, IGNORE_CASE))) throw new InvalidDataException(BAD_ZIP);

        Array.ForEach(files, entry =>
        {
            if (!names.Add(entry.FullName) || entry.IsEncrypted || _Link(entry)) throw new InvalidDataException(UNSAFE);

            if (entry.FullName == INSTRUCTIONS && entry.Length <= MAX_MANIFEST) return;

            var magic = _DubHeader(entry);
            if (entry.Length < magic.Length) throw new InvalidDataException(BAD_DUB);

            using var stream = entry.Open();
            var header = new byte[magic.Length];
            stream.ReadExactly(header);
            if (!header.AsSpan().SequenceEqual(magic)) throw new InvalidDataException(BAD_DUB);
        });

        _WriteManifest(stage, DUB + SEPARATOR + name);
        Array.ForEach(files, entry =>
        {
            if (entry.FullName == INSTRUCTIONS) return;

            using var stream = entry.Open();
            _Write(stream, Path.Combine(stage, entry.FullName), entry.Length);
        });
    }

    private static bool _Link(ZipArchiveEntry entry)
    {
        const int symlink = 0xA000, nextType = 0xB000;
        var attributes = unchecked((uint)entry.ExternalAttributes);
        return BitHelper.HighHalf(attributes) is >= symlink and < nextType ||
            BitHelper.HasFlag(attributes, (uint)FileAttributes.ReparsePoint);
    }

    private static byte[] _DubHeader(ZipArchiveEntry entry)
    {
        var parts = entry.FullName.Split(SLASH);
        if (parts is [CONTENT, CRYTEK, MOVIES, _] && entry.Name.EndsWith(MOVIE, IGNORE_CASE)) return MOVIE_MAGIC;

        if (parts is not [CONTENT, CRYTEK, FRENCH or GERMAN or ITALIAN or SPANISH, ..] ||
            !(parts is [_, _, _, EXERTIONS, _] || parts is [_, _, _, _] && entry.Name.StartsWith(VOICE, IGNORE_CASE)))
            throw new InvalidDataException(BAD_ZIP);

        return Path.GetExtension(entry.Name).ToLowerInvariant() switch
        {
            CUE => CUE_MAGIC,
            BANK => BANK_MAGIC,
            _ => throw new InvalidDataException(BAD_ZIP)
        };
    }
}
