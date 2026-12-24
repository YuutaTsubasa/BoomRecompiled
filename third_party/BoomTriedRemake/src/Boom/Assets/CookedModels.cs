using System.Buffers.Binary;
using System.Numerics;
using Boom.Ctr.Gpu;

namespace Boom.Remake.Assets;

internal sealed record MeshPart(uint Material, Vector3[] Positions, Vector3[] Normals, Vector2[] TexCoords, Vector4[] Colors, int[] Indices, Lazy<VertexSkin[]?> Skin);
internal sealed record SurfaceMap(int Width, int Height, byte[] Rgba);
internal sealed record SceneMesh(uint Id, MeshPart[] Parts);
internal sealed record MeshInstance(SceneObject Item, SceneMesh Mesh, Matrix4x4 Transform);
internal sealed record CookedModels(Dictionary<uint, SceneMesh> Meshes, Dictionary<uint, uint> Geometry, Dictionary<uint, uint> Materials, Dictionary<uint, Lazy<SurfaceMap>> Textures,
    Dictionary<uint, Lazy<Skeleton>> Skeletons, Dictionary<string, AnimationFile> Animations)
{
    private const int MESH_ID = 17;
    private const int GEOMETRY_ID = 25, BOUNDS_MIN = 1, BOUNDS_MAX = 13;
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
    private const int CLIP_PATH = 33, SKIN_STRIDE = 44, JOINTS = 36, WEIGHTS = 40;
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
    public Dictionary<uint, (Vector3 Min, Vector3 Max)> Bounds { get; init; } = [];

    private Chunk[] Emitters { get; init; } = [];
    public CookedBurst Burst(string name)
    {
        const int EMITTER_ID = 25;
        var id = Xmb.Hash(name);
        return CookedBurst.Read(Emitters.Single(e => _Id(e.Children().First(c => c.Tag == "EMIH"), EMITTER_ID) == id));
    }

    private static IEnumerable<Chunk> _Assets(byte[] bytes)
    {
        var root = Chunk.Children(bytes).Single(c => c.Tag is "ASAN" or "FORM");
        return root.Tag == "FORM" ? root.Children().Where(c => c.Tag == "PROF").SelectMany(p => p.Children())
            : root.Children().Single(c => c.Tag == "ASDB").Children();
    }

    private static string _TextureName(Chunk header)
    {
        const int OFFSET = 12, LENGTH = 32;
        return System.Text.Encoding.ASCII.GetString(header.Payload.Span.Slice(OFFSET, LENGTH)).TrimEnd('\0');
    }

    private static Dictionary<uint, Lazy<SurfaceMap>> _Textures(IEnumerable<Chunk> textures, Func<string, Func<SurfaceMap>, SurfaceMap>? load) =>
        textures.Select(t => t.Children().ToArray())
            .ToDictionary(children => _Id(children.First(c => c.Tag == "TXRH"), TEXTURE_ID),
                children => new Lazy<SurfaceMap>(() =>
                {
                    SurfaceMap Original() => _Texture(children.First(c => c.Tag == "T3DS"));
                    return load == null ? Original() : load(_TextureName(children.Single(c => c.Tag == "TXRH")), Original);
                }));

    public static SurfaceMap Texture(DiscAsset source, string name)
    {
        using var stream = new MemoryStream(checked((int)source.Bytes));
        source.Copy(stream);
        return Texture(stream.GetBuffer(), name);
    }

    public static SurfaceMap Texture(byte[] archive, string name)
    {
        var texture = _TextureChunks(archive, name);
        return _Texture(texture.Single(c => c.Tag == "T3DS"));
    }

    public static uint TextureId(byte[] archive, string name) => _Id(_TextureChunks(archive, name).Single(c => c.Tag == "TXRH"), TEXTURE_ID);

    private static Chunk[] _TextureChunks(byte[] archive, string name) => _Assets(archive).Where(c => c.Tag == "TEXR").Select(c => c.Children().ToArray())
        .Single(children => _TextureName(children.Single(c => c.Tag == "TXRH")) == name);

    public static CookedModels Read(byte[] bytes) => Read(bytes, null);

    public static CookedModels Read(byte[] bytes, Func<string, Func<SurfaceMap>, SurfaceMap>? load)
    {
        var library = _Assets(bytes).ToLookup(c => c.Tag);
        var meshes = library["MESH"].Select(_Mesh).ToDictionary(m => m.Id);
        var geometry = library["GEOB"].Select(g => g.Children().ToArray())
            .Where(children => children.Any(c => c.Tag == "GLOD"))
            .ToDictionary(children => _Id(children.First(c => c.Tag == "GEOH"), GEOMETRY_ID),
                children => _Id(children.First(c => c.Tag == "GLOD"), LOD_MESH));
        var materialBlocks = library["MATL"].Select(block =>
        {
            var children = block.Children().ToArray();
            var header = HandheldMaterialHeader.Read(children.First(c => c.Tag == "MTLH").Payload.Span);
            var motion = HandheldTextureScroll.Read(children.Where(c => c.Tag == "MTLC").Select(c => c.Payload));
            return (Header: header, Motion: motion);
        }).ToArray();
        var headers = Array.ConvertAll(materialBlocks, m => m.Header);
        var materials = headers.ToDictionary(h => h.Id, h => h.DiffuseId);
        var textures = _Textures(library["TEXR"], load);
        var skeletons = library["GEOB"].Select(g => g.Children().ToArray()).Where(g => g.Any(c => c.Tag == "SKEL"))
            .ToDictionary(g => _Id(g.First(c => c.Tag == "GEOH"), GEOMETRY_ID), g => new Lazy<Skeleton>(() => Skeleton.Read(g.First(c => c.Tag == "SKEL"))));
        var animations = library["ANIF"].Select(a => a.Children().ToArray()).GroupBy(ClipPath, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => new AnimationFile(g.Select(chunks => chunks.First(c => c.Tag == "ANID")).ToArray()), StringComparer.OrdinalIgnoreCase);
        return new(meshes, geometry, materials, textures, skeletons, animations)
        {
            Scrolls = materialBlocks.Where(m => m.Motion != default).ToDictionary(m => m.Header.Id, m => m.Motion),
            Emitters = library["EMIT"].ToArray(),
            Bounds = library["GEOB"].Select(g => g.Children().First(h => h.Tag == "GEOH")).ToDictionary(h => _Id(h, GEOMETRY_ID),
                h => (Bound(h.Payload.Span[BOUNDS_MIN..]), Bound(h.Payload.Span[BOUNDS_MAX..]))),
            HiddenMaterials = headers.Where(h => h.Hidden).Select(h => h.Id).ToHashSet(),
            Additive = headers.Where(h => h.Additive).Select(h => h.Id).ToHashSet(),
            Tint = headers.ToDictionary(h => h.Id, h => h.Tint),
            AlphaBlend = headers.Where(h => h.AlphaBlend).Select(h => h.Id).ToHashSet(),
            Opaque = headers.Where(h => h.UsesOpaquePass).Select(h => h.Id).ToHashSet(),
            Lit = headers.Where(h => h.Lit).Select(h => h.Id).ToHashSet()
        };

        static Vector3 Bound(ReadOnlySpan<byte> p) => new(_Float(p), _Float(p[SECOND..]), _Float(p[THIRD..]));
        static string ClipPath(Chunk[] chunks)
        {
            var text = chunks.First(c => c.Tag == "ANIH").Payload.Span[CLIP_PATH..];
            var end = text.IndexOf((byte)default);
            return System.Text.Encoding.ASCII.GetString(end < default(int) ? text : text[..end]).Replace('\\', '/');
        }
    }

    public MeshInstance[] Instances(CookedScene scene) => scene.Objects
        .Where(item => item.Placed && Geometry.ContainsKey(item.Definition))
        .Select(item => new MeshInstance(item, Meshes[Geometry[item.Definition]], item.Transform)).ToArray();

    public IEnumerable<MeshInstance> Hierarchy(SceneObject item, SceneObject template, Matrix4x4 transform)
    {
        var root = Geometry.TryGetValue(template.Definition, out var mesh) ? new[] { new MeshInstance(item, Meshes[mesh], transform) } : [];
        return root.Concat(template.Children.SelectMany(c => Hierarchy(item, c, c.Transform * transform)));
    }
    public AnimationFile Animation(string path)
    {
        const int PATH_BYTES = 63;
        return Animations[path[..Math.Min(path.Length, PATH_BYTES)]];
    }

    public IEnumerable<MeshPart> Visible(SceneMesh mesh) => mesh.Parts.Where(p => !HiddenMaterials.Contains(p.Material)
        && p.Positions.Length > default(int) && p.Indices.Length > default(int));

    public IEnumerable<MeshInstance> DisplayedInstances(CookedScene scene, Func<SceneObject, bool>? include = null)
    {
        var templates = scene.Objects.Where(o => o.Children.Length > default(int) && !o.Placed).ToLookup(o => o.Definition);
        return scene.Objects.Where(o => o.Placed && (include == null || include(o))).SelectMany(o => Hierarchy(o, o.Children.Length > default(int) ? o : templates[o.Definition].FirstOrDefault() ?? o, o.Transform));
    }

    private static Vector4 _Rgba(ReadOnlySpan<byte> p) => new Vector4(p[X], p[Y], p[Z], p[W]) / byte.MaxValue;
    private static uint _Id(Chunk chunk, int offset) => BinaryPrimitives.ReadUInt32LittleEndian(chunk.Payload.Span[offset..]);

    private static SceneMesh _Mesh(Chunk mesh)
    {
        var chunks = mesh.Children().ToArray();
        return new(_Id(chunks.First(c => c.Tag == "MSHH"), MESH_ID),
            chunks.Where(c => c.Tag == "SMSH").Select(_Part).ToArray());
    }

    private static MeshPart _Part(Chunk submesh)
    {
        var chunks = submesh.Children().ToDictionary(c => c.Tag);
        var header = chunks["MHDR"];
        var vertexCount = BinaryPrimitives.ReadUInt16LittleEndian(header.Payload.Span[VERTEX_COUNT..]);
        var indexCount = BinaryPrimitives.ReadUInt16LittleEndian(header.Payload.Span[INDEX_COUNT..]);
        var data = chunks["MVTX"].Payload;
        var indices = chunks["MIDX"].Payload;
        var stride = vertexCount == default ? default : data.Length / vertexCount;
        if (vertexCount > default(ushort) && (stride < MIN_STRIDE || stride * vertexCount != data.Length)
            || indexCount * INDEX_BYTES > indices.Length)
            throw new InvalidDataException("Invalid ASAN mesh buffer layout");
        var positionScale = _Float(header.Payload.Span[POSITION_SCALE..]);
        var positions = new Vector3[vertexCount];
        var normals = new Vector3[vertexCount];
        var uv = new Vector2[vertexCount];
        var colors = new Vector4[vertexCount];
        Enumerable.Range(default, vertexCount).ToList().ForEach(i =>
        {
            var vertex = data.Span[(i * stride)..];
            positions[i] = new Vector3(_Float(vertex), _Float(vertex[SECOND..]), _Float(vertex[THIRD..])) * positionScale;
            var normal = new Vector3(_Float(vertex[NORMAL..]), _Float(vertex[(NORMAL + SECOND)..]), _Float(vertex[(NORMAL + THIRD)..]));
            normals[i] = normal.LengthSquared() > default(float) ? Vector3.Normalize(normal) : Vector3.UnitY;
            colors[i] = _Rgba(vertex[VERTEX_COLOR..]);
            uv[i] = new(_Float(vertex[VERTEX_U..]), _Float(vertex[VERTEX_V..]));
        });
        var elements = Enumerable.Range(default, indexCount)
            .Select(i => (int)BinaryPrimitives.ReadUInt16LittleEndian(indices.Span[(i * INDEX_BYTES)..])).ToArray();
        if (elements.Any(i => i >= vertexCount))
            throw new InvalidDataException("ASAN mesh index outside vertex array");
        return new(_Id(header, PART_MATERIAL), positions, normals, uv, colors, elements, new(() =>
        {
            if (stride != SKIN_STRIDE || !chunks.TryGetValue("MPAL", out var palette))
                return null;
            var bones = Enumerable.Range(default, palette.Payload.Length / INDEX_BYTES)
                .Select(i => (int)BinaryPrimitives.ReadUInt16LittleEndian(palette.Payload.Span[(i * INDEX_BYTES)..])).ToArray();
            return Enumerable.Range(default, vertexCount).Select(i =>
            {
                var vertex = data.Span[(i * stride)..];
                var weights = new Vector4(vertex[WEIGHTS + X], vertex[WEIGHTS + Y], vertex[WEIGHTS + Z], vertex[WEIGHTS + W]);
                var sum = Vector4.Dot(weights, Vector4.One);
                var joints = vertex[JOINTS..];
                return new VertexSkin(Bone(joints[X], weights.X), Bone(joints[Y], weights.Y), Bone(joints[Z], weights.Z), Bone(joints[W], weights.W),
                    sum > default(float) ? weights / sum : Vector4.UnitX);
            }).ToArray();

            int Bone(byte index, float weight) => weight == default ? default : bones[index];
        }));
    }

    private static SurfaceMap _Texture(Chunk container)
    {
        var header = container.Payload.Span;
        if (!header.StartsWith(CTPK_MAGIC))
            throw new InvalidDataException("Missing CTPK texture header");
        var width = BinaryPrimitives.ReadUInt16LittleEndian(header[TEXTURE_WIDTH..]);
        var height = BinaryPrimitives.ReadUInt16LittleEndian(header[TEXTURE_HEIGHT..]);
        var format = BinaryPrimitives.ReadUInt32LittleEndian(header[TEXTURE_FORMAT..]);
        if (width == default || height == default || width > MAX_TEXTURE_SIZE || height > MAX_TEXTURE_SIZE
            || width % TILE_EDGE != default || height % TILE_EDGE != default || format >= FORMAT_COUNT)
            throw new InvalidDataException("Unsupported CTPK texture layout");
        var offset = BinaryPrimitives.ReadInt32LittleEndian(header[DATA_OFFSET..]);
        var length = PicaTexture.Size(format, width, height);
        var rgba = new byte[width * height * TEXEL_BYTES];
        PicaTexture.Decode(header.Slice(offset, length), format, width, height, rgba);
        var rowBytes = width * TEXEL_BYTES;
        var upright = new byte[rgba.Length];
        Enumerable.Range(default, height).ToList().ForEach(y =>
            rgba.AsSpan((height - LAST_ROW - y) * rowBytes, rowBytes).CopyTo(upright.AsSpan(y * rowBytes)));
        return new(width, height, upright);
    }

    private static float _Float(ReadOnlySpan<byte> data) => BinaryPrimitives.ReadSingleLittleEndian(data);
    private static readonly byte[] CTPK_MAGIC = "CTPK"u8.ToArray();
}
