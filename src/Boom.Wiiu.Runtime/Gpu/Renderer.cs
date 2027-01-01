using static BitHelper;
using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using SDL;
using static SDL.SDL3;

namespace Boom.Wiiu.Gpu;

internal static unsafe partial class Renderer
{
    public static class Stats
    {
        public static long WriteBacks;
        public static long Draws, Uploads, BufferUploads, Programs, Skipped, UploadTicks, CompileTicks, PresentTicks;
    }

    private sealed class VertexBuffer { public uint Buf; public bool Dirty = true; }

    private sealed class GlProgram
    {
        public uint Id;
        public int ProjectionBank;
        public int StrideLoc, BaseLoc, AlphaFuncLoc, AlphaRefLoc;
        public string Name = string.Empty;
        public required ShaderDecompiler.StageInfo Vs, Ps;
        public required Attrib[] Attribs;
    }

    private static class Stream
    {
        private const int SIZE = 0x4000000;
        private static readonly uint[] BUFS = new uint[2];
        private static int _cur, _offset = SIZE;
        internal static long Generation { get; private set; }

        public static (uint Buf, nint Offset) Push(void* data, int length)
        {
            var aligned = Without(_offset + ALIGNMENT_MASK, ALIGNMENT_MASK);
            if (BUFS[_cur] == 0 || aligned + length + VERTEX_SLOTS > SIZE)
            {
                if (BUFS[_cur] != 0) _cur = Xor(_cur, ENABLED);
                if (BUFS[_cur] == 0) { uint b; Gl.CreateBuffers(ENABLED, &b); BUFS[_cur] = b; }

                Gl.NamedBufferData(BUFS[_cur], SIZE, null, Gl.STREAM_DRAW);
                Generation++;
                aligned = EMPTY;
            }

            Gl.NamedBufferSubData(BUFS[_cur], aligned, length, data);
            _offset = aligned + length;
            return (BUFS[_cur], aligned);
        }
    }

