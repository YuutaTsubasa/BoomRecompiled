using static BitHelper;
namespace Boom.Wiiu.Gpu;

internal static partial class Gx2State
{
    private const int WORD_BYTES = 4, STACK_OFFSET = 8, OK = 0, VS_PROGRAM = 0xD4, VS_SIZE = 0xD0;
    private const int VERTEX_BYTES = 0x134, PS_PROGRAM = 0xA8, PS_SIZE = 0xA4, PIXEL_BYTES = 0xE8;
    private const int ATTRIBUTE_BYTES = 0x20, CLEAR = 0, FETCH_TYPE = 0x00, FETCH_RESOURCES = 0x04;
    private const int FETCH_HEADER = 0x40, FETCH_SIZE = 0x08, FETCH_BUFFER = 0x0C;
    private const int ATTRIBUTE_COUNT = 0x10, DIVISOR_COUNT = 0x14, MAX_ATTRIBUTES = 32, ENDIAN = 0x1C;
    private const int CHANNELS = 0x18, DIVISOR = 0x14, STREAM_TYPE = 0x10, STREAM_FORMAT = 0xC;
    private const int STREAM_OFFSET = 8, STREAM_INDEX = 4, BUFFER_COUNT = 16, BLOCK_COUNT = 16;
    private const int TEXTURE_COUNT = 18, SAMPLER_MISC = 8, SAMPLER_LOD = 4;
    private const int SAMPLER_WIDTH = 3, CLAMP_Z = 6, CLAMP_Y = 3, CLAMP_X = 0, MIN_FILTER = 12;
    private const int MAG_FILTER = 9, FULL_LOD = 0x3FF, LOD_WIDTH = 10, MAX_LOD = 10, ANISO_FILTER = 19;
    private const int FILTER_WIDTH = 2, MIP_FILTER = 17, Z_FILTER = 15, BORDER_TYPE = 22;
    private const int DEPTH_COMPARE = 26, LOD_FRACTION = 6, LOD_FLOOR = 0, MIN_LOD = 0;
    private const int BIAS_MASK = 0xFFF, BIAS_WIDTH = 12, BIAS_SHIFT = 20, TARGET_COUNT = 8;
    private const int VIEW_SLICE = 0x78, VIEW_MIP = 0x74, SEPARATE = 29, FLAG_MASK = 1, ALPHA_DST = 24;
    private const int BLEND_MASK = 0x1F, ALPHA_OP = 21, OP_MASK = 7, ALPHA_SRC = 16, COLOR_DST = 8;
    private const int COLOR_OP = 5, FIRST_SPILL = 0, BLEND_REGISTER = 4, CHANNEL_BITS = 4;
    private const int CHANNEL_MASK = 0xF, FIFTH_SPILL = 4, FOURTH_SPILL = 3, THIRD_SPILL = 2;
    private const int SECOND_SPILL = 1, OFFSET_PARA = 13, OFFSET_BACK = 12, OFFSET_FRONT = 11;
    private const int BACK_MODE = 8, FRONT_MODE = 5, POLY_MODE = 3, MODE_MASK = 3, FRONT_FACE = 2;
    private const int CULL_BACK = 1, CLEAR_DEPTH = 0x88, CLEAR_STENCIL = 0x8C;
    private const string VERTEX_KIND = "vs", PIXEL_KIND = "ps";
    private const uint DEFAULT_MISC = 0x80000000, CULL_MASK = 7u;
    private const double LOD_LIMIT = 15.99, BIAS_LIMIT = 31.99;

    public static GpuState State = new();
    private static readonly Dictionary<uint, GpuState> CONTEXTS = new();

    private static uint _Stack(Cpu c, int i) => M.R32(c.r1 + STACK_OFFSET + (uint)i * WORD_BYTES);

