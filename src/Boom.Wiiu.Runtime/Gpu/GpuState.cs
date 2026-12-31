using static BitHelper;
namespace Boom.Wiiu.Gpu;

internal readonly record struct SurfaceDesc(
    uint Dim, uint Width, uint Height, uint Depth, uint Mips, uint Format, uint Aa, uint Use,
    uint ImageSize, uint Image, uint MipSize, uint MipPtr, uint TileMode, uint Swizzle, uint Pitch)
{
    private const int MINIMUM = 1, BASE_OFFSET = 0, WORD_BYTES = 4;
    private const int DIMENSION = 0x00, WIDTH = 0x04, HEIGHT = 0x08, DEPTH = 0x0C;
    private const int MIPS = 0x10, FORMAT = 0x14, ANTIALIAS = 0x18, USAGE = 0x1C;
    private const int IMAGE_BYTES = 0x20, IMAGE = 0x24, MIP_BYTES = 0x28, MIP_DATA = 0x2C;
    private const int TILE_MODE = 0x30, SWIZZLE = 0x34, PITCH = 0x3C, MIP_OFFSETS = 0x40;

    public static SurfaceDesc Read(uint s) => new(
        M.R32(s + DIMENSION), Math.Max(MINIMUM, M.R32(s + WIDTH)), Math.Max(MINIMUM, M.R32(s + HEIGHT)), Math.Max(MINIMUM, M.R32(s + DEPTH)),
        Math.Max(MINIMUM, M.R32(s + MIPS)), M.R32(s + FORMAT), M.R32(s + ANTIALIAS), M.R32(s + USAGE),
        M.R32(s + IMAGE_BYTES), M.R32(s + IMAGE), M.R32(s + MIP_BYTES), M.R32(s + MIP_DATA), M.R32(s + TILE_MODE), M.R32(s + SWIZZLE), M.R32(s + PITCH));

    public uint MipOffset(uint s, int level) => level <= 0 ? BASE_OFFSET : M.R32(s + MIP_OFFSETS + (uint)(level - 1) * WORD_BYTES);
}

internal sealed class TargetDesc(SurfaceDesc surface, uint mip, uint slice, bool isDepth, uint address)
{
    public SurfaceDesc Surface { get; } = surface;
    public uint Mip { get; } = mip;
    public uint Slice { get; } = slice;
    public bool IsDepth { get; } = isDepth;
    public uint Struct { get; } = address;
}

internal struct BlendTarget
{
    public uint Control;
}

internal sealed class GpuState
{
    private const int BLOCK_COUNT = 16, REGISTER_COUNT = 1024, VERTEX_BUFFERS = 16, TEXTURE_COUNT = 18;
    private const int TARGET_COUNT = 8, FAR_PLANE = 1, MAX_SCISSOR = 8192, RGBA = 0xF, WRITE_ENABLED = 1;
    private const int LOGIC_COPY = 0xCC, ALWAYS = 7, LESS = 1, ALL_STENCIL_BITS = 0xFF;
    private const int SAMPLER_WORDS = 3;

    public uint VertexShader, PixelShader, FetchShader;
    public readonly uint[] VsUbAddr = new uint[BLOCK_COUNT], VsUbSize = new uint[BLOCK_COUNT], PsUbAddr = new uint[BLOCK_COUNT], PsUbSize = new uint[BLOCK_COUNT];
    public readonly uint[] VsRegs = new uint[REGISTER_COUNT], PsRegs = new uint[REGISTER_COUNT];
    public readonly uint[] VbAddr = new uint[VERTEX_BUFFERS], VbSize = new uint[VERTEX_BUFFERS], VbStride = new uint[VERTEX_BUFFERS];
    public readonly uint[] PsTex = new uint[TEXTURE_COUNT], VsTex = new uint[TEXTURE_COUNT];
    public readonly uint[][] PsSampler = _NewSamplers(), VsSampler = _NewSamplers();
    public readonly TargetDesc?[] Color = new TargetDesc?[TARGET_COUNT];
    public TargetDesc? Depth;

    public float VpX, VpY, VpW, VpH, VpNear, VpFar = FAR_PLANE;
    public uint ScX, ScY, ScW = MAX_SCISSOR, ScH = MAX_SCISSOR;

    public readonly BlendTarget[] Blend = new BlendTarget[TARGET_COUNT];
    public uint BlendEnableMask, LogicOp = LOGIC_COPY, ColorWriteEnable = WRITE_ENABLED, ChannelMasks = RGBA;
    public float BlendR, BlendG, BlendB, BlendA;

