using static BitHelper;

namespace Boom.Wiiu.Gpu;

internal sealed class GlSurface
{
    private const int UNCHECKED_FRAME = -1;

    public uint Tex;
    public uint Target;
    public uint Address, Width, Height, Layers, Format;
    public int Scale = RenderQuality.NATIVE;
    internal int RenderWidth => (int)Width * Scale;
    internal int RenderHeight => (int)Height * Scale;
    public bool IsDepth;
    public GlFormat Fmt;
    public bool GpuWritten;
    public uint WriterTileMode;
    public bool Dirty = true;
    public uint ByteSize, WriteBackSize, MipAddress, MipBytes;
    public long LastUse, CheckedFrame = UNCHECKED_FRAME;
    public ulong ContentHash;
}

internal static unsafe partial class Surfaces
{
    private struct Invalidation(uint address, uint size, bool all) : IPixelVisitor
    {
        private Dictionary<SurfaceKey, GlSurface>.ValueCollection.Enumerator _entries = CACHE.Values.GetEnumerator();

        public void Visit(int index)
        {
            if (!_entries.MoveNext()) return;

            var surface = _entries.Current;
            if (surface.GpuWritten && surface.WriteBackSize == EMPTY_RANGE) return;

            var bytes = surface.GpuWritten ? surface.WriteBackSize : Math.Max(surface.ByteSize, surface.Width * surface.Height * (uint)surface.Fmt.Bits / BITS_PER_BYTE);
            var end = (ulong)surface.Address + bytes;
            var mipOverlap = surface.MipBytes != 0 && address < (ulong)surface.MipAddress + surface.MipBytes && (ulong)address + size > surface.MipAddress;
            if (!all && !mipOverlap && (address >= end || (ulong)address + size <= surface.Address)) return;

            surface.Dirty = true;
        }
    }

    private struct TextureSamples(byte* data, uint size, ulong seed) : IPixelVisitor
    {
        public ulong Hash = seed;

        public void Visit(int index)
        {
            var offset = Without((uint)((ulong)size * (ulong)index / SAMPLE_COUNT), ALIGNMENT_MASK);
            Hash = Xor(Hash, *(ulong*)(data + offset)) * HASH_PRIME;
        }
    }

    private const uint CUBE_FACES = 6u, DEFAULT_LAYERS = 1u;
    private const int VOLUME = 2, CUBE = 3, ARRAY_1D = 4, ARRAY_2D = 5, ARRAY_MSAA = 7, TEXTURE_COUNT = 1;
    private const int MIP_LEVELS = 1, BASE_MIP = 0, LINEAR_ALIGNED = 1, MIN_SIZE = 1;
    private const int HOST_ONLY = 0, SINGLE_LAYER = 1, DIMENSION_2D = 1, RGBA8 = 0x1A, RGBA_BITS = 32;
    private const int FORMAT_MASK = 0x3F, PITCH_SHIFT = 8, SWIZZLE_SHIFT = 24;
    private const uint MIN_BYTES = 8u, ALIGNMENT_MASK = 7u;
    private const int FIRST_SAMPLE = 0, SAMPLE_BYTES = 8, BITS_PER_BYTE = 8, NO_ADDRESS = 0, EMPTY_RANGE = 0;
    private const int FIRST_ENTRY = 0;

    private const int SAMPLE_COUNT = 256;
    private const ulong HASH_BASIS = 0xCBF29CE484222325ul, HASH_PRIME = 0x100000001B3ul;

    private const string WARNING = "[gpu] {0}";
    private const string TARGET_FORMAT = "unsupported target format 0x{0:X}";
    private const string DEPTH_LABEL = " depth";
    private const string LINEAR_TARGET = "[gpu] linear render target 0x{0:X8} {1}x{2} format 0x{3:X}{4}";
    private const string CPU_MIP = "copy from a CPU-written mip level";
    private const string CPU_DEPTH = "copy from a CPU-written depth surface";
    private const string REUSED_MEMORY = "texture 0x{0:X8} {1}x{2} f{3:X} reuses render-target memory (f{4:X}): reading memory";
    private const string TEXTURE_FORMAT = "unsupported texture format 0x{0:X}";
    private const string TILE_MODE = "texture tile mode {0} treated as 2D thin1";

