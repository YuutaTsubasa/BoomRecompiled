#if BOOM_IOS_PREVIEW
using System.Xml;
using Foundation;

namespace Boom.Launcher;

internal static class PreviewTrust
{
    private const string FILE_NAME = "BoomTrust.plist", ROOT = "plist", VERSION = "version", FORMAT = "1.0";
    private const string DICT = "dict", KEY = "key", VALUE = "string";
    private const int MAX_LENGTH = 4096, HEX_LENGTH = 64, NO_ATTRIBUTES = 0, VERSION_ONLY = 1;

    internal static string? Digest(string id)
    {
        var file = new FileInfo(Path.Combine(NSBundle.MainBundle.BundlePath, FILE_NAME));
        try
        {
            if (!file.Exists || file.LinkTarget != null || file.Length > MAX_LENGTH) return null;

            using var stream = file.OpenRead();
            return Read(stream, id);
        }
        catch (IOException) { return null; }
        catch (UnauthorizedAccessException) { return null; }
    }

    internal static string? Read(Stream stream, string id)
    {
        var options = new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Ignore,
            XmlResolver = null,
            MaxCharactersInDocument = MAX_LENGTH
        };
        try
        {
            using var reader = XmlReader.Create(stream, options);
            if (!reader.IsStartElement(ROOT, string.Empty) || reader.AttributeCount != VERSION_ONLY ||
                reader.GetAttribute(VERSION) != FORMAT || reader.IsEmptyElement) return null;

            reader.ReadStartElement();
            if (!_Element(reader, DICT)) return null;

            reader.ReadStartElement();
            var entries = new Dictionary<string, string>(StringComparer.Ordinal);
            EventPump.RunUntil(() => _ReadEntry(reader, entries));
            reader.ReadEndElement();
            reader.ReadEndElement();
            return reader.MoveToContent() == XmlNodeType.None ? entries.GetValueOrDefault(id) : null;
        }
        catch (XmlException) { return null; }
    }

    private static bool _Element(XmlReader reader, string name) =>
        reader.IsStartElement(name, string.Empty) && reader.AttributeCount == NO_ATTRIBUTES && !reader.IsEmptyElement;

    private static bool _ReadEntry(XmlReader reader, Dictionary<string, string> entries)
    {
        if (!_Element(reader, KEY)) return true;

        var key = reader.ReadElementContentAsString();
        if (!Game.All.Any(game => game.Id == key) || !_Element(reader, VALUE)) throw new XmlException();

        var value = reader.ReadElementContentAsString();
        if (value.Length != HEX_LENGTH || !value.All(char.IsAsciiHexDigitUpper) || !entries.TryAdd(key, value))
            throw new XmlException();

        return false;
    }
}
#endif
