using System.Xml.Linq;

namespace Boom.Formats.Wiiu;

internal static partial class CryXml
{
    private const int START = 0, FIRST_ENTRY = 0;
    private const int MAX_XML_DEPTH = 256, MAX_CHILDREN = 65536;
    private const int FIRST_DEPTH = 0;
    private const int CHILD_DEPTH = 1;
    private static readonly byte[] XML_MAGIC = "pbxml\0"u8.ToArray();

    private static void _Range(int count, Action<int> apply)
    {
        if (count > MAX_CHILDREN) throw new InvalidDataException("Invalid XML node count");

        if (count == START) return;

        Enumerable.Range(START, count).ToList().ForEach(apply);
    }

    public static XElement Xml(byte[] bytes)
    {
        var payload = _XmlPayload(bytes);
        return _XmlNode(payload);
    }

    private static ReadOnlyMemory<byte> _XmlPayload(byte[] bytes) => bytes.AsSpan().StartsWith(XML_MAGIC)
        ? bytes.AsMemory(XML_MAGIC.Length) : throw new InvalidDataException("Missing packed binary XML signature");

    private static (XElement Header, int Children) _XmlHeader(CryCursor cursor)
    {
        var children = cursor.Integer();
        var attributes = cursor.Integer();
        var element = new XElement(cursor.Text());
        _Range(attributes, _ => element.SetAttributeValue(cursor.Text(), cursor.Text()));
        var text = cursor.Text();
        if (text.Length > START)
            element.Add(new XText(text));
        return (element, children);
    }

    private static XElement _XmlNode(ReadOnlyMemory<byte> data, int depth = FIRST_DEPTH)
    {
        if (depth > MAX_XML_DEPTH)
            throw new InvalidDataException("Packed XML nesting limit exceeded");

        var cursor = new CryCursor(data);
        var (element, children) = _XmlHeader(cursor);
        _Range(children, _ =>
        {
            var length = cursor.Integer();
            element.Add(_XmlNode(cursor.Take(length == FIRST_ENTRY ? data.Length - cursor.Position : length), depth + CHILD_DEPTH));
        });
        return cursor.End ? element : throw new InvalidDataException("Invalid packed XML sibling offset");
    }
}