    [Export("gx2", "GX2Init")]
    [Export("gx2", "GX2Shutdown")]
    [Export("gx2", "GX2SetShaderModeEx")]
    [Export("gx2", "GX2LogSetMisc")]
    [Export("gx2", "GX2DebugTagUserString")]
    [Export("gx2", "GX2DebugTagUserStringVA")]
    [Export("gx2", "GX2DebugCaptureFrames")]
    [Export("gx2", "GX2PrintGPUStatus")]
    [Export("gx2", "GX2InitTextureRegs")]
    [Export("gx2", "GX2InitColorBufferRegs")]
    [Export("gx2", "GX2InitDepthBufferRegs")]
    [Export("gx2", "GX2InitDepthBufferHiZEnable")]
    [Export("gx2", "GX2SetTVBuffer")]
    [Export("gx2", "GX2SetTVScale")]
    [Export("gx2", "GX2SetTVEnable")]
    [Export("gx2", "GX2SetDRCBuffer")]
    [Export("gx2", "GX2SetDRCScale")]
    [Export("gx2", "GX2SetDRCEnable")]
    [Export("gx2", "GX2SetSwapInterval")]
    [Export("gx2", "GX2SetStreamOutEnable")]
    [Export("gx2", "GX2SetTessellation")]
    [Export("gx2", "GX2SetMaxTessellationLevel")]
    [Export("gx2", "GX2SetMinTessellationLevel")]
    [Export("gx2", "GX2SetPointLimits")]
    [Export("gx2", "GX2FreeTilingAperture")]
    public static void Nop(Cpu c) => c.r3 = OK;

    [Export("gx2", "GX2SetupContextStateEx")]
    public static void SetupContextState(Cpu c)
    {
        lock (CONTEXTS)
        {
            var s = new GpuState();
            CONTEXTS[c.r3] = s;
            State = s;
        }
    }

    [Export("gx2", "GX2SetContextState")]
    public static void SetContextState(Cpu c)
    {
        lock (CONTEXTS)
        {
            if (c.r3 == 0) State = State.Clone();
            else if (CONTEXTS.TryGetValue(c.r3, out var s)) State = s;
            else CONTEXTS[c.r3] = State = State.Clone();
        }
    }

    [Export("gx2", "GX2SetVertexShader")]
    public static void SetVertexShader(Cpu c) { State.VertexShader = c.r3; ShaderDump.Dump(VERTEX_KIND, c.r3, VERTEX_BYTES, VS_SIZE, VS_PROGRAM); }

    [Export("gx2", "GX2SetPixelShader")]
    public static void SetPixelShader(Cpu c) { State.PixelShader = c.r3; ShaderDump.Dump(PIXEL_KIND, c.r3, PIXEL_BYTES, PS_SIZE, PS_PROGRAM); }

    [Export("gx2", "GX2SetFetchShader")]
    public static void SetFetchShader(Cpu c) => State.FetchShader = c.r3;

    public const uint FETCH_MAGIC = 0x42465348;

    [Export("gx2", "GX2InitFetchShaderEx")]
    public static void InitFetchShader(Cpu c)
    {
        uint fs = c.r3, buffer = c.r4, count = c.r5, attribs = c.r6;
        var bytes = (int)(count * ATTRIBUTE_BYTES);
        if (bytes > 0) M.Span(attribs, bytes).CopyTo(M.Span(buffer, bytes));
        M.W32(buffer + count * ATTRIBUTE_BYTES, FETCH_MAGIC);
        M.W32(fs + FETCH_TYPE, c.r7);
        M.W32(fs + FETCH_RESOURCES, CLEAR);
        M.W32(fs + FETCH_SIZE, FETCH_HEADER + count * ATTRIBUTE_BYTES);
        M.W32(fs + FETCH_BUFFER, buffer);
        M.W32(fs + ATTRIBUTE_COUNT, count);
        M.W32(fs + DIVISOR_COUNT, CLEAR);
    }

    public static (uint Buffer, uint Bytes) FetchLayout(uint fs)
    {
        if (fs == 0) return default;

        var count = M.R32(fs + ATTRIBUTE_COUNT);
        if (count > MAX_ATTRIBUTES) return default;

        var buffer = M.R32(fs + FETCH_BUFFER);
        var bytes = count * ATTRIBUTE_BYTES;
        return M.R32(buffer + bytes) == FETCH_MAGIC ? (buffer, bytes) : default;
    }

