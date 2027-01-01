using static BitHelper;
using Boom.Wiiu.Gpu;

namespace Boom.Ctr.Gpu;

public static unsafe partial class Pica
{
    private sealed class Texture
    {
        public uint Gl;
        public byte[] Snapshot = [];
        public long Checked = PRIOR_FRAME;
    }
    private const int PRIOR_FRAME = -1, VRAM_END = 0x18600000, HEAP_END = 0x30000000, VRAM_SIZE = 0x600000;
    private const int VRAM_BASE = 0x18000000, HEAP_SIZE = 0x0C000000, HEAP_BASE = 0x20000000;
    private const int FLOAT_VECTORS = 96, INT_VECTORS = 4, COMBINER_COUNT = 6, VEC_BYTES = 16;
    private const int FRAGMENT_EXTRAS = 3, FLOAT_BYTES = 4, LUT_WIDTH = 256, LUT_HEIGHT = 24, GL_COUNT = 1;
    private const int LEVELS = 1, PLACEHOLDER_SIZE = 1, GL_VERSION = 0x1F02, GL_RENDERER = 0x1F01;
    private const int MAX_COMMAND_BYTES = 0x1000000, WORD_BYTES = 4;

    private const string WARNING_FORMAT = "[pica] {0}";
    private const string DRIVER_INFO = "[gpu] {0}{1} on {2}", OPENGL = "OpenGL ";
    private const string COMMAND_ERROR = "command list at 0x{0:X8} unmapped";
    private const string PRESENT_ERROR = "[gpu] present: {0}";

    public static readonly uint[] REGS = new uint[0x400];
    private static readonly uint[] CODE = new uint[4096];
    private static readonly uint[] SWIZZLE = new uint[128];
    private static readonly float[] FLOAT_UNIFORMS = new float[96 * 4];
    private static readonly float[][] DEFAULTS = Enumerable.Range(0, 16).Select(_ => new float[] { 0, 0, 0, 1 }).ToArray();
    private static int _uniformCounter, _defaultCounter, _defaultIndex;
    private static readonly uint[] UNIFORM_BUFFER = new uint[4], DEFAULT_BUFFER = new uint[3];
    private static bool _codeDirty = true;
    private static ulong _codeHash;
    public static long Frame, Draws;
    private static readonly long DUMP_FROM = long.TryParse(Environment.GetEnvironmentVariable("BOOM_PICA_DUMP"), out var d) ? d : 0;
    private static int _dumped, _traceVerts, _traceLines, _uniLog;
    public static readonly Dictionary<string, int> SKIPS = new();
    private static readonly bool NO_CULL = Environment.GetEnvironmentVariable("BOOM_PICA_NOCULL") == "1";
    private static void _Skip(string why) { lock (SKIPS) SKIPS[why] = SKIPS.GetValueOrDefault(why) + 1; }
    private static readonly long TRACE_FRAME = long.TryParse(Environment.GetEnvironmentVariable("BOOM_PICA_TRACE"), out var tf) ? tf : 0;
    private static readonly HashSet<string> WARNED = new();

    private static uint _vao, _vertexBuffer, _indexBuffer, _vsUbo, _fsUbo, _lightUbo, _lutTex, _emptyTex, _emptyCube;
    private static readonly Dictionary<(ulong, PicaFragment.Signature), uint> PROGRAMS = new();
    private static readonly Dictionary<ulong, string> VS_SOURCES = new();

    public static void Warn(string what)
    {
        lock (WARNED) if (WARNED.Add(what)) Runtime.Log(string.Format(WARNING_FORMAT, what));
    }

    public static uint ToVirtual(uint pa)
    {
        if (pa is >= VRAM_BASE and < VRAM_END) return pa - VRAM_BASE + Runtime.VRAM_BASE;

        return pa is >= HEAP_BASE and < HEAP_END ? pa - HEAP_BASE + Runtime.LINEAR_HEAP_BASE : pa;
    }

