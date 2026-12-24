using static BitHelper;
using Boom.Wiiu.Gpu;

namespace Boom.Ctr.Gpu;

public static unsafe partial class Pica
{
    private const int COLOR_READ = 0x112, CLIP_ENABLE = 0x47, CLIP_X = 0x48, CLIP_Y = 0x49, CLIP_Z = 0x4A;
    private const int CLIP_W = 0x4B, TRACE_VECTORS = 8, OUTPUT_Y = 0x51, OUTPUT_Z = 0x52, OUTPUT_W = 0x53;
    private const int VERTEX_ATTRIBUTES = 0x2B9, ATTRIBUTE_COUNT = 0x242;
    private const float BOUNDS_LIMIT = 1e9f;
    private const int MAX_VERTEX_LOGS = 3, TRACE_VALUES = 8, VERTEX_STRIDE = 64, TRACE_VERTEX_COUNT = 3;
    private const int PROBE_SIZE = 1;
    private const double DEPTH_MAX = 16777215.0;

    private const string INDEXED = "indexed";
    private const string ARRAYS = "arrays";
    private const string GL_ERROR = " GL error 0x{0:X}";
    private const string NO_ERROR = "";
    private const string DRAW_INFO = "[pica] draw {0} count {1} verts {2}..{3} topo {4:X} target 0x{5:X} {6}x{7} color 0x{8:X8} f{9:X} depth 0x{10:X8} prog {11} vs {12:X16} samples {13}{14} vp {15:G4},{16:G4} off {17:X} scissor {18:X}/{19:X}/{20:X} cull {21:X} depthtest {22:X} alpha {23:X} rw {24:X}{25:X}{26:X}{27:X} stencil {28:X}/{29:X} blend {30:X}/{31:X8} clip {32:X} {33:X6} {34:X6} {35:X6} {36:X6} tex {37:X} fs {38}";
    private const string CONSTANTS_PREFIX = "[pica]   c0-7: ";
    private const string VECTOR_SEPARATOR = " | ";
    private const string FIELD_SEPARATOR = ",";
    private const string FLOAT_FORMAT = "G4";
    private const string OUTPUT_MAP = " outmap {0:X8} {1:X8} {2:X8} {3:X8} entry {4:X8} attribs {5:X8} {6:X8}";
    private const string FIRST_VERTEX_LOG = "[pica]   v0 {0:G4},{1:G4},{2:G4},{3:G4}";
    private const string BOUNDS_LOG = "[pica]   ndc x {0:G3}..{1:G3} y {2:G3}..{3:G3} depth {4:G3}..{5:G3} w {6:G3}..{7:G3}";
    private const string OUTPUT_OPEN = " [";
    private const string OUTPUT_COMPONENT = "{0:G4} ";
    private const string OUTPUT_CLOSE = "]";
    private const string OUTPUT_PREFIX = "[pica]   first outputs:";
    private const string PROBE_LOG = "[pica]   probe ({0},{1}) depth {2:F4} raw {3:X8} color {4:X8}";

    private static void _TraceDraw(bool indexed, int count, int min, int max, uint topology, uint target,
        int width, int height, uint program, uint samples, int vertexCount)
    {
        var err = Gl.GetError();
        Runtime.Log(string.Format(DRAW_INFO, (indexed ? INDEXED : ARRAYS), count, min, max, topology, target, width, height, ShiftLeft(REGS[COLOR_ADDRESS], ADDRESS_SHIFT), REGS[COLOR_FORMAT], ShiftLeft(REGS[DEPTH_ADDRESS], ADDRESS_SHIFT), program, _lastVsKey, samples, (err != 0 ? string.Format(GL_ERROR, err) : NO_ERROR), _F24(VIEWPORT_X), _F24(VIEWPORT_Y), REGS[VIEWPORT_ORIGIN], REGS[SCISSOR_MODE], REGS[SCISSOR_FROM], REGS[SCISSOR_TO], REGS[FACE_CONFIG], REGS[DEPTH_TEST], REGS[ALPHA_TEST], REGS[COLOR_READ], REGS[COLOR_WRITE], REGS[DEPTH_READ], REGS[DEPTH_WRITE], REGS[STENCIL_TEST], REGS[STENCIL_OPERATION], REGS[COLOR_OPERATION], REGS[BLEND], REGS[CLIP_ENABLE], REGS[CLIP_X], REGS[CLIP_Y], REGS[CLIP_Z], REGS[CLIP_W], REGS[TEXTURE_CONFIG], PicaFragment.Key(REGS)));
        Runtime.Log(CONSTANTS_PREFIX + string.Join(VECTOR_SEPARATOR, Enumerable.Range(0, TRACE_VECTORS).Select(r => string.Join(FIELD_SEPARATOR, Enumerable.Range(0, VEC_SIZE).Select(k => FLOAT_UNIFORMS[r * VEC_SIZE + k].ToString(FLOAT_FORMAT))))) + string.Format(OUTPUT_MAP, REGS[OUTPUT_BASE], REGS[OUTPUT_Y], REGS[OUTPUT_Z], REGS[OUTPUT_W], REGS[ENTRY_POINT], REGS[VERTEX_ATTRIBUTES], REGS[ATTRIBUTE_COUNT]));
        _TraceBounds(vertexCount);
        _TraceProbe();
    }