    private const int ALIGNMENT_MASK = 255;
    private const int VERTEX_SLOTS = 16;
    private const int ENABLED = 1;
    private const int EMPTY = 0;
    private const string WARNING = "[gpu] {0}";
    private const int GL_VERSION = 0x1F02;
    private const int GL_RENDERER = 0x1F01;
    private const int GL_VENDOR = 0x1F00;
    private const string VULKAN_INFO = "[gpu] {0} on {1}";
    private const string GL_INFO = "[gpu] OpenGL {0} on {1} ({2})";
    private const int DEBUG_ERROR = 0x824C;
    private const int HIGH_SEVERITY = 0x9146;
    private const int DEBUG_LIMIT = 50;
    private const string GL_ERROR = "[gl] {0}";
    private const ulong HASH_PRIME = 0x100000001B3ul;
    private const int HASH_SHIFT = 29;
    private const ulong HASH_SEED = 0xCBF29CE484222325ul;
    private const int COLOR_SLOTS = FramebufferKey.COLOR_COUNT;
    private const int MAX_SHADER_BYTES = 0x100000;
    private const int MEMORY_START = 0x10000000;
    private const int MEMORY_END = 0x50000000;
    private const int WORD_BYTES = 4;
    private const int VS_LENGTH = 0xD0;
    private const int VS_POINTER = 0xD4;
    private const int PS_LENGTH = 0xA4;
    private const int PS_POINTER = 0xA8;
    private const int VS_RESOURCE = 0x130;
    private const int PS_RESOURCE = 0xE4;
    private const string INVALID_PROGRAM = "bad shader pointers: vs struct 0x{0:X8} (0x{1:X8}+0x{2:X}), ps struct 0x{3:X8} (0x{4:X8}+0x{5:X})";
    private const int HASH_FACTOR = 31;
    private const int ATTRIBUTE_COUNT = 0x10;
    private const int ATTRIBUTE_LIMIT = 32;
    private const int TEXTURE_SLOTS = 18;
    private const string TRANSLATE_ERROR = "shader translation failed for vs 0x{0:X8} / ps 0x{1:X8}: {2}";
    private const string UNSUPPORTED_FEATURE = "shader feature not translated yet: {0}";
    private const int HALF_MASK = 0xFFFF;
    private const string SHADER_NAME = "{0:X8}_{1:X8}_{2:X4}";
    private const string VERTEX_EXT = ".vert";
    private const string PIXEL_EXT = ".frag";
    private const string OVERRIDE_PATTERN = "*_{0:X4}.frag.override";
    private const string OVERRIDE_TRACE = "[gpu] {0}: using {1}";
    private const string COMPILE_FAILURE = "shader {0} failed: {1}{2}{3}";
    private const string FAILURE_PATH = "shaders_failed";
    private const string STRIDE_NAME = "vbStride";
    private const string BASE_NAME = "vbBase";
    private const string ALPHA_FUNC_NAME = "alphaFunc";
    private const string ALPHA_REF_NAME = "alphaRef";
    private const int MIB_SHIFT = 20;
    private const int MIN_UNIFORM_BYTES = 0x400;
    private const int MAX_UNIFORM_BYTES = 0x10000;
    private const int VERTEX_BLOCK_BYTES = 0x40000;
    private const int HALF_BYTES = 2;
    private const uint UNIT = 1u;
    private const int WRAP_MASK = 7;
    private const int CHANNEL_MASK = 3;
    private const int WRAP_R_SHIFT = 6;
    private const int MAG_SHIFT = 9;
    private const int MIP_SHIFT = 12;
    private const int BORDER_SHIFT = 17;
    private const int COMPARE_SHIFT = 19;
    private const int FILTER_FLAG = 0x200;
    private const int COMPARE_ENABLE_SHIFT = 26;
    private const int COMPONENT_OFFSET = 0x84;
    private const int HIGH_BYTE = 24;
    private const char SURFACE_DELIMITER = ',';
    private const string FRAMEBUFFER_ERROR = "framebuffer incomplete 0x{0:X} ({1})";
    private const int FACTOR_MASK = 0x1F;
    private const int EQUATION_SHIFT = 5;
    private const int ALPHA_OP_SHIFT = 21;
    private const uint DISABLED = 0u;
    private const int WRITE_MASK = 0xF;
    private const int ALWAYS = 0x207;
    private const int POLYGON_OFFSET_BIT = 11;
    private const float SUBPIXEL_SCALE = 16f;
    private const string TRACE_OPTION = "--gpu-trace";
    private const string BITMAP_PATH = "gpu_{0:D3}_{1}_{2:X8}.bmp";
    private const int BITMAP_SIGNATURE = 0x4D42;
    private const int PIXEL_OFFSET = 54;
    private const int INFO_SIZE = 40;
    private const int PIXELS_PER_METER = 2835;
    private const uint OPAQUE = 0xFF000000;
    private const string DUMP_TRACE = "[trace]   dumped {0}";
    private const string INDEX_DESCRIPTION = " idx {0}..{1}";
    private const string DRAW_DESCRIPTION = "[trace] draw {0} mode {1} count {2}{3} vs 0x{4:X8} ps 0x{5:X8}";
    private const string TARGET_DESCRIPTION = " rt{0}=0x{1:X8} {2}x{3} f{4:X}";
    private const string DEPTH_DESCRIPTION = " depth=0x{0:X8} {1}x{2}";
    private const string VIEW_DESCRIPTION = " vp {0},{1},{2},{3} sc {4},{5},{6},{7}";
    private const string STATE_DESCRIPTION = " blend 0x{0:X} ctl0 0x{1:X8} mask 0x{2:X} cwe {3} z {4}{5}f{6} cull 0x{7:X} at {8}f{9} st {10}{11} f{12} ref{13:X} pm{14:X} wm{15:X} op{16}{17}{18} dfmt{19:X}";
    private const string TRACE_SUFFIX = "_293B";
    private const int IMAGE_OFFSET = 0x24;
    private const string TEXTURE_NAME = "tex{0}";
    private const int FORMAT_OFFSET = 0x14;
    private const int TILE_MODE_OFFSET = 0x30;
    private const int VIEW_START = 0x74;
    private const int VIEW_COUNT = 0x78;
    private const string TEXTURE_DESCRIPTION = " t{0}=0x{1:X8} {2}x{3} f{4:X} tm{5} dim{6} mips{7} comp{8:X8} smp{9:X8}.{10:X8}.{11:X8} view{12}+{13}";
    private const string VS_UNIFORMS = "[trace]   vs ub{0} x{1:X8} size 0x{2:X}: {3}";
    private const string PS_UNIFORMS = "[trace]   ps ub{0} x{1:X8} size 0x{2:X}: {3}";
    private const int TRACE_BYTES = 48;
    private const string VERTEX_DATA = "[trace]   vb{0} x{1:X8} size 0x{2:X} stride {3}: {4}";
    private const string ATTRIBUTE_DATA = "[trace]   attrib loc {0} buf {1} off {2} fmt 0x{3:X} type {4} mask 0x{5:X8} endian {6}";
    private const string UNBOUND = "-";
    private const string SEPARATOR = " ";
    private const string FLOAT_FORMAT = "G4";
    private const string HEX_FORMAT = "X8";
    private const int LINE_LOOP = 0x12;
    private const int QUADS = 0x13;
    private const string PRIMITIVE_ERROR = "primitive mode 0x{0:X} not supported yet";
    private const uint WORD_MASK = 3u;
    private const int DUMP_LIMIT = 90;
    private const string COLOR_PASS = "pass{0:D2}";
    private const string SECOND_PASS = "pass{0:D2}rt1";
    private const string SECOND_OUTPUT = "after_o1";
    private const uint TRACED_ADDRESS = 0xF58AE800;
    private const string NEXT_DUMP = "[trace]   (next dump: rt1 after {0})";
    private const string CLEAR_TRACE = "[trace] clear color 0x{0:X8} ({1:F2},{2:F2},{3:F2},{4:F2})";
    private const int STENCIL_MASK = 0xFF;
    private const string COPY_TRACE = "[trace] copy surface 0x{0:X8}/{1}/{2} -> 0x{3:X8}/{4}/{5}";
    private const string DEPTH_COPY_ERROR = "copy between depth and color surfaces";
    private const string SOURCE_TRACE = "[trace]   copy 0x{0:X8} f{1:X} {2}x{3} -> 0x{4:X8} f{5:X} {6}x{7}";
    private const string COPY_SOURCE = "copysrc";
    private const string COMPRESSED_COPY_ERROR = "compressed copy with different size/format ({0}x{1} -> {2}x{3})";
    private const string SCAN_TRACE = "[trace] scan-out cb 0x{0:X8} target {1}";
    private const string SCAN_BUFFER_TRACE = "[trace]   scan-out image 0x{0:X8} {1}x{2} f{3:X}";
    private const string SCAN_NAME = "scan{0}";

