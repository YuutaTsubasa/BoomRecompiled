using System.Buffers.Binary;
using System.Runtime.InteropServices;

namespace Boom.Wiiu.Gpu;

internal static partial class GfdVariants
{
    internal enum MeshLayout { Unknown, Static, Skinned, Depth, Fragment, Reflection }

    internal readonly record struct Mesh(uint[] Registers, uint[] Code, MeshLayout Layout, int InterfaceSize)
    {
        internal bool Fragment => Layout is MeshLayout.Fragment or MeshLayout.Reflection;
    }

    private ref struct MeshSearch(ReadOnlySpan<byte> archive, int limit, Queue<Mesh> queue) : IPixelVisitor
    {
        private readonly ReadOnlySpan<byte> _archive = archive;
        private int _offset;

        public void Visit(int index)
        {
            if (_offset >= limit || queue.Count >= MAX_MESHES) return;

            var next = _archive[_offset..].IndexOf(FILE_TAG);
            if (next < START || next + _offset >= limit)
            {
                _offset = limit;
                return;
            }

            var start = _offset + next;
            _offset = start + WORD;
            if (_Mesh(_archive[start..]) is not { } mesh) return;

            queue.Enqueue(mesh);
        }
    }

    internal const int MAX_MESHES = 160;
    private const int VERTEX_HEADER = 3, VERTEX_CODE = 5, VERTEX_REGISTERS = 0xD0;
    private const int TERRAIN = 2204, ROCK = 2560, SURFACE = 2048, DEPTH = 4008, CHARACTER = 4220;
    private const int SHORT_TERRAIN = 1024, LONG_TERRAIN = 1384, SHORT_ROCK = 1656, LONG_ROCK = 1984;
    private const int SURFACE_BYTES = 1104, DEPTH_BYTES = 2832, SHORT_SKIN = 2576, LONG_SKIN = 3088;
    private const int LIT = 1616, DIFFUSE = 1532, DETAIL = 1824, MASK = 664, SKIN = 1840, HAIR = 1688;
    private const int LIGHT_BYTES = 1504, DIFFUSE_BYTES = 1392, DETAIL_BYTES = 1552, MASK_BYTES = 560, HAIR_BYTES = 1440;
    private const int DEPTH_INPUTS = 5, BASE_INPUTS = 4, SKIN_INPUTS = 3, HAIR_INPUTS = 7;
    private const int LIGHT_TEXTURES = 5, DIFFUSE_TEXTURES = 6, DETAIL_TEXTURES = 8, MASK_TEXTURES = 2, HAIR_TEXTURES = 1;
    private const int REFLECT_VS = 2520, SMALL_REFLECT_VS = 2276, REFLECT_PS = 1468, SMALL_REFLECT_PS = 1152;
    private const int SHORT_REFLECT = 1608, LONG_REFLECT = 2008, SMALL_REFLECT = 1160, REFLECT_BYTES = 2576, SMALL_REFLECT_BYTES = 2032;
    private const int REFLECT_INPUTS = 10, REFLECT_TEXTURES = 6, SMALL_REFLECT_TEXTURES = 4;
    internal const int STATIC_ATTRIBUTES = 5, SKIN_ATTRIBUTES = 6;

    private static (MeshLayout Layout, int Outputs) _VertexLayout(int length, int size) => (length, size) switch
    {
        (TERRAIN, SHORT_TERRAIN or LONG_TERRAIN) => (MeshLayout.Static, SKIN_INPUTS),
        (ROCK, SHORT_ROCK or LONG_ROCK) => (MeshLayout.Static, DEPTH_INPUTS),
        (SURFACE, SURFACE_BYTES) => (MeshLayout.Static, BASE_INPUTS),
        (REFLECT_VS, SHORT_REFLECT or LONG_REFLECT) => (MeshLayout.Static, REFLECT_INPUTS),
        (SMALL_REFLECT_VS, SMALL_REFLECT) => (MeshLayout.Static, HAIR_INPUTS),
        (DEPTH, DEPTH_BYTES) => (MeshLayout.Depth, DEPTH_INPUTS),
        (CHARACTER, SHORT_SKIN) => (MeshLayout.Skinned, SKIN_INPUTS),
        (CHARACTER, LONG_SKIN) => (MeshLayout.Skinned, HAIR_INPUTS),
        _ => default
    };

    private static (MeshLayout Layout, int Textures) _PixelLayout(int length, int size, int inputs) => (length, size, inputs) switch
    {
        (LIT, LIGHT_BYTES, BASE_INPUTS) or (SKIN, LIGHT_BYTES, SKIN_INPUTS) => (MeshLayout.Fragment, LIGHT_TEXTURES),
        (DIFFUSE, DIFFUSE_BYTES, BASE_INPUTS) => (MeshLayout.Fragment, DIFFUSE_TEXTURES),
        (DETAIL, DETAIL_BYTES, BASE_INPUTS) => (MeshLayout.Fragment, DETAIL_TEXTURES),
        (MASK, MASK_BYTES, BASE_INPUTS) => (MeshLayout.Fragment, MASK_TEXTURES),
        (HAIR, HAIR_BYTES, HAIR_INPUTS) => (MeshLayout.Fragment, HAIR_TEXTURES),
        (REFLECT_PS, REFLECT_BYTES, REFLECT_INPUTS) => (MeshLayout.Reflection, REFLECT_TEXTURES),
        (SMALL_REFLECT_PS, SMALL_REFLECT_BYTES, HAIR_INPUTS) => (MeshLayout.Reflection, SMALL_REFLECT_TEXTURES),
        _ => default
    };

    internal static bool PixelSource(ReadOnlySpan<byte> block, ReadOnlySpan<uint> active) =>
        !active.IsEmpty && _Block(block, PIXEL_CODE) && _Read(block, SIZE) == active.Length * WORD &&
        block[HEADER..].StartsWith(MemoryMarshal.AsBytes(active));

    internal static void FindMeshes(ReadOnlySpan<byte> archive, int limit, Queue<Mesh> queue)
    {
        var search = new MeshSearch(archive, Math.Min(limit, archive.Length), queue);
        PixelTraversal.Apply(ref search, START, MAX_FILES);
    }

    private static Mesh? _Mesh(ReadOnlySpan<byte> file)
    {
        if (file.Length < DATA || _Read(file, WORD) != HEADER || _Read(file, VERSION) != FILE_HEADER) return null;

        var vertex = _Block(file[HEADER..], VERTEX_HEADER);
        if (!vertex && !_Block(file[HEADER..], PIXEL_HEADER)) return null;

        var registerBytes = vertex ? VERTEX_REGISTERS : REGISTERS;

        var data = file[DATA..];
        var length = _Read(file, HEADER + SIZE);
        if (length < registerBytes + WORD || length > data.Length || !_Block(data[length..], vertex ? VERTEX_CODE : PIXEL_CODE)) return null;

        var size = _Read(data, length + SIZE);
        var (layout, interfaceSize) = vertex
            ? _VertexLayout(length, size)
            : _PixelLayout(length, size, _Read(data, PS_INPUTS * WORD));
        if (layout == MeshLayout.Unknown || size > data.Length - length - HEADER || _Read(data, registerBytes) != size) return null;

        var registers = new uint[registerBytes / WORD];
        BinaryPrimitives.ReverseEndianness(MemoryMarshal.Cast<byte, uint>(data[..registerBytes]), registers);
        var code = MemoryMarshal.Cast<byte, uint>(data.Slice(length + HEADER, size)).ToArray();
        return new(registers, code, layout, interfaceSize);
    }
}