    public static Attrib[] Attribs(uint fs)
    {
        var (buffer, bytes) = FetchLayout(fs);
        return Enumerable.Range(0, (int)(bytes / ATTRIBUTE_BYTES)).Select(index =>
        {
            var p = buffer + (uint)index * ATTRIBUTE_BYTES;
            return new Attrib(M.R32(p), M.R32(p + STREAM_INDEX), M.R32(p + STREAM_OFFSET),
                M.R32(p + STREAM_FORMAT), M.R32(p + STREAM_TYPE), M.R32(p + DIVISOR),
                M.R32(p + CHANNELS), M.R32(p + ENDIAN));
        }).ToArray();
    }

    [Export("gx2", "GX2SetAttribBuffer")]
    public static void SetAttribBuffer(Cpu c)
    {
        if (c.r3 >= BUFFER_COUNT) return;

        State.VbSize[c.r3] = c.r4;
        State.VbStride[c.r3] = c.r5;
        State.VbAddr[c.r3] = c.r6;
    }

    [Export("gx2", "GX2SetVertexUniformBlock")]
    public static void SetVertexUniformBlock(Cpu c)
    {
        if (c.r3 >= BLOCK_COUNT) return;

        State.VsUbSize[c.r3] = c.r4;
        State.VsUbAddr[c.r3] = c.r5;
    }

    [Export("gx2", "GX2SetPixelUniformBlock")]
    public static void SetPixelUniformBlock(Cpu c)
    {
        if (c.r3 >= BLOCK_COUNT) return;

        State.PsUbSize[c.r3] = c.r4;
        State.PsUbAddr[c.r3] = c.r5;
    }

    [Export("gx2", "GX2SetVertexUniformReg")]
    public static void SetVertexUniformReg(Cpu c) => _CopyRegs(State.VsRegs, c.r3, c.r4, c.r5);

    [Export("gx2", "GX2SetPixelUniformReg")]
    public static void SetPixelUniformReg(Cpu c) => _CopyRegs(State.PsRegs, c.r3, c.r4, c.r5);

    private static void _CopyRegs(uint[] regs, uint offset, uint count, uint data)
    {
        if (offset >= regs.Length || count == 0) return;

        var length = (int)Math.Min(count, regs.Length - offset);
        _ReadRegisters(regs.AsSpan((int)offset, length), data);
    }

    private static void _ReadRegisters(Span<uint> registers, uint data)
    {
        const int halves = 2;
        if (registers.IsEmpty) return;

        if (M.CHECKED)
        {
            var middle = registers.Length / halves;
            _ReadRegisters(registers[..middle], data);
            var address = data + (uint)middle * WORD_BYTES;
            registers[middle] = M.R32(address);
            _ReadRegisters(registers[(middle + 1)..], address + WORD_BYTES);
            return;
        }

        var bytes = M.Span(data, registers.Length * WORD_BYTES);
        var source = System.Runtime.InteropServices.MemoryMarshal.Cast<byte, uint>(bytes);
        System.Buffers.Binary.BinaryPrimitives.ReverseEndianness(source, registers);
    }

    [Export("gx2", "GX2SetPixelTexture")]
    public static void SetPixelTexture(Cpu c)
    {
        if (c.r4 >= TEXTURE_COUNT) return;

        State.PsTex[c.r4] = c.r3;
    }

    [Export("gx2", "GX2SetVertexTexture")]
    public static void SetVertexTexture(Cpu c)
    {
        if (c.r4 >= TEXTURE_COUNT) return;

        State.VsTex[c.r4] = c.r3;
    }

    [Export("gx2", "GX2SetPixelSampler")]
    public static void SetPixelSampler(Cpu c)
    {
        if (c.r4 >= TEXTURE_COUNT) return;

        _ReadRegisters(State.PsSampler[c.r4], c.r3);
    }

