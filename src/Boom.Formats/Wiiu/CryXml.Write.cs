using System.Text;
using System.Xml.Linq;

namespace Boom.Formats.Wiiu;

internal static partial class CryXml
{
    private const int GROUP = 128, MORE = 128, LAST = 1, END = 0;

    internal static byte[] Encode(XElement root)
    {
        using var output = new MemoryStream();
        output.Write(XML_MAGIC);
        _WriteNode(output, root, FIRST_DEPTH);
        const int limit = 1024 * 1024;
        if (output.Length > limit) throw new InvalidDataException("Packed material exceeds size limit.");

        return output.ToArray();
    }

    private static void _Number(Stream output, int value, int flag = END)
    {
        if (value >= GROUP) _Number(output, value / GROUP, MORE);
        output.WriteByte((byte)(value % GROUP + flag));
    }

    private static void _String(Stream output, string value)
    {
        output.Write(Encoding.UTF8.GetBytes(value));
        output.WriteByte(END);
    }

    private static void _WriteNode(Stream output, XElement node, int depth)
    {
        if (depth > MAX_XML_DEPTH) throw new InvalidDataException("Packed XML nesting limit exceeded");

        var children = node.Elements().ToArray();
        _Number(output, children.Length);
        _Number(output, node.Attributes().Count());
        _String(output, node.Name.LocalName);
        node.Attributes().ToList().ForEach(attribute =>
        {
            _String(output, attribute.Name.LocalName);
            _String(output, attribute.Value);
        });
        _String(output, string.Concat(node.Nodes().OfType<XText>().Select(text => text.Value)));
        _Range(children.Length, i =>
        {
            using var child = new MemoryStream();
            _WriteNode(child, children[i], depth + CHILD_DEPTH);
            _Number(output, i == children.Length - LAST ? END : checked((int)child.Length));
            child.WriteTo(output);
        });
    }
}