    private static uint _vao;
    private static readonly Dictionary<ulong, GlProgram?> PROGRAMS = new();
    private static readonly Dictionary<(uint, uint), ulong> CODE_HASHES = new();
    private static readonly Dictionary<FramebufferKey, uint> FBOS = new();
    private static readonly Dictionary<(uint, uint, uint), uint> SAMPLERS = new();
    private static readonly uint[] UNIFORM_BUFFERS = new uint[64];
    private static uint _indexBuffer;
    private static readonly Dictionary<(uint Addr, uint Size), VertexBuffer> VERTEX_BUFFERS = new();
    private static readonly HashSet<string> WARNED = new();
    private static GlSurface? _tv, _drc;
    public const int DRC_WIDTH = 854, DRC_HEIGHT = 480;
    private static uint _readFbo, _drawFbo;

    private static void _Warn(string s)
    {
        lock (WARNED) if (WARNED.Add(s)) Log.Write(string.Format(WARNING, s));
    }

    public static void Init()
    {
        Log.Write(string.Format(Vulkan.Requested ? VULKAN_INFO : GL_INFO, Gl.Str(GL_VERSION), Gl.Str(GL_RENDERER), Gl.Str(GL_VENDOR)));
        uint v;
        Gl.CreateVertexArrays(ENABLED, &v);
        _vao = v;
        Gl.BindVertexArray(_vao);
        fixed (uint* b = UNIFORM_BUFFERS) Gl.CreateBuffers(UNIFORM_BUFFERS.Length, b);
        Gl.CreateBuffers(ENABLED, &v);
        _indexBuffer = v;
        _shortBuffer = DISABLED;
        _shortIndices = null;
        _vertexSnapshots = null;
        Gl.VertexArrayElementBuffer(_vao, _indexBuffer);
        Gl.CreateFramebuffers(ENABLED, &v); _readFbo = v;
        Gl.CreateFramebuffers(ENABLED, &v); _drawFbo = v;
        Gl.ClipControl(Gl.UPPER_LEFT, Gl.NEGATIVE_ONE_TO_ONE);
        Gl.Enable(Gl.SCISSOR_TEST);
        if (Vulkan.Requested) return;

        Gl.InitializeCache(string.Format(GL_INFO, Gl.Str(GL_VERSION), Gl.Str(GL_RENDERER), Gl.Str(GL_VENDOR)));
        Gl.Enable(Gl.PROGRAM_POINT_SIZE);
        Gl.Enable(Gl.DEBUG_OUTPUT);
        Gl.DebugMessageCallback(&_OnDebug, null);
    }

    private static int _debugMessages;

    [UnmanagedCallersOnly]
    private static void _OnDebug(uint source, uint type, uint id, uint severity, int length, byte* message, void* user)
    {
        if (type != DEBUG_ERROR && severity != HIGH_SEVERITY) return;

        if (Interlocked.Increment(ref _debugMessages) > DEBUG_LIMIT) return;

        Log.Write(string.Format(GL_ERROR, Marshal.PtrToStringUTF8((nint)message, length)));
    }
}