    private static readonly Dictionary<SurfaceKey, GlSurface> CACHE = new();
    private static readonly HashSet<string> WARNED = new();
    private static readonly Dictionary<(uint, uint, uint), GlSurface> ALIAS_BY_ADDRESS = new();
    private static readonly SurfaceWriters<GlSurface> GPU_WRITTEN_AT = new();

    public static long Frame;

    private static void _Warn(string s)
    {
        lock (WARNED) if (WARNED.Add(s)) Log.Write(string.Format(WARNING, s));
    }

    private static uint _Layers(SurfaceDesc d) => d.Dim switch
    {
        CUBE => CUBE_FACES,
        ARRAY_1D or ARRAY_2D or ARRAY_MSAA or VOLUME => Math.Max(MIN_SIZE, d.Depth),
        _ => DEFAULT_LAYERS,
    };

    private static uint _GlTarget(uint dim) => dim switch
    {
        VOLUME => Gl.TEXTURE_3D,
        CUBE => Gl.TEXTURE_CUBE_MAP,
        ARRAY_1D or ARRAY_2D or ARRAY_MSAA => Gl.TEXTURE_2D_ARRAY,
        _ => Gl.TEXTURE_2D,
    };

    public static TexKind Kind(uint dim) => dim switch
    {
        VOLUME => TexKind.Tex3D,
        CUBE => TexKind.Cube,
        ARRAY_1D or ARRAY_2D or ARRAY_MSAA => TexKind.Tex2DArray,
        _ => TexKind.Tex2D,
    };

    private static GlSurface _Create(uint addr, uint w, uint h, uint layers, uint dim, uint format, bool depth, GlFormat fmt, int levels = MIP_LEVELS, int scale = RenderQuality.NATIVE)
    {
        var s = new GlSurface { Address = addr, Width = w, Height = h, Layers = layers, Format = format, IsDepth = depth, Fmt = fmt, Target = _GlTarget(dim) };
        uint tex;
        Gl.CreateTextures(s.Target, TEXTURE_COUNT, &tex);
        s.Tex = tex;
        s.Scale = scale;
        if (s.Target is Gl.TEXTURE_2D_ARRAY or Gl.TEXTURE_3D) Gl.TextureStorage3D(tex, MIP_LEVELS, fmt.Internal, (int)w, (int)h, (int)layers);
        else Gl.TextureStorage2D(tex, levels, fmt.Internal, s.RenderWidth, s.RenderHeight);
        Gl.TextureParameteri(tex, Gl.TEXTURE_MAX_LEVEL, levels - 1);
        return s;
    }

    public static GlSurface? Target(TargetDesc t, bool copy = false)
    {
        var d = t.Surface;
        var fmt = GlFormat.From(d.Format, t.IsDepth);
        if (fmt is null) { _Warn(string.Format(TARGET_FORMAT, d.Format)); return null; }

        var w = Math.Max(MIN_SIZE, ShiftRight(d.Width, (int)t.Mip));
        var h = Math.Max(MIN_SIZE, ShiftRight(d.Height, (int)t.Mip));
        var addr = t.Mip == 0 ? d.Image : d.MipPtr + d.MipOffset(t.Struct, (int)t.Mip);
        var layers = _Layers(d);
        var scale = fmt.Value.Compressed ? RenderQuality.NATIVE : RenderQuality.CURRENT.Scale(w, h, d.Format, t.IsDepth, d.Dim, copy);
        var key = new SurfaceKey(addr, w, h, layers, d.Format, _GlTarget(d.Dim), t.IsDepth, MIP_LEVELS, scale);
        if (!CACHE.TryGetValue(key, out var s))
        {
            s = _Create(addr, w, h, layers, d.Dim, d.Format, t.IsDepth, fmt.Value, scale: scale);
            CACHE[key] = s;
            if (d.TileMode <= LINEAR_ALIGNED) Log.Write(string.Format(LINEAR_TARGET, addr, w, h, d.Format, (t.IsDepth ? DEPTH_LABEL : string.Empty)));
        }

        if (!s.GpuWritten) _Retire(GPU_WRITTEN_AT.Publish(key, s));

        s.WriteBackSize = EMPTY_RANGE;
        s.WriterTileMode = d.TileMode;
        s.GpuWritten = true;
        s.Dirty = false;
        s.LastUse = Frame;
        return s;
    }

