using static BitHelper;

namespace Boom.Wiiu.Gpu;

internal readonly record struct GlFormat(uint Internal, uint Format, uint Type, bool Compressed, int Bits, bool Depth, bool Integer)
{
    private const int FORMAT_MASK = 0x3F, KIND_MASK = 0xF00, R32F_X8_X24 = 0x1C, UINT = 0x100, SINT = 0x300;
    private const int R8 = 0x01, BYTE_BITS = 8, R16 = 0x05, R16F = 0x06, RG8 = 0x07, RGB565 = 0x08;
    private const int RGB5_A1 = 0x0A, RGBA4 = 0x0B, HALFWORD_BITS = 16, R32 = 0x0D, R32F = 0x0E, RG16 = 0x0F;
    private const int RG16F = 0x10, D24_S8 = 0x11, R11_G11_B10 = 0x16, RGB10_A2 = 0x19, RGBA8 = 0x1A;
    private const int WORD_BITS = 32, RG32 = 0x1D, RG32F = 0x1E, RGBA16 = 0x1F, RGBA16F = 0x20, RGBA32 = 0x22;
    private const int RGBA32F = 0x23, BC1 = 0x31, BC2 = 0x32, BC3 = 0x33, SRGB = 0x400, BC4 = 0x34;
    private const int DOUBLEWORD_BITS = 64, BC5 = 0x35, SNORM = 0x200, NO_FORMAT = 0, NO_TYPE = 0;
    private const int QUADWORD_BITS = 128;

    public static GlFormat? From(uint gx2, bool asDepth)
    {
        var f = Mask(gx2, FORMAT_MASK);
        var kind = Mask(gx2, KIND_MASK);
        return asDepth ? _Depth(f) : _Color(f, kind);
    }

    private static GlFormat _Depth(uint f)
    {
        return f switch
        {
            R16 => new GlFormat(Gl.DEPTH_COMPONENT16, Gl.DEPTH_COMPONENT, Gl.UNSIGNED_SHORT, false, HALFWORD_BITS, true, false),
            R32F => new GlFormat(Gl.DEPTH_COMPONENT32F, Gl.DEPTH_COMPONENT, Gl.FLOAT, false, WORD_BITS, true, false),
            R32F_X8_X24 => new GlFormat(Gl.DEPTH32F_STENCIL8, Gl.DEPTH_STENCIL, Gl.FLOAT_32_UNSIGNED_INT_24_8_REV, false, DOUBLEWORD_BITS, true, false),
            _ => new GlFormat(Gl.DEPTH24_STENCIL8, Gl.DEPTH_STENCIL, Gl.UNSIGNED_INT_24_8, false, WORD_BITS, true, false),
        };
    }

    private static uint _SignedType(uint type) => type switch
    {
        Gl.UNSIGNED_BYTE => Gl.BYTE,
        Gl.UNSIGNED_SHORT => Gl.SHORT,
        _ => type,
    };

    private static GlFormat? _Color(uint f, uint kind)
    {
        GlFormat Normalized(uint unorm, uint snorm, uint ui, uint glFormat, uint glIntFormat, uint type, int bits) => kind switch
        {
            SNORM => new GlFormat(snorm, glFormat, _SignedType(type), false, bits, false, false),
            UINT or SINT => new GlFormat(ui, glIntFormat, type, false, bits, false, true),
            _ => new GlFormat(unorm, glFormat, type, false, bits, false, false),
        };
        return f switch
        {
            R8 => Normalized(Gl.R8, Gl.R8_SNORM, Gl.R8UI, Gl.RED, Gl.RED_INTEGER, Gl.UNSIGNED_BYTE, BYTE_BITS),
            R16 => Normalized(Gl.R16, Gl.R16_SNORM, Gl.R16UI, Gl.RED, Gl.RED_INTEGER, Gl.UNSIGNED_SHORT, HALFWORD_BITS),
            R16F => new GlFormat(Gl.R16F, Gl.RED, Gl.HALF_FLOAT, false, HALFWORD_BITS, false, false),
            RG8 => Normalized(Gl.RG8, Gl.RG8_SNORM, Gl.RG8UI, Gl.RG, Gl.RG_INTEGER, Gl.UNSIGNED_BYTE, HALFWORD_BITS),
            RGB565 => new GlFormat(Gl.RGB565, Gl.RGB, Gl.UNSIGNED_SHORT_5_6_5_REV, false, HALFWORD_BITS, false, false),
            RGB5_A1 => new GlFormat(Gl.RGB5_A1, Gl.RGBA, Gl.UNSIGNED_SHORT_1_5_5_5_REV, false, HALFWORD_BITS, false, false),
            RGBA4 => new GlFormat(Gl.RGBA4, Gl.RGBA, Gl.UNSIGNED_SHORT_4_4_4_4_REV, false, HALFWORD_BITS, false, false),
            R32 => new GlFormat(Gl.R32UI, Gl.RED_INTEGER, Gl.UNSIGNED_INT, false, WORD_BITS, false, true),
            R32F => new GlFormat(Gl.R32F, Gl.RED, Gl.FLOAT, false, WORD_BITS, false, false),
            RG16 => Normalized(Gl.RG16, Gl.RG16_SNORM, Gl.RG16UI, Gl.RG, Gl.RG_INTEGER, Gl.UNSIGNED_SHORT, WORD_BITS),
            RG16F => new GlFormat(Gl.RG16F, Gl.RG, Gl.HALF_FLOAT, false, WORD_BITS, false, false),
            D24_S8 => new GlFormat(Gl.R32UI, Gl.RED_INTEGER, Gl.UNSIGNED_INT, false, WORD_BITS, false, true),
            R11_G11_B10 => new GlFormat(Gl.R11F_G11F_B10F, Gl.RGB, Gl.UNSIGNED_INT_10F_11F_11F_REV, false, WORD_BITS, false, false),
            RGB10_A2 => new GlFormat(Gl.RGB10_A2, Gl.RGBA, Gl.UNSIGNED_INT_2_10_10_10_REV, false, WORD_BITS, false, false),
            RGBA8 => kind == SRGB ? new GlFormat(Gl.SRGB8_ALPHA8, Gl.RGBA, Gl.UNSIGNED_BYTE, false, WORD_BITS, false, false)
                : Normalized(Gl.RGBA8, Gl.RGBA8_SNORM, Gl.RGBA8UI, Gl.RGBA, Gl.RGBA_INTEGER, Gl.UNSIGNED_BYTE, WORD_BITS),
            RG32 => new GlFormat(Gl.RG32UI, Gl.RG_INTEGER, Gl.UNSIGNED_INT, false, DOUBLEWORD_BITS, false, true),
            RG32F => new GlFormat(Gl.RG32F, Gl.RG, Gl.FLOAT, false, DOUBLEWORD_BITS, false, false),
            RGBA16 => Normalized(Gl.RGBA16, Gl.RGBA16_SNORM, Gl.RGBA16UI, Gl.RGBA, Gl.RGBA_INTEGER, Gl.UNSIGNED_SHORT, DOUBLEWORD_BITS),
            RGBA16F => new GlFormat(Gl.RGBA16F, Gl.RGBA, Gl.HALF_FLOAT, false, DOUBLEWORD_BITS, false, false),
            RGBA32 => new GlFormat(Gl.RGBA32UI, Gl.RGBA_INTEGER, Gl.UNSIGNED_INT, false, QUADWORD_BITS, false, true),
            RGBA32F => new GlFormat(Gl.RGBA32F, Gl.RGBA, Gl.FLOAT, false, QUADWORD_BITS, false, false),
            _ => _Compressed(f, kind),
        };
    }

    private static GlFormat? _Compressed(uint f, uint kind) => f switch
    {
        BC1 => new GlFormat(kind == SRGB ? Gl.COMPRESSED_SRGB_ALPHA_S3TC_DXT1_EXT : Gl.COMPRESSED_RGBA_S3TC_DXT1_EXT, NO_FORMAT, NO_TYPE, true, DOUBLEWORD_BITS, false, false),
        BC2 => new GlFormat(kind == SRGB ? Gl.COMPRESSED_SRGB_ALPHA_S3TC_DXT3_EXT : Gl.COMPRESSED_RGBA_S3TC_DXT3_EXT, NO_FORMAT, NO_TYPE, true, QUADWORD_BITS, false, false),
        BC3 => new GlFormat(kind == SRGB ? Gl.COMPRESSED_SRGB_ALPHA_S3TC_DXT5_EXT : Gl.COMPRESSED_RGBA_S3TC_DXT5_EXT, NO_FORMAT, NO_TYPE, true, QUADWORD_BITS, false, false),
        BC4 => new GlFormat(kind == SNORM ? Gl.COMPRESSED_SIGNED_RED_RGTC1 : Gl.COMPRESSED_RED_RGTC1, NO_FORMAT, NO_TYPE, true, DOUBLEWORD_BITS, false, false),
        BC5 => new GlFormat(kind == SNORM ? Gl.COMPRESSED_SIGNED_RG_RGTC2 : Gl.COMPRESSED_RG_RGTC2, NO_FORMAT, NO_TYPE, true, QUADWORD_BITS, false, false),
        _ => null,
    };
}
