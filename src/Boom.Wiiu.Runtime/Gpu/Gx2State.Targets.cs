using static BitHelper;
namespace Boom.Wiiu.Gpu;

internal static partial class Gx2State
{
    [Export("gx2", "GX2SetColorBuffer")]
    public static void SetColorBuffer(Cpu c)
    {
        if (c.r4 >= TARGET_COUNT) return;

        State.Color[c.r4] = c.r3 == 0 ? null : new TargetDesc(SurfaceDesc.Read(c.r3), M.R32(c.r3 + VIEW_MIP), M.R32(c.r3 + VIEW_SLICE), false, c.r3);
    }

    [Export("gx2", "GX2SetDepthBuffer")]
    public static void SetDepthBuffer(Cpu c) =>
        State.Depth = c.r3 == 0 ? null : new TargetDesc(SurfaceDesc.Read(c.r3), M.R32(c.r3 + VIEW_MIP), M.R32(c.r3 + VIEW_SLICE), true, c.r3);

    [Export("gx2", "GX2SetViewport")]
    public static void SetViewport(Cpu c)
    {
        State.VpX = (float)c.f1; State.VpY = (float)c.f2; State.VpW = (float)c.f3; State.VpH = (float)c.f4;
        State.VpNear = (float)c.f5; State.VpFar = (float)c.f6;
    }

    [Export("gx2", "GX2SetScissor")]
    public static void SetScissor(Cpu c) { State.ScX = c.r3; State.ScY = c.r4; State.ScW = c.r5; State.ScH = c.r6; }

    [Export("gx2", "GX2GetScissorReg")]
    public static void GetScissorReg(Cpu c) { }

    private static uint _BlendControl(uint colorSrc, uint colorDst, uint colorOp, uint separate,
        uint alphaSrc, uint alphaDst, uint alphaOp)
    {
        var control = Mask(colorSrc, BLEND_MASK);
        control = Combine(control, ShiftLeft(Mask(colorOp, OP_MASK), COLOR_OP));
        control = Combine(control, ShiftLeft(Mask(colorDst, BLEND_MASK), COLOR_DST));
        control = Combine(control, ShiftLeft(Mask(alphaSrc, BLEND_MASK), ALPHA_SRC));
        control = Combine(control, ShiftLeft(Mask(alphaOp, OP_MASK), ALPHA_OP));
        control = Combine(control, ShiftLeft(Mask(alphaDst, BLEND_MASK), ALPHA_DST));
        return Combine(control, ShiftLeft(Mask(separate, FLAG_MASK), SEPARATE));
    }

    [Export("gx2", "GX2SetBlendControl")]
    public static void SetBlendControl(Cpu c)
    {
        if (c.r3 >= TARGET_COUNT) return;

        State.Blend[c.r3].Control = _BlendControl(c.r4, c.r5, c.r6, c.r7, c.r8, c.r9, c.r10);
    }

    [Export("gx2", "GX2InitBlendControlReg")]
    public static void InitBlendControlReg(Cpu c)
    {
        M.W32(c.r3, c.r4);
        M.W32(c.r3 + BLEND_REGISTER, _BlendControl(c.r5, c.r6, c.r7, c.r8, c.r9, c.r10, _Stack(c, FIRST_SPILL)));
    }

    [Export("gx2", "GX2SetBlendControlReg")]
    public static void SetBlendControlReg(Cpu c)
    {
        var target = M.R32(c.r3);
        if (target >= TARGET_COUNT) return;

        State.Blend[target].Control = M.R32(c.r3 + BLEND_REGISTER);
    }

    [Export("gx2", "GX2SetColorControl")]
    public static void SetColorControl(Cpu c) { State.LogicOp = c.r3; State.BlendEnableMask = c.r4; State.ColorWriteEnable = c.r6; }