    public static uint ToPhysical(uint va)
    {
        if (va is >= Runtime.VRAM_BASE and < Runtime.VRAM_BASE + VRAM_SIZE) return va - Runtime.VRAM_BASE + VRAM_BASE;

        return va is >= Runtime.LINEAR_HEAP_BASE and < Runtime.LINEAR_HEAP_BASE + HEAP_SIZE
            ? va - Runtime.LINEAR_HEAP_BASE + HEAP_BASE : va;
    }

    internal static void Init()
    {
        if (!Vulkan.Requested) Gl.LoadSurfaceClear();

        uint x;
        Gl.CreateVertexArrays(GL_COUNT, &x); _vao = x;
        Gl.CreateBuffers(GL_COUNT, &x); _vertexBuffer = x;
        Gl.CreateBuffers(GL_COUNT, &x); _indexBuffer = x;
        Gl.CreateBuffers(GL_COUNT, &x); _vsUbo = x;
        Gl.CreateBuffers(GL_COUNT, &x); _fsUbo = x;
        Gl.NamedBufferData(_vsUbo, FLOAT_VECTORS * VEC_BYTES + INT_VECTORS * VEC_BYTES + VEC_BYTES + VEC_BYTES, null, Gl.DYNAMIC_DRAW);
        Gl.NamedBufferData(_fsUbo, COMBINER_COUNT * VEC_BYTES + VEC_BYTES * FRAGMENT_EXTRAS, null, Gl.DYNAMIC_DRAW);
        Gl.CreateBuffers(GL_COUNT, &x); _lightUbo = x;
        Gl.NamedBufferData(_lightUbo, PicaLighting.DATA.Length * FLOAT_BYTES, null, Gl.DYNAMIC_DRAW);
        Gl.CreateTextures(Gl.TEXTURE_2D, GL_COUNT, &x); _lutTex = x;
        Gl.TextureStorage2D(_lutTex, LEVELS, Gl.RG32F, LUT_WIDTH, LUT_HEIGHT);
        Gl.CreateTextures(Gl.TEXTURE_2D, GL_COUNT, &x); _emptyTex = x;
        Gl.TextureStorage2D(_emptyTex, LEVELS, Gl.RGBA8, PLACEHOLDER_SIZE, PLACEHOLDER_SIZE);
        Gl.CreateTextures(Gl.TEXTURE_CUBE_MAP, GL_COUNT, &x); _emptyCube = x;
        Gl.TextureStorage2D(_emptyCube, LEVELS, Gl.RGBA8, PLACEHOLDER_SIZE, PLACEHOLDER_SIZE);
        Gl.ClipControl(Gl.LOWER_LEFT, Gl.ZERO_TO_ONE);
        Gl.BindVertexArray(_vao);
        Display.InitPresent();
        Runtime.Log(string.Format(DRIVER_INFO, Vulkan.Requested ? string.Empty : OPENGL, Gl.Str(GL_VERSION), Gl.Str(GL_RENDERER)));
    }

    public static void ProcessCommandList(uint address, uint size)
    {
        var va = M.Region(address).Size != 0 ? address : ToVirtual(address);
        if (M.Region(va).Size == 0 || size == 0 || size > MAX_COMMAND_BYTES) { Warn(string.Format(COMMAND_ERROR, address)); return; }

        GpuThread.Invoke(() => _Run(va, size / WORD_BYTES));
    }

    public static void FlushRange(uint va, uint size) => GpuThread.Invoke(() => Surfaces.Flush(ToPhysical(va), size));

    public static void InvalidateRange(uint va, uint size) => GpuThread.Invoke(() => Surfaces.Invalidate(ToPhysical(va), size));
    internal static void PresentNow()
    {
        try { Display.Present(); }
        catch (Exception e)
        {
            Runtime.Log(string.Format(PRESENT_ERROR, e.Message));
            if (Vulkan.Requested) Runtime.Exit(Display.EXIT_GRAPHICS);
        }
    }
}
