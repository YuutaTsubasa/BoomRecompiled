using static BitHelper;
using Boom.Wiiu.Gpu;

namespace Boom.Ctr.Gpu;

public static unsafe partial class Pica
{
    private const int VIEWPORT_DIAMETER = 2, VIEWPORT_ORIGIN = 0x68, SIGNED_LIMIT = 0x200;
    private const int COORD_RANGE = 0x400, NATIVE_SCALE = 1, SCISSOR_MODE = 0x65, INCLUSIVE_CLIP = 3;
    private const int SCISSOR_FROM = 0x66, SCISSOR_TO = 0x67, COORD_MASK = 0x3FF, EMPTY_SIZE = 0;
    private const int EXCLUSIVE_CLIP = 1, NO_CULL_MODE = 0, CLOCKWISE = 1, COUNTERCLOCKWISE = 2;
    private const int MAX_DEPTH_LOGS = 60, DEPTH_READ = 0x114, DEPTH_ADDRESS = 0x11C, DEPTH_FORMAT = 0x116;
    private const int COLOR_ADDRESS = 0x11D, FACE_CONFIG = 0x40, DEPTH_WRITE_SHIFT = 12, STENCIL_TEST = 0x105;
    private const int STENCIL_FORMAT = 3, DEPTH_WRITE = 0x115, STENCIL_OPERATION = 0x106, FUNCTION_SHIFT = 4;
    private const int DEPTH_TEST = 0x107, COLOR_WRITE = 0x113, RED_WRITE = 0x100, GREEN_WRITE = 0x200;
    private const int BLUE_WRITE = 0x400, ALPHA_WRITE = 0x800, ENABLED = 1, DISABLED = 0;
    private const int COLOR_OPERATION = 0x100, BLEND_ENABLE = 0x100, BLEND = 0x101, FUNCTION_MASK = 7;
    private const int SRC_RGB = 16, DST_RGB = 20, SRC_ALPHA = 24, DST_ALPHA = 28, BLEND_COLOR = 0x103;
    private const int ATTACHMENT = 0, LOGIC_OPERATION = 0x102, COPY_LOGIC = 3;

    private const string EXCLUSIVE_WARNING = "exclusive scissor is not supported";
    private const string DEPTH_SUMMARY = "test {0:X} scale {1:G5} offset {2:G5} wbuf {3:X} read {4:X} write {5:X} depth 0x{6:X8} fmt {7:X} color 0x{8:X8} blend {9:X}/{10:X8} cull {11:X}";
    private const string DEPTH_LOG_FORMAT = "[pica] depth state frame {0}: {1}";
    private const string LOGIC_WARNING = "logic op {0} is not supported";

    private static readonly uint[] COMPARE_FUNC = [0x200, 0x207, 0x202, 0x205, 0x201, 0x203, 0x204, 0x206];
    private static readonly uint[] STENCIL_OPS = [0x1E00, 0, 0x1E01, 0x1E02, 0x1E03, 0x150A, 0x8507, 0x8508];
    private static readonly uint[] BLEND_FACTORS = [0, 1, 0x300, 0x301, 0x306, 0x307, 0x302, 0x303, 0x304, 0x305, 0x8001, 0x8002, 0x8003, 0x8004, 0x308, 1];
    private static readonly uint[] BLEND_EQUATIONS = [Gl.FUNC_ADD, Gl.FUNC_SUBTRACT, Gl.FUNC_REVERSE_SUBTRACT, Gl.MIN, Gl.MAX, Gl.FUNC_ADD, Gl.FUNC_ADD, Gl.FUNC_ADD];

    private static void _ApplyState(int width, int height)
    {
        var vw = _F24(VIEWPORT_X) * VIEWPORT_DIAMETER;
        var vh = _F24(VIEWPORT_Y) * VIEWPORT_DIAMETER;
        var off = REGS[VIEWPORT_ORIGIN];
        var ox = (int)Mask(off, COORD_MASK);
        var oy = (int)Extract(off, HALF_BITS, COORD_MASK);
        int w = (int)MathF.Round(vw), h = (int)MathF.Round(vh);
        if (ox >= SIGNED_LIMIT && ox + w > width) ox -= COORD_RANGE;
        if (oy >= SIGNED_LIMIT && oy + h > height) oy -= COORD_RANGE;
        int scale = Surfaces.Current?.Scale ?? Surfaces.CurrentDepth?.Scale ?? NATIVE_SCALE;
        Gl.Viewport(ox * scale, oy * scale, w * scale, h * scale);
        _ReplayViewport(ox, oy, w, h);
        _Scissor(scale);
        _Culling();
        _Depth();
        _ColorOutput();
    }

    static partial void _ReplayViewport(int x, int y, int width, int height);
    static partial void _ReplayScissor(int x, int y, int width, int height);

    private static void _Scissor(int scale)
    {
        var mode = Mask(REGS[SCISSOR_MODE], PAIR_MASK);
        if (mode == INCLUSIVE_CLIP)
        {
            Gl.Enable(Gl.SCISSOR_TEST);
            int x1 = (int)Mask(REGS[SCISSOR_FROM], COORD_MASK), y1 = (int)Extract(REGS[SCISSOR_FROM], HALF_BITS, COORD_MASK);
            int x2 = (int)Mask(REGS[SCISSOR_TO], COORD_MASK), y2 = (int)Extract(REGS[SCISSOR_TO], HALF_BITS, COORD_MASK);
            int width = Math.Max(EMPTY_SIZE, x2 - x1 + 1), height = Math.Max(EMPTY_SIZE, y2 - y1 + 1);
            Gl.Scissor(x1 * scale, y1 * scale, width * scale, height * scale);
            _ReplayScissor(x1, y1, width, height);
        }
        else
        {
            if (mode == EXCLUSIVE_CLIP) Warn(EXCLUSIVE_WARNING);
            Gl.Disable(Gl.SCISSOR_TEST);
        }
    }