    public static GlSurface? Texture(uint texStruct, out TexKind kind)
    {
        var d = SurfaceDesc.Read(texStruct);
        kind = Kind(d.Dim);
        return _FromMemory(d, texStruct);
    }

    public static GlSurface? TextureOrTarget(uint surfStruct, SurfaceDesc d, uint mip, bool depth)
    {
        var addr = mip == 0 ? d.Image : d.MipPtr + d.MipOffset(surfStruct, (int)mip);
        var gpu = _FindGpuWritten(addr, Math.Max(MIN_SIZE, ShiftRight(d.Width, (int)mip)), Math.Max(MIN_SIZE, ShiftRight(d.Height, (int)mip)));
        if (mip == BASE_MIP && !depth && gpu is { IsDepth: false } && Tiling.ReplacesTiledWriter(d.TileMode, d.Use, gpu.WriterTileMode))
        {
            var staleWriter = GPU_WRITTEN_AT.Forget(addr, d.Width, d.Height);
            _Retire(staleWriter);
            gpu = null;
        }

        if (gpu is not null && (mip != BASE_MIP || !gpu.Fmt.Compressed || _CanReuse(gpu, d, true))) return gpu;

        if (mip != 0) { _Warn(CPU_MIP); return null; }

        if (depth) { _Warn(CPU_DEPTH); return null; }

        return _FromMemory(d, alwaysCheck: true);
    }

    public static void Alias(uint addr, uint w, uint h, GlSurface s)
    {
        ALIAS_BY_ADDRESS[(addr, w, h)] = s;
    }

    public static GlSurface Standalone(int w, int h, uint internalFormat) =>
        _Create(HOST_ONLY, (uint)w, (uint)h, SINGLE_LAYER, DIMENSION_2D, RGBA8, false, new GlFormat(internalFormat, Gl.RGBA, Gl.UNSIGNED_BYTE, false, RGBA_BITS, false, false));

    private static void _Retire(GlSurface? previous)
    {
        if (previous is null) return;

        previous.GpuWritten = false;
        previous.Dirty = true;
        previous.WriteBackSize = EMPTY_RANGE;
    }

    private static bool _CanReuse(GlSurface gpu, SurfaceDesc d, bool copy)
    {
        if (gpu.Format != d.Format || gpu.Target != _GlTarget(d.Dim) || gpu.Layers != _Layers(d)) return false;

        if ((!copy && !gpu.Dirty) || gpu.WriteBackSize == EMPTY_RANGE || gpu.Address != d.Image) return true;

        if (gpu.WriteBackSize == d.ImageSize && gpu.ContentHash == _SampleHash(d))
        {
            gpu.Dirty = false;
            return true;
        }

        _Retire(GPU_WRITTEN_AT.Forget(d.Image, d.Width, d.Height));
        return false;
    }

    private static bool _MatchesFormat(GlSurface gpu, SurfaceDesc d, GlFormat? fmt) =>
        Mask(gpu.Format, FORMAT_MASK) == Mask(d.Format, FORMAT_MASK) ||
        (fmt is { Compressed: false } f && gpu.Fmt.Bits == f.Bits);

