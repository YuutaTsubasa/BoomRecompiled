using System.Buffers.Binary;
using System.Numerics;
using Boom.Ctr.Gpu;

namespace Boom.Titles.Assets;

internal readonly record struct MeshPart(uint Material, Vector3[] Positions, Vector2[] TexCoords, Vector4[] Colors, int[] Indices);
internal sealed class SurfaceMap(int width, int height, byte[] rgba)
{
    public int Width { get; } = width;
    public int Height { get; } = height;
    public byte[] Rgba { get; } = rgba;
}
internal readonly record struct SceneMesh(uint Id, MeshPart[] Parts);
internal readonly record struct MeshInstance(SceneMesh Mesh, Matrix4x4 Transform);
internal sealed class CookedModels(Dictionary<uint, SceneMesh> meshes,
    Dictionary<uint, uint> geometry,
    Dictionary<uint, uint> materials,
    Dictionary<uint, Lazy<SurfaceMap>> textures,
    Dictionary<string, AnimationFile> animations)
{
    private const string ARCHIVE = "ASAN";
    private const string FORM = "FORM";
    private const string PROFILE = "PROF";
    private const string DATABASE = "ASDB";
    private const string MESH = "MESH";
    private const string GEOMETRY = "GEOB";
    private const string LEVEL_OF_DETAIL = "GLOD";
    private const string GEOMETRY_HEADER = "GEOH";
    private const string MATERIAL = "MATL";
    private const string MATERIAL_HEADER = "MTLH";
    private const string MATERIAL_CHANNEL = "MTLC";
    private const string TEXTURE = "TEXR";
    private const string TEXTURE_HEADER = "TXRH";
    private const string TEXTURE_DATA = "T3DS";
    private const string ANIMATION = "ANIF";
    private const string ANIMATION_DATA = "ANID";
    private const string ANIMATION_HEADER = "ANIH";
    private const byte TERMINATOR = 0;
    private const int FIRST_INDEX = 0;
    private const char WINDOWS_SEPARATOR = '\\';
    private const char SEPARATOR = '/';
    private const string MESH_HEADER = "MSHH";
    private const string SUBMESH = "SMSH";
    private const string PART_HEADER = "MHDR";
    private const string VERTICES = "MVTX";
    private const string INDICES = "MIDX";
    private const int EMPTY_COUNT = 0;
    private const ushort NO_VERTICES = 0;
    public Dictionary<uint, SceneMesh> Meshes { get; } = meshes;
    public Dictionary<uint, uint> Geometry { get; } = geometry;
    public Dictionary<uint, uint> Materials { get; } = materials;
    public Dictionary<uint, Lazy<SurfaceMap>> Textures { get; } = textures;
    public Dictionary<string, AnimationFile> Animations { get; } = animations;

    private const int MESH_ID = 17;
    private const int GEOMETRY_ID = 25;
    private const int LOD_MESH = 1;
    private const int TEXTURE_ID = 1;
    private const int VERTEX_COUNT = 1;
    private const int INDEX_COUNT = 3;
    private const int PART_MATERIAL = 6;
    private const int POSITION_SCALE = 14;
    private const int VERTEX_U = 16;
    private const int VERTEX_V = 20, VERTEX_COLOR = VERTEX_U - sizeof(uint);
    private const int SECOND = sizeof(float);
    private const int THIRD = SECOND + SECOND;
    private const int INDEX_BYTES = sizeof(ushort);
    private const int NORMAL = VERTEX_V + sizeof(float), MIN_STRIDE = NORMAL + 3 * sizeof(float);
    private const int DATA_OFFSET = 8;
    private const int TEXTURE_FORMAT = 44;
    private const int TEXTURE_WIDTH = 48;
    private const int TEXTURE_HEIGHT = 50;
    private const int TEXEL_BYTES = 4;
    private const int MAX_TEXTURE_SIZE = 4096;
    private const int LAST_ROW = 1;
    private const int FORMAT_COUNT = 14;
    private const int TILE_EDGE = 8;
    private const int CLIP_PATH = 33;
    private const int X = 0, Y = 1, Z = 2, W = 3;
    private HashSet<uint> HiddenMaterials { get; init; } = [];
    public Dictionary<uint, HandheldTextureScroll> Scrolls { get; init; } = [];
    public Vector2 UvOffset(uint material, double seconds) => Scrolls.TryGetValue(material, out var scroll) ? scroll.At(seconds) : Vector2.Zero;
    public HashSet<uint> Additive { get; init; } = [];
    public Dictionary<uint, Vector4> Tint { get; init; } = [];
    public HashSet<uint> Lit { get; init; } = [];
    public HashSet<uint> AlphaBlend { get; init; } = [];
    public HashSet<uint> Opaque { get; init; } = [];
    public Vector4 VertexColor(uint material, Vector4 vertex) => Lit.Contains(material) ? new(Vector3.One, vertex.W) : vertex;

    private static IEnumerable<Chunk> _Assets(byte[] bytes)
    {
        var root = Chunk.Children(bytes).Single(c => c.Tag is ARCHIVE or FORM);
        return root.Tag == FORM ? root.Children().Where(c => c.Tag == PROFILE).SelectMany(p => p.Children())
            : root.Children().Single(c => c.Tag == DATABASE).Children();
    }

    internal static Dictionary<uint, Lazy<SurfaceMap>> ReadTextures(byte[] bytes) =>
        _Textures(_Assets(bytes).Where(c => c.Tag == TEXTURE));

    private static Dictionary<uint, Lazy<SurfaceMap>> _Textures(IEnumerable<Chunk> textures) =>
        textures.Select(t => t.Children().ToArray())
            .ToDictionary(children => _Id(children.First(c => c.Tag == TEXTURE_HEADER), TEXTURE_ID),
                children => new Lazy<SurfaceMap>(() => _Texture(children.First(c => c.Tag == TEXTURE_DATA))));

    public static CookedModels Read(byte[] bytes)
    {
        var library = _Assets(bytes).ToLookup(c => c.Tag);
        var meshes = library[MESH].Select(_Mesh).ToDictionary(m => m.Id);
        var geometry = library[GEOMETRY].Select(g => g.Children().ToArray())
            .Where(children => children.Any(c => c.Tag == LEVEL_OF_DETAIL))
            .ToDictionary(children => _Id(children.First(c => c.Tag == GEOMETRY_HEADER), GEOMETRY_ID),
                children => _Id(children.First(c => c.Tag == LEVEL_OF_DETAIL), LOD_MESH));
        var materialBlocks = library[MATERIAL].Select(block =>
        {
            var children = block.Children().ToArray();
            var header = HandheldMaterialHeader.Read(children.First(c => c.Tag == MATERIAL_HEADER).Payload.Span);
            var motion = HandheldTextureScroll.Read(children.Where(c => c.Tag == MATERIAL_CHANNEL).Select(c => c.Payload));
            return (Header: header, Motion: motion);
        }).ToArray();
        var headers = Array.ConvertAll(materialBlocks, m => m.Header);
        var materials = headers.ToDictionary(h => h.Id, h => h.DiffuseId);
        var textures = _Textures(library[TEXTURE]);
        var animations = library[ANIMATION].Select(a => a.Children().ToArray()).GroupBy(ClipPath, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => new AnimationFile(g.Select(chunks => chunks.First(c => c.Tag == ANIMATION_DATA)).ToArray()), StringComparer.OrdinalIgnoreCase);
        return new(meshes, geometry, materials, textures, animations)
        {
            Scrolls = materialBlocks.Where(m => m.Motion != default).ToDictionary(m => m.Header.Id, m => m.Motion),
            HiddenMaterials = headers.Where(h => h.Hidden).Select(h => h.Id).ToHashSet(),
            Additive = headers.Where(h => h.Additive).Select(h => h.Id).ToHashSet(),
            Tint = headers.ToDictionary(h => h.Id, h => h.Tint),
            AlphaBlend = headers.Where(h => h.AlphaBlend).Select(h => h.Id).ToHashSet(),
            Opaque = headers.Where(h => h.UsesOpaquePass).Select(h => h.Id).ToHashSet(),
            Lit = headers.Where(h => h.Lit).Select(h => h.Id).ToHashSet()
        };

        static string ClipPath(Chunk[] chunks)
        {
            var text = chunks.First(c => c.Tag == ANIMATION_HEADER).Payload.Span[CLIP_PATH..];
            var end = text.IndexOf((byte)TERMINATOR);
            return System.Text.Encoding.ASCII.GetString(end < FIRST_INDEX ? text : text[..end]).Replace(WINDOWS_SEPARATOR, SEPARATOR);
        }
    }

    private IEnumerable<MeshInstance> _Hierarchy(SceneObject template, Matrix4x4 transform)
    {
        var root = Geometry.TryGetValue(template.Definition, out var mesh) ? new[] { new MeshInstance(Meshes[mesh], transform) } : [];
        return root.Concat(template.Children.SelectMany(c => _Hierarchy(c, c.Transform * transform)));
    }

    public IEnumerable<MeshPart> Visible(SceneMesh mesh) => mesh.Parts.Where(p => !HiddenMaterials.Contains(p.Material)
        && p.Positions.Length > FIRST_INDEX && p.Indices.Length > FIRST_INDEX);

    public IEnumerable<MeshInstance> DisplayedInstances(CookedScene scene, Func<SceneObject, bool>? include = null)
    {
        var templates = scene.Objects.Where(o => o.Children.Length > FIRST_INDEX && !o.Placed).ToLookup(o => o.Definition);
        return scene.Objects.Where(o => o.Placed && (include == null || include(o))).SelectMany(o => _Hierarchy(o.Children.Length > FIRST_INDEX ? o : templates[o.Definition].FirstOrDefault(o), o.Transform));
    }

    private static Vector4 _Rgba(ReadOnlySpan<byte> p) => new Vector4(p[X], p[Y], p[Z], p[W]) / byte.MaxValue;
    private static uint _Id(Chunk chunk, int offset) => BinaryPrimitives.ReadUInt32LittleEndian(chunk.Payload.Span[offset..]);

    private static SceneMesh _Mesh(Chunk mesh)
    {
        var chunks = mesh.Children().ToArray();
        return new(_Id(chunks.First(c => c.Tag == MESH_HEADER), MESH_ID),
            chunks.Where(c => c.Tag == SUBMESH).Select(_Part).ToArray());
    }

    private static MeshPart _Part(Chunk submesh)
    {
        var chunks = submesh.Children().ToDictionary(c => c.Tag);
        var header = chunks[PART_HEADER];
        var vertexCount = BinaryPrimitives.ReadUInt16LittleEndian(header.Payload.Span[VERTEX_COUNT..]);
        var indexCount = BinaryPrimitives.ReadUInt16LittleEndian(header.Payload.Span[INDEX_COUNT..]);
        var data = chunks[VERTICES].Payload;
        var indices = chunks[INDICES].Payload;
        var stride = vertexCount == EMPTY_COUNT ? EMPTY_COUNT : data.Length / vertexCount;
        if (vertexCount > NO_VERTICES && (stride < MIN_STRIDE || stride * vertexCount != data.Length)
            || indexCount * INDEX_BYTES > indices.Length)
            throw new InvalidDataException("Invalid ASAN mesh buffer layout");

        var positionScale = _Float(header.Payload.Span[POSITION_SCALE..]);
        var positions = new Vector3[vertexCount];
        var uv = new Vector2[vertexCount];
        var colors = new Vector4[vertexCount];
        Enumerable.Range(EMPTY_COUNT, vertexCount).ToList().ForEach(i =>
        {
            var vertex = data.Span[(i * stride)..];
            positions[i] = new Vector3(_Float(vertex), _Float(vertex[SECOND..]), _Float(vertex[THIRD..])) * positionScale;
            colors[i] = _Rgba(vertex[VERTEX_COLOR..]);
            uv[i] = new(_Float(vertex[VERTEX_U..]), _Float(vertex[VERTEX_V..]));
        });
        var elements = Enumerable.Range(EMPTY_COUNT, indexCount)
            .Select(i => (int)BinaryPrimitives.ReadUInt16LittleEndian(indices.Span[(i * INDEX_BYTES)..])).ToArray();
        if (elements.Any(i => i >= vertexCount))
            throw new InvalidDataException("ASAN mesh index outside vertex array");

        return new(_Id(header, PART_MATERIAL), positions, uv, colors, elements);
    }

    private static SurfaceMap _Texture(Chunk container)
    {
        var header = container.Payload.Span;
        if (!header.StartsWith(CTPK_MAGIC))
            throw new InvalidDataException("Missing CTPK texture header");

        var width = BinaryPrimitives.ReadUInt16LittleEndian(header[TEXTURE_WIDTH..]);
        var height = BinaryPrimitives.ReadUInt16LittleEndian(header[TEXTURE_HEIGHT..]);
        var format = BinaryPrimitives.ReadUInt32LittleEndian(header[TEXTURE_FORMAT..]);
        if (width == EMPTY_COUNT || height == EMPTY_COUNT || width > MAX_TEXTURE_SIZE || height > MAX_TEXTURE_SIZE
            || width % TILE_EDGE != EMPTY_COUNT || height % TILE_EDGE != EMPTY_COUNT || format >= FORMAT_COUNT)
            throw new InvalidDataException("Unsupported CTPK texture layout");

        var offset = BinaryPrimitives.ReadInt32LittleEndian(header[DATA_OFFSET..]);
        var length = PicaTexture.Size(format, width, height);
        var rgba = new byte[width * height * TEXEL_BYTES];
        PicaTexture.Decode(header.Slice(offset, length), format, width, height, rgba);
        var rowBytes = width * TEXEL_BYTES;
        var upright = new byte[rgba.Length];
        Enumerable.Range(EMPTY_COUNT, height).ToList().ForEach(y =>
            rgba.AsSpan((height - LAST_ROW - y) * rowBytes, rowBytes).CopyTo(upright.AsSpan(y * rowBytes)));
        return new(width, height, upright);
    }

    private static float _Float(ReadOnlySpan<byte> data) => BinaryPrimitives.ReadSingleLittleEndian(data);
    private static readonly byte[] CTPK_MAGIC = "CTPK"u8.ToArray();
}