    private static void _Culling()
    {
        switch (NO_CULL ? NO_CULL_MODE : Mask(REGS[FACE_CONFIG], PAIR_MASK))
        {
            case CLOCKWISE: Gl.Enable(Gl.CULL_FACE); Gl.FrontFace(Gl.CW); Gl.CullFace(Gl.BACK); break;
            case COUNTERCLOCKWISE: Gl.Enable(Gl.CULL_FACE); Gl.FrontFace(Gl.CCW); Gl.CullFace(Gl.BACK); break;
            default: Gl.Disable(Gl.CULL_FACE); break;
        }
    }

    private static void _Depth()
    {
        var dc = REGS[DEPTH_TEST];
        if (DEPTH_LOG && DEPTH_STATES.Count < MAX_DEPTH_LOGS)
        {
            var state = string.Format(DEPTH_SUMMARY, dc, _F24(DEPTH_SCALE), _F24(DEPTH_OFFSET), REGS[DEPTH_MODE], REGS[DEPTH_READ], REGS[DEPTH_WRITE], ShiftLeft(REGS[DEPTH_ADDRESS], ADDRESS_SHIFT), REGS[DEPTH_FORMAT], ShiftLeft(REGS[COLOR_ADDRESS], ADDRESS_SHIFT), REGS[COLOR_OPERATION], REGS[BLEND], REGS[FACE_CONFIG]);
            if (DEPTH_STATES.Add(state)) Runtime.Log(string.Format(DEPTH_LOG_FORMAT, Frame, state));
        }

        var hasDepth = Surfaces.CurrentDepth is not null;
        if (hasDepth && HasAny(dc, FLAG))
        {
            Gl.Enable(Gl.DEPTH_TEST);
            Gl.DepthFunc(COMPARE_FUNC[Extract(dc, FUNCTION_SHIFT, FUNCTION_MASK)]);
            Gl.DepthMask((byte)(Extract(dc, DEPTH_WRITE_SHIFT, FLAG) != 0 && REGS[DEPTH_WRITE] != 0 ? ENABLED : DISABLED));
        }
        else Gl.Disable(Gl.DEPTH_TEST);
        var st = REGS[STENCIL_TEST];
        if (hasDepth && HasAny(st, FLAG) && Surfaces.CurrentDepth!.Format == STENCIL_FORMAT)
        {
            Gl.Enable(Gl.STENCIL_TEST);
            Gl.StencilFuncSeparate(Gl.FRONT_AND_BACK, COMPARE_FUNC[Extract(st, FUNCTION_SHIFT, FUNCTION_MASK)], (int)Extract(st, HALF_BITS, BYTE_MASK), Extract(st, PACKED_BITS, BYTE_MASK));
            Gl.StencilMaskSeparate(Gl.FRONT_AND_BACK, REGS[DEPTH_WRITE] != 0 ? Extract(st, BYTE_BITS, BYTE_MASK) : CLEAR);
            var so = REGS[STENCIL_OPERATION];
            Gl.StencilOpSeparate(Gl.FRONT_AND_BACK, STENCIL_OPS[Mask(so, FUNCTION_MASK)], STENCIL_OPS[Extract(so, FUNCTION_SHIFT, FUNCTION_MASK)], STENCIL_OPS[Extract(so, BYTE_BITS, FUNCTION_MASK)]);
        }
        else Gl.Disable(Gl.STENCIL_TEST);
    }

    private static void _ColorOutput()
    {
        var dc = REGS[DEPTH_TEST];
        var write = REGS[COLOR_WRITE] != 0;
        Gl.ColorMaski(ATTACHMENT, (byte)(write && HasAny(dc, RED_WRITE) ? ENABLED : DISABLED), (byte)(write && HasAny(dc, GREEN_WRITE) ? ENABLED : DISABLED),
            (byte)(write && HasAny(dc, BLUE_WRITE) ? ENABLED : DISABLED), (byte)(write && HasAny(dc, ALPHA_WRITE) ? ENABLED : DISABLED));
        if (HasAny(REGS[COLOR_OPERATION], BLEND_ENABLE))
        {
            var b = REGS[BLEND];
            Gl.Enablei(Gl.BLEND, ATTACHMENT);
            Gl.BlendEquationSeparatei(ATTACHMENT, BLEND_EQUATIONS[Mask(b, FUNCTION_MASK)], BLEND_EQUATIONS[Extract(b, BYTE_BITS, FUNCTION_MASK)]);
            Gl.BlendFuncSeparatei(ATTACHMENT, BLEND_FACTORS[Extract(b, SRC_RGB, NIBBLE)], BLEND_FACTORS[Extract(b, DST_RGB, NIBBLE)], BLEND_FACTORS[Extract(b, SRC_ALPHA, NIBBLE)], BLEND_FACTORS[Extract(b, DST_ALPHA, NIBBLE)]);
            var k = REGS[BLEND_COLOR];
            Gl.BlendColor(Mask(k, BYTE_MASK) / CHANNEL_MAX, Extract(k, BYTE_BITS, BYTE_MASK) / CHANNEL_MAX, Extract(k, HALF_BITS, BYTE_MASK) / CHANNEL_MAX, ShiftRight(k, PACKED_BITS) / CHANNEL_MAX);
        }
        else
        {
            Gl.Disablei(Gl.BLEND, ATTACHMENT);
            var logic = Mask(REGS[LOGIC_OPERATION], NIBBLE);
            if (logic != COPY_LOGIC) Warn(string.Format(LOGIC_WARNING, logic));
        }
    }
}