    private static GlSurface? _Buffered(SurfaceDesc d, GlFormat? fmt)
    {
        var key = (d.Image, d.Width, d.Height);
        if (ALIAS_BY_ADDRESS.TryGetValue(key, out var alias)) return alias;

        if (GPU_WRITTEN_AT.Find(d.Image, d.Width, d.Height) is not { } gpu) return null;

        if (gpu.Fmt.Compressed) return _CanReuse(gpu, d, false) ? gpu : null;

        if (_MatchesFormat(gpu, d, fmt)) return gpu;

        _Warn(string.Format(REUSED_MEMORY, d.Image, d.Width, d.Height, d.Format, gpu.Format));
        return null;
    }

    private static GlSurface? _FromMemory(SurfaceDesc d, uint texture = NO_ADDRESS, bool alwaysCheck = false)
    {
        var layers = _Layers(d);
        var fmt = GlFormat.From(d.Format, false);
        var buffered = _Buffered(d, fmt);
        if (buffered != null)
        {
            buffered.LastUse = Frame;
            return buffered;
        }

        if (fmt is null) { _Warn(string.Format(TEXTURE_FORMAT, d.Format)); return null; }

        Span<SurfaceDesc> mips = _HasCubeMips(d, texture) ? stackalloc SurfaceDesc[(int)d.Mips] : [];
        var levels = _CubeLevels(d, fmt.Value, texture, mips, MIP_LEVELS, BASE_MIP);
        var tkey = new SurfaceKey(d.Image, d.Width, d.Height, layers, d.Format, _GlTarget(d.Dim), false, levels);
        if (!CACHE.TryGetValue(tkey, out var s))
        {
            s = _Create(d.Image, d.Width, d.Height, layers, d.Dim, d.Format, false, fmt.Value, levels);
            CACHE[tkey] = s;
        }

        s.LastUse = Frame;
        if (!s.GpuWritten && (alwaysCheck || s.CheckedFrame != Frame))
        {
            s.CheckedFrame = Frame;
            var h = _SampleHash(d);
            if (levels > MIP_LEVELS)
            {
                s.MipAddress = d.MipPtr;
                s.MipBytes = d.MipSize;
                h = Xor(h * HASH_PRIME, _SampleHash(d with { Image = d.MipPtr, ImageSize = d.MipSize }));
            }

            if (h != s.ContentHash) { s.Dirty = true; s.ContentHash = h; }
        }

        if (s.Dirty && !s.GpuWritten)
        {
            s.ByteSize = d.ImageSize;
            _Upload(s, d, BASE_MIP);
            if (levels > MIP_LEVELS) _UploadCubeMips(s, mips[..levels], MIP_LEVELS);
            s.Dirty = false;
        }

        return s;
    }

    private static ulong _SampleHash(SurfaceDesc d)
    {
        ulong seed = Xor(Xor(Xor(HASH_BASIS, d.TileMode), ShiftLeft((ulong)d.Pitch, PITCH_SHIFT)), ShiftLeft((ulong)d.Swizzle, SWIZZLE_SHIFT));
        var size = Without(Math.Max(MIN_BYTES, d.ImageSize), ALIGNMENT_MASK);
        var data = M.Base + d.Image;
        var samples = new TextureSamples(data, size, seed);
        PixelTraversal.Apply(ref samples, FIRST_SAMPLE, SAMPLE_COUNT);
        return Xor(samples.Hash, *(ulong*)(data + size - SAMPLE_BYTES));
    }

    private static GlSurface? _FindGpuWritten(uint addr, uint w, uint h)
    {
        if (ALIAS_BY_ADDRESS.TryGetValue((addr, w, h), out var a)) return a;

        return GPU_WRITTEN_AT.Find(addr, w, h);
    }

    public static void Invalidate(uint addr, uint size)
    {
        var affected = new Invalidation(addr, size, false);
        PixelTraversal.Apply(ref affected, FIRST_ENTRY, CACHE.Count);
    }

    public static void InvalidateAll()
    {
        var affected = new Invalidation(NO_ADDRESS, EMPTY_RANGE, true);
        PixelTraversal.Apply(ref affected, FIRST_ENTRY, CACHE.Count);
    }
}