    [Export("gx2", "GX2SetTargetChannelMasks")]
    public static void SetTargetChannelMasks(Cpu c)
    {
        ReadOnlySpan<uint> targets = [c.r3, c.r4, c.r5, c.r6, c.r7, c.r8, c.r9, c.r10];
        State.ChannelMasks = _PackChannels(targets);
    }

    private static uint _PackChannels(ReadOnlySpan<uint> targets)
    {
        if (targets.IsEmpty) return CLEAR;

        var previous = _PackChannels(targets[..^1]);
        return Combine(previous, ShiftLeft(Mask(targets[^1], CHANNEL_MASK), CHANNEL_BITS * (targets.Length - 1)));
    }

    [Export("gx2", "GX2SetBlendConstantColor")]
    public static void SetBlendConstantColor(Cpu c) { State.BlendR = (float)c.f1; State.BlendG = (float)c.f2; State.BlendB = (float)c.f3; State.BlendA = (float)c.f4; }

    [Export("gx2", "GX2SetAlphaTest")]
    public static void SetAlphaTest(Cpu c) { State.AlphaTest = c.r3 != 0; State.AlphaFunc = c.r4; State.AlphaRef = (float)c.f1; }

    [Export("gx2", "GX2SetAlphaToMask")]
    public static void SetAlphaToMask(Cpu c) => State.AlphaToMask = c.r3 != 0;

    [Export("gx2", "GX2SetDepthStencilControl")]
    public static void SetDepthStencilControl(Cpu c)
    {
        var s = State;
        s.DepthTest = c.r3 != 0; s.DepthWrite = c.r4 != 0; s.DepthFunc = c.r5;
        s.StencilTest = c.r6 != 0; s.BackStencil = c.r7 != 0;
        s.FrontFunc = c.r8; s.FrontZPass = c.r9; s.FrontZFail = c.r10; s.FrontFail = _Stack(c, FIRST_SPILL);
        s.BackFunc = _Stack(c, SECOND_SPILL); s.BackZPass = _Stack(c, THIRD_SPILL); s.BackZFail = _Stack(c, FOURTH_SPILL); s.BackFail = _Stack(c, FIFTH_SPILL);
    }

    [Export("gx2", "GX2SetDepthOnlyControl")]
    public static void SetDepthOnlyControl(Cpu c) { State.DepthTest = c.r3 != 0; State.DepthWrite = c.r4 != 0; State.DepthFunc = c.r5; }

    [Export("gx2", "GX2SetStencilMask")]
    public static void SetStencilMask(Cpu c)
    {
        var s = State;
        s.FrontPreMask = c.r3; s.FrontWriteMask = c.r4; s.FrontRef = c.r5;
        s.BackPreMask = c.r6; s.BackWriteMask = c.r7; s.BackRef = c.r8;
    }

    private static uint _PolygonControl(uint frontFace, uint cullFront, uint cullBack, uint polyMode,
        uint frontMode, uint backMode, uint offsetFront, uint offsetBack, uint offsetPara)
    {
        var control = _CullControl(frontFace, cullFront, cullBack);
        control = Combine(control, ShiftLeft(Mask(polyMode, MODE_MASK), POLY_MODE));
        control = Combine(control, ShiftLeft(Mask(frontMode, OP_MASK), FRONT_MODE));
        control = Combine(control, ShiftLeft(Mask(backMode, OP_MASK), BACK_MODE));
        control = Combine(control, ShiftLeft(Mask(offsetFront, FLAG_MASK), OFFSET_FRONT));
        control = Combine(control, ShiftLeft(Mask(offsetBack, FLAG_MASK), OFFSET_BACK));
        return Combine(control, ShiftLeft(Mask(offsetPara, FLAG_MASK), OFFSET_PARA));
    }

    private static uint _CullControl(uint frontFace, uint cullFront, uint cullBack)
    {
        var cull = Combine(Mask(cullFront, FLAG_MASK), ShiftLeft(Mask(cullBack, FLAG_MASK), CULL_BACK));
        return Combine(cull, ShiftLeft(Mask(frontFace, FLAG_MASK), FRONT_FACE));
    }