    [Export("gx2", "GX2SetVertexSampler")]
    public static void SetVertexSampler(Cpu c)
    {
        if (c.r4 >= TEXTURE_COUNT) return;

        _ReadRegisters(State.VsSampler[c.r4], c.r3);
    }

    [Export("gx2", "GX2SetPixelSamplerBorderColor")]
    [Export("gx2", "GX2SetVertexSamplerBorderColor")]
    public static void SetBorderColor(Cpu c) { }

    private static void _Field(uint addr, int shift, int bits, uint value)
    {
        var mask = ShiftLeft(Flag(bits) - 1, shift);
        M.W32(addr, Combine(Without(M.R32(addr), mask), Mask(ShiftLeft(value, shift), mask)));
    }

    [Export("gx2", "GX2InitSampler")]
    public static void InitSampler(Cpu c)
    {

        M.W32(c.r3, CLEAR); M.W32(c.r3 + SAMPLER_LOD, CLEAR); M.W32(c.r3 + SAMPLER_MISC, DEFAULT_MISC);
        _Field(c.r3, CLAMP_X, SAMPLER_WIDTH, c.r4); _Field(c.r3, CLAMP_Y, SAMPLER_WIDTH, c.r4); _Field(c.r3, CLAMP_Z, SAMPLER_WIDTH, c.r4);
        _Field(c.r3, MAG_FILTER, SAMPLER_WIDTH, c.r5); _Field(c.r3, MIN_FILTER, SAMPLER_WIDTH, c.r5);
        _Field(c.r3 + SAMPLER_LOD, MAX_LOD, LOD_WIDTH, FULL_LOD);
    }

    [Export("gx2", "GX2InitSamplerXYFilter")]
    public static void InitSamplerXYFilter(Cpu c) { _Field(c.r3, MAG_FILTER, SAMPLER_WIDTH, c.r4); _Field(c.r3, MIN_FILTER, SAMPLER_WIDTH, c.r5); _Field(c.r3, ANISO_FILTER, SAMPLER_WIDTH, c.r6); }

    [Export("gx2", "GX2InitSamplerZMFilter")]
    public static void InitSamplerZMFilter(Cpu c) { _Field(c.r3, Z_FILTER, FILTER_WIDTH, c.r4); _Field(c.r3, MIP_FILTER, FILTER_WIDTH, c.r5); }

    [Export("gx2", "GX2InitSamplerClamping")]
    public static void InitSamplerClamping(Cpu c) { _Field(c.r3, CLAMP_X, SAMPLER_WIDTH, c.r4); _Field(c.r3, CLAMP_Y, SAMPLER_WIDTH, c.r5); _Field(c.r3, CLAMP_Z, SAMPLER_WIDTH, c.r6); }

    [Export("gx2", "GX2InitSamplerBorderType")]
    public static void InitSamplerBorderType(Cpu c) => _Field(c.r3, BORDER_TYPE, FILTER_WIDTH, c.r4);

    [Export("gx2", "GX2InitSamplerDepthCompare")]
    public static void InitSamplerDepthCompare(Cpu c) => _Field(c.r3, DEPTH_COMPARE, SAMPLER_WIDTH, c.r4);

    [Export("gx2", "GX2InitSamplerLOD")]
    public static void InitSamplerLod(Cpu c)
    {
        static uint Fixed(double v, double max, int frac) => (uint)(int)Math.Round(Math.Clamp(v, -max, max) * SignedFlag(frac));
        _Field(c.r3 + SAMPLER_LOD, MIN_LOD, LOD_WIDTH, Fixed(Math.Max(LOD_FLOOR, c.f1), LOD_LIMIT, LOD_FRACTION));
        _Field(c.r3 + SAMPLER_LOD, MAX_LOD, LOD_WIDTH, Fixed(Math.Max(LOD_FLOOR, c.f2), LOD_LIMIT, LOD_FRACTION));
        _Field(c.r3 + SAMPLER_LOD, BIAS_SHIFT, BIAS_WIDTH, Mask(Fixed(c.f3, BIAS_LIMIT, LOD_FRACTION), BIAS_MASK));
    }
}
