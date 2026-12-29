using Boom.Formats;
using SharpCompress.Archives;
using SharpCompress.Archives.SevenZip;

namespace Boom.Launcher;

internal static class LyricMusicMod
{
    private const string EXTENSION = ".7z", FOLDER = "Music/";
    private const string INVALID = "Choose a music 7z with just music.acb and music.awb in the Music folder.";
    private const int EMPTY = 0, PAIR = 2, MAX_FILE = 16 * 1024 * 1024, MAX_ARCHIVE = PAIR * MAX_FILE;
    private const char SLASH = '/', BACKSLASH = '\\';

    internal static string Install(ModLibrary storage, string path)
    {
        if (!path.EndsWith(EXTENSION, StringComparison.OrdinalIgnoreCase)) return storage.Install(path);

        using var input = File.OpenRead(path);
        if (input.Length is <= EMPTY or > MAX_ARCHIVE) throw new InvalidDataException(INVALID);

        var (cue, bank) = _ReadPair(input);
        return storage.InstallMusic(Path.GetFileNameWithoutExtension(path), cue, bank);
    }

    private static (byte[] Cue, byte[] Bank) _ReadPair(Stream input)
    {
        try
        {
            using var archive = SevenZipArchive.OpenArchive(input);
            var files = archive.Entries.Where(entry => !entry.IsDirectory).ToArray();
            if (files.Length != PAIR || files.Any(entry => entry.IsEncrypted || entry.LinkTarget != null ||
                entry.Size is <= EMPTY or > MAX_FILE)) throw new InvalidDataException(INVALID);

            var entries = files.ToDictionary(entry => entry.Key!.Replace(BACKSLASH, SLASH), StringComparer.OrdinalIgnoreCase);
            if (!entries.TryGetValue(FOLDER + ModLibrary.MUSIC_CUE, out var cue) ||
                !entries.TryGetValue(FOLDER + ModLibrary.MUSIC_BANK, out var bank))
                throw new InvalidDataException(INVALID);

            return (_Read(cue), _Read(bank));
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            throw new InvalidDataException(INVALID, ex);
        }
    }

    private static byte[] _Read(IArchiveEntry entry)
    {
        using var stream = entry.OpenEntryStream();
        var data = new byte[checked((int)entry.Size)];
        stream.ReadExactly(data);
        return data;
    }
}
