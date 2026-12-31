using System.Runtime.InteropServices;

namespace Boom.Wiiu.Gpu;

internal static partial class ShaderDecompiler
{
    private const int REFLECTION_SAMPLER = 2;

    internal static string? PredictPixel(GfdVariants.Mesh mesh, bool doublePixels)
    {
        var inputs = (int)Math.Min(mesh.Registers[INPUT_COUNT], MAX_SEMANTICS);
        var supplied = Enumerable.Range(0, inputs);
        var flat = supplied.Select(index => BitHelper.HasAny(mesh.Registers[FIRST_INPUT + index], BitHelper.Flag(FLAT_BIT))).ToArray();
        var pair = new ShaderPair
        {
            VsCode = [], VsRegs = [], Attribs = [], VsTex = [],
            PsCode = mesh.Code, PsRegs = mesh.Registers, PsTex = new TexKind[MAX_SEMANTICS],
            DoublePixels = doublePixels
        };
        var translator = new Translator(mesh.Code, false, pair, [], flat, supplied.ToHashSet());
        var source = translator.Run();
        var info = translator.Info();
        if (info.Unsupported.Length != 0 || info.Textures.Length != mesh.InterfaceSize) return null;

        if (mesh.Layout != GfdVariants.MeshLayout.Reflection) return source;

        pair.PsTex[info.Textures[REFLECTION_SAMPLER].Unit] = TexKind.Cube;
        var reflection = new Translator(mesh.Code, false, pair, [], flat, supplied.ToHashSet());
        var result = reflection.Run();
        return reflection.Info().Unsupported.Length == 0 ? result : null;
    }

    internal static string? PredictVertex(GfdVariants.Mesh mesh, Attrib[] attributes)
    {
        var words = (int)Math.Min(mesh.Registers[OUTPUT_COUNT], MAX_OUTPUT_WORDS);
        var outputs = MemoryMarshal.AsBytes(mesh.Registers.AsSpan(FIRST_OUTPUT, words)).ToArray();
        var semantics = outputs.Where(value => value != BYTE_MASK).Distinct().Order().ToArray();
        if (semantics.Length is 0 or > MAX_SEMANTICS || mesh.InterfaceSize != semantics.Length) return null;

        if (mesh.Layout == GfdVariants.MeshLayout.Depth) semantics = [semantics.First(), semantics.Last()];
        var locations = semantics.Select((value, location) => (index: Array.IndexOf(outputs, value), location))
            .OrderBy(entry => entry.index).ToDictionary(entry => entry.index, entry => entry.location);
        var pair = new ShaderPair
        {
            VsCode = mesh.Code, VsRegs = mesh.Registers, Attribs = attributes, VsTex = new TexKind[MAX_SEMANTICS],
            PsCode = [], PsRegs = [], PsTex = []
        };
        var translator = new Translator(mesh.Code, true, pair, locations, new bool[semantics.Length], []);
        var source = translator.Run();
        return translator.Info().Unsupported.Length == 0 ? source : null;
    }
}