    [Export("gx2", "GX2SetPolygonControl")]
    public static void SetPolygonControl(Cpu c) => State.PolygonControl = _PolygonControl(c.r3, c.r4, c.r5, c.r6, c.r7, c.r8, c.r9, c.r10, _Stack(c, FIRST_SPILL));

    [Export("gx2", "GX2InitPolygonControlReg")]
    public static void InitPolygonControlReg(Cpu c) => M.W32(c.r3, _PolygonControl(c.r4, c.r5, c.r6, c.r7, c.r8, c.r9, c.r10, _Stack(c, FIRST_SPILL), _Stack(c, SECOND_SPILL)));

    [Export("gx2", "GX2SetPolygonControlReg")]
    public static void SetPolygonControlReg(Cpu c) => State.PolygonControl = M.R32(c.r3);

    [Export("gx2", "GX2SetCullOnlyControl")]
    public static void SetCullOnlyControl(Cpu c) =>
        State.PolygonControl = Combine(Without(State.PolygonControl, CULL_MASK), _CullControl(c.r3, c.r4, c.r5));

    [Export("gx2", "GX2SetPolygonOffset")]
    public static void SetPolygonOffset(Cpu c)
    {
        State.OffsetFront = (float)c.f1; State.ScaleFront = (float)c.f2; State.OffsetBack = (float)c.f3; State.ScaleBack = (float)c.f4; State.OffsetClamp = (float)c.f5;
    }

    [Export("gx2", "GX2SetRasterizerClipControl")]
    public static void SetRasterizerClipControl(Cpu c) { State.RasterizerEnable = c.r3 != 0; State.ZClip = c.r4 != 0; }

    [Export("gx2", "GX2SetPrimitiveRestartIndex")]
    public static void SetPrimitiveRestartIndex(Cpu c) => State.RestartIndex = c.r3;

    [Export("gx2", "GX2SetLineWidth")]
    [Export("gx2", "GX2SetPointSize")]
    public static void SetLineOrPoint(Cpu c) { }

    [Export("gx2", "GX2SetClearDepthStencil")]
    public static void SetClearDepthStencil(Cpu c)
    {
        M.WF32(c.r3 + CLEAR_DEPTH, (float)c.f1);
        M.W32(c.r3 + CLEAR_STENCIL, c.r4);
    }
}

internal static class ShaderDump
{
    private const string DUMP_NAME = "{0}_{1:X8}";

    private const int POINTER_BYTES = 4, MEM2_END = 0x50000000, MEM2_START = 0x10000000;
    private const int MAX_PROGRAM = 0x100000;
    private const string BINARY_EXTENSION = ".bin", STRUCT_EXTENSION = ".struct";

    public static string? Dir;
    private static readonly HashSet<uint> DUMPED = new();

    public static void Dump(string kind, uint shader, uint structSize, uint sizeOffset, uint ptrOffset)
    {
        if (Dir is null || shader == 0) return;

        var size = M.R32(shader + sizeOffset);
        var program = M.R32(shader + ptrOffset);
        if (program == 0) program = M.R32(shader + structSize - POINTER_BYTES);
        if (size == 0 || size > MAX_PROGRAM || program < MEM2_START || program + size > MEM2_END) return;

        lock (DUMPED) if (!DUMPED.Add(program)) return;

        Directory.CreateDirectory(Dir);
        var name = string.Format(DUMP_NAME, kind, program);
        File.WriteAllBytes(Path.Combine(Dir, name + BINARY_EXTENSION), M.Span(program, (int)size).ToArray());
        File.WriteAllBytes(Path.Combine(Dir, name + STRUCT_EXTENSION), M.Span(shader, (int)structSize).ToArray());
    }
}
