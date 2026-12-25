using System.Text;

namespace Boom.Ppc;

public sealed partial class PpcEmitter
{
    private const string MOBILE_CALL = "Part.Invoke(c, {0});";
    private const string MOBILE_INSTALL = "        Install(\"" + PART_NAME + ".dll\", e);\n";
    private const string INSTALLER = """

        internal static unsafe class Part
        {
            private static delegate*<Cpu, void>[] entries;
            public static void Invoke(Cpu c, int slot) => entries[slot](c);
            public static void Install(delegate*<Cpu, void>[] e)
            {
                entries = e;

        """;
    private const string MOBILE_LOADER = """

            private delegate void Installer(delegate*<Boom.Wiiu.Cpu, void>[] e);
            private static void Install(string name, delegate*<Boom.Wiiu.Cpu, void>[] e)
            {
                using var stream = typeof(Code).Assembly.GetManifestResourceStream(name);
                var image = new byte[checked((int)stream.Length)];
                stream.ReadExactly(image);
                var part = System.Reflection.Assembly.Load(image).GetType("Boom.Generated.Part", true);
                part.GetMethod("Install").CreateDelegate<Installer>()(e);
            }

        """;

    private void _AppendInstaller(StringBuilder builder, int first)
    {
        var count = Math.Min(CHUNKS_PER_PROJECT, _CountChunks(DEFAULT_CHUNK_SIZE) - first);
        Enumerable.Range(first, count).Aggregate(builder.Append(INSTALLER), (sb, i) => sb.AppendFormat(INSTALL_CALL, i));
        builder.Append(FUNCTION_END).Append(CHUNK_END);
    }

    private void _AppendEmbeddedParts(StringBuilder builder)
    {
        var count = _CountChunks(DEFAULT_CHUNK_SIZE * CHUNKS_PER_PROJECT);
        Enumerable.Range(FIRST_CHUNK, count).Aggregate(builder, (sb, i) => sb.AppendFormat(MOBILE_INSTALL, i));
    }
}