    private static void _TraceBounds(int vertexCount)
    {
        float x0 = BOUNDS_LIMIT, x1 = -BOUNDS_LIMIT, y0 = BOUNDS_LIMIT, y1 = -BOUNDS_LIMIT, z0 = BOUNDS_LIMIT, z1 = -BOUNDS_LIMIT, w0 = BOUNDS_LIMIT, w1 = -BOUNDS_LIMIT;
        Array.ForEach(Enumerable.Range(0, vertexCount).ToArray(), v =>
        {
            var p = _vertexData[(v * VERTEX_STRIDE)..(v * VERTEX_STRIDE + VEC_SIZE)];
            float Row(int r) => FLOAT_UNIFORMS[r * VEC_SIZE] * p[0] + FLOAT_UNIFORMS[r * VEC_SIZE + 1] * p[Y] + FLOAT_UNIFORMS[r * VEC_SIZE + Z] * p[Z] + FLOAT_UNIFORMS[r * VEC_SIZE + W] * p[W];
            float cx = Row(X), cy = Row(Y), cz = Row(Z), cw = Row(W);
            x0 = Math.Min(x0, cx / cw); x1 = Math.Max(x1, cx / cw); y0 = Math.Min(y0, cy / cw); y1 = Math.Max(y1, cy / cw);
            z0 = Math.Min(z0, -cz / cw); z1 = Math.Max(z1, -cz / cw); w0 = Math.Min(w0, cw); w1 = Math.Max(w1, cw);
            if (v == 0) Runtime.Log(string.Format(FIRST_VERTEX_LOG, p[0], p[Y], p[Z], p[W]));
        });
        Runtime.Log(string.Format(BOUNDS_LOG, x0, x1, y0, y1, z0, z1, w0, w1));

        if (_traceVerts++ >= MAX_VERTEX_LOGS) return;

        string Output(int v) => OUTPUT_OPEN + string.Concat(Enumerable.Range(0, TRACE_VALUES)
            .Select(c => string.Format(OUTPUT_COMPONENT, _vertexData[v * VERTEX_STRIDE + c]))) + OUTPUT_CLOSE;
        Runtime.Log(OUTPUT_PREFIX + string.Concat(Enumerable.Range(0, Math.Min(TRACE_VERTEX_COUNT, vertexCount)).Select(Output)));
    }

    private static void _TraceProbe()
    {
        if (PROBE_X < 0 || Surfaces.CurrentDepth is not { } pd || Surfaces.Current is not { } pc) return;

        uint dv; uint cv;
        Gl.GetTextureSubImage(pd.Tex, BASE_LEVEL, PROBE_X, PROBE_Y, ORIGIN, PROBE_SIZE, PROBE_SIZE, PROBE_SIZE, Gl.DEPTH_STENCIL, Gl.UNSIGNED_INT_24_8, WORD_BYTES, &dv);
        Gl.GetTextureSubImage(pc.Tex, BASE_LEVEL, PROBE_X, PROBE_Y, ORIGIN, PROBE_SIZE, PROBE_SIZE, PROBE_SIZE, Gl.RGBA, Gl.UNSIGNED_BYTE, WORD_BYTES, &cv);
        Runtime.Log(string.Format(PROBE_LOG, PROBE_X, PROBE_Y, ShiftRight(dv, BYTE_BITS) / DEPTH_MAX, dv, cv));
    }
}