    public bool DepthTest, DepthWrite, StencilTest, BackStencil;
    public uint DepthFunc = LESS, FrontFunc = ALWAYS, FrontZPass, FrontZFail, FrontFail, BackFunc = ALWAYS, BackZPass, BackZFail, BackFail;
    public uint FrontRef, FrontPreMask = ALL_STENCIL_BITS, FrontWriteMask = ALL_STENCIL_BITS, BackRef, BackPreMask = ALL_STENCIL_BITS, BackWriteMask = ALL_STENCIL_BITS;

    public uint PolygonControl;
    public float OffsetFront, ScaleFront, OffsetBack, ScaleBack, OffsetClamp;

    public bool AlphaTest;
    public uint AlphaFunc = ALWAYS;
    public float AlphaRef;
    public bool AlphaToMask;
    public bool RasterizerEnable = true, ZClip = true;
    public uint RestartIndex = uint.MaxValue;

    private static uint[][] _NewSamplers()
    {
        return Enumerable.Range(0, TEXTURE_COUNT).Select(_ => new uint[SAMPLER_WORDS]).ToArray();
    }

    private const int FIRST_SLOT = 0;

    internal void CopyRasterState(GpuState source)
    {
        source.Color.CopyTo(Color, FIRST_SLOT);
        source.Blend.CopyTo(Blend, FIRST_SLOT);
        Depth = source.Depth;
        VpX = source.VpX;
        VpY = source.VpY;
        VpW = source.VpW;
        VpH = source.VpH;
        VpNear = source.VpNear;
        VpFar = source.VpFar;
        ScX = source.ScX;
        ScY = source.ScY;
        ScW = source.ScW;
        ScH = source.ScH;
        BlendEnableMask = source.BlendEnableMask;
        LogicOp = source.LogicOp;
        ColorWriteEnable = source.ColorWriteEnable;
        ChannelMasks = source.ChannelMasks;
        BlendR = source.BlendR;
        BlendG = source.BlendG;
        BlendB = source.BlendB;
        BlendA = source.BlendA;
        DepthTest = source.DepthTest;
        DepthWrite = source.DepthWrite;
        StencilTest = source.StencilTest;
        BackStencil = source.BackStencil;
        DepthFunc = source.DepthFunc;
        FrontFunc = source.FrontFunc;
        FrontZPass = source.FrontZPass;
        FrontZFail = source.FrontZFail;
        FrontFail = source.FrontFail;
        BackFunc = source.BackFunc;
        BackZPass = source.BackZPass;
        BackZFail = source.BackZFail;
        BackFail = source.BackFail;
        FrontRef = source.FrontRef;
        FrontPreMask = source.FrontPreMask;
        FrontWriteMask = source.FrontWriteMask;
        BackRef = source.BackRef;
        BackPreMask = source.BackPreMask;
        BackWriteMask = source.BackWriteMask;
        PolygonControl = source.PolygonControl;
        OffsetFront = source.OffsetFront;
        ScaleFront = source.ScaleFront;
        OffsetBack = source.OffsetBack;
        ScaleBack = source.ScaleBack;
        OffsetClamp = source.OffsetClamp;
        AlphaTest = source.AlphaTest;
        AlphaFunc = source.AlphaFunc;
        AlphaRef = source.AlphaRef;
        AlphaToMask = source.AlphaToMask;
        RasterizerEnable = source.RasterizerEnable;
        ZClip = source.ZClip;
        RestartIndex = source.RestartIndex;
    }

    public GpuState Clone()
    {
        var fresh = new GpuState();
        Array.ForEach(typeof(GpuState).GetFields(PublicInstanceFields()), f =>
        {
            var v = f.GetValue(this);
            switch (v)
            {
                case uint[] a: Array.Copy(a, (uint[])f.GetValue(fresh)!, a.Length); break;
                case uint[][] rows:
                    var destination = (uint[][])f.GetValue(fresh)!;
                    Enumerable.Range(0, rows.Length).ToList().ForEach(i => Array.Copy(rows[i], destination[i], rows[i].Length));
                    break;
                case TargetDesc?[] t: Array.Copy(t, (TargetDesc?[])f.GetValue(fresh)!, t.Length); break;
                case BlendTarget[] b: Array.Copy(b, (BlendTarget[])f.GetValue(fresh)!, b.Length); break;
                default: if (!f.IsInitOnly) f.SetValue(fresh, v); break;
            }
        });

        return fresh;
    }
}
