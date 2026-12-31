using System.Runtime.InteropServices;
using System.Text;
using static SDL.SDL3;

namespace Boom.Wiiu.Gpu;

internal unsafe delegate bool CompileStage(uint shader, string source, byte* text, int length, string? pixel);

internal static unsafe partial class Gl
{
    public const uint DEPTH_BUFFER_BIT = 0x100, STENCIL_BUFFER_BIT = 0x400, COLOR_BUFFER_BIT = 0x4000;
    public const uint POINTS = 0, LINES = 1, LINE_LOOP = 2, LINE_STRIP = 3, TRIANGLES = 4, TRIANGLE_STRIP = 5, TRIANGLE_FAN = 6;
    public const uint UNSIGNED_BYTE = 0x1401, BYTE = 0x1400, UNSIGNED_SHORT = 0x1403, SHORT = 0x1402, UNSIGNED_INT = 0x1405, INT = 0x1404, FLOAT = 0x1406, HALF_FLOAT = 0x140B;
    public const uint UNSIGNED_SHORT_5_6_5 = 0x8363, UNSIGNED_SHORT_5_6_5_REV = 0x8364, UNSIGNED_SHORT_4_4_4_4_REV = 0x8365, UNSIGNED_SHORT_1_5_5_5_REV = 0x8366;
    public const uint UNSIGNED_INT_2_10_10_10_REV = 0x8368, UNSIGNED_INT_10F_11F_11F_REV = 0x8C3B, UNSIGNED_INT_24_8 = 0x84FA, FLOAT_32_UNSIGNED_INT_24_8_REV = 0x8DAD;
    public const uint RED = 0x1903, RG = 0x8227, RGB = 0x1907, RGBA = 0x1908, BGRA = 0x80E1, RED_INTEGER = 0x8D94, RG_INTEGER = 0x8228, RGBA_INTEGER = 0x8D99, DEPTH_COMPONENT = 0x1902, DEPTH_STENCIL = 0x84F9;
    public const uint R8 = 0x8229, RG8 = 0x822B, RGBA8 = 0x8058, SRGB8_ALPHA8 = 0x8C43, R16 = 0x822A, RG16 = 0x822C, RGBA16 = 0x805B, R16F = 0x822D, RG16F = 0x822F, RGBA16F = 0x881A;
    public const uint R32F = 0x822E, RG32F = 0x8230, RGBA32F = 0x8814, R32UI = 0x8236, RG32UI = 0x823C, RGBA32UI = 0x8D70, R8UI = 0x8232, RG8UI = 0x8238, RGBA8UI = 0x8D7C, R16UI = 0x8234, RG16UI = 0x823A, RGBA16UI = 0x8D76;
    public const uint R8_SNORM = 0x8F94, RG8_SNORM = 0x8F95, RGBA8_SNORM = 0x8F97, R16_SNORM = 0x8F98, RG16_SNORM = 0x8F99, RGBA16_SNORM = 0x8F9B;
    public const uint RGB565 = 0x8D62, RGB5_A1 = 0x8057, RGBA4 = 0x8056, RGB10_A2 = 0x8059, R11F_G11F_B10F = 0x8C3A;
    public const uint DEPTH_COMPONENT16 = 0x81A5, DEPTH_COMPONENT32F = 0x8CAC, DEPTH24_STENCIL8 = 0x88F0, DEPTH32F_STENCIL8 = 0x8CAD;
    public const uint COMPRESSED_RGBA_S3TC_DXT1_EXT = 0x83F1, COMPRESSED_RGBA_S3TC_DXT3_EXT = 0x83F2, COMPRESSED_RGBA_S3TC_DXT5_EXT = 0x83F3;
    public const uint COMPRESSED_SRGB_ALPHA_S3TC_DXT1_EXT = 0x8C4D, COMPRESSED_SRGB_ALPHA_S3TC_DXT3_EXT = 0x8C4E, COMPRESSED_SRGB_ALPHA_S3TC_DXT5_EXT = 0x8C4F;
    public const uint COMPRESSED_RED_RGTC1 = 0x8DBB, COMPRESSED_SIGNED_RED_RGTC1 = 0x8DBC, COMPRESSED_RG_RGTC2 = 0x8DBD, COMPRESSED_SIGNED_RG_RGTC2 = 0x8DBE;
    public const uint TEXTURE_1D = 0x0DE0, TEXTURE_2D = 0x0DE1, TEXTURE_3D = 0x806F, TEXTURE_2D_ARRAY = 0x8C1A, TEXTURE_CUBE_MAP = 0x8513, TEXTURE_CUBE_MAP_ARRAY = 0x9009, TEXTURE_1D_ARRAY = 0x8C18;
    public const uint TEXTURE_MIN_FILTER = 0x2801, TEXTURE_MAG_FILTER = 0x2800, TEXTURE_WRAP_S = 0x2802, TEXTURE_WRAP_T = 0x2803, TEXTURE_WRAP_R = 0x8072;
    public const uint TEXTURE_BASE_LEVEL = 0x813C, TEXTURE_MAX_LEVEL = 0x813D, TEXTURE_MIN_LOD = 0x813A, TEXTURE_MAX_LOD = 0x813B, TEXTURE_LOD_BIAS = 0x8501;
    public const uint TEXTURE_SWIZZLE_RGBA = 0x8E46, TEXTURE_BORDER_COLOR = 0x1004, TEXTURE_COMPARE_MODE = 0x884C, TEXTURE_COMPARE_FUNC = 0x884D, COMPARE_REF_TO_TEXTURE = 0x884E, TEXTURE_MAX_ANISOTROPY = 0x84FE;
    public const uint NEAREST = 0x2600, LINEAR = 0x2601, NEAREST_MIPMAP_NEAREST = 0x2700, LINEAR_MIPMAP_NEAREST = 0x2701, NEAREST_MIPMAP_LINEAR = 0x2702, LINEAR_MIPMAP_LINEAR = 0x2703;
    public const uint REPEAT = 0x2901, CLAMP_TO_EDGE = 0x812F, CLAMP_TO_BORDER = 0x812D, MIRRORED_REPEAT = 0x8370, MIRROR_CLAMP_TO_EDGE = 0x8743;
    public const uint BLEND_ZERO = 0, BLEND_ONE = 1, ALPHA = 0x1906;
    public const uint FRAMEBUFFER = 0x8D40, READ_FRAMEBUFFER = 0x8CA8, DRAW_FRAMEBUFFER = 0x8CA9, COLOR_ATTACHMENT0 = 0x8CE0, DEPTH_ATTACHMENT = 0x8D00, STENCIL_ATTACHMENT = 0x8D20, DEPTH_STENCIL_ATTACHMENT = 0x821A, FRAMEBUFFER_COMPLETE = 0x8CD5, NONE = 0;
    public const uint ARRAY_BUFFER = 0x8892, ELEMENT_ARRAY_BUFFER = 0x8893, SHADER_STORAGE_BUFFER = 0x90D2, UNIFORM_BUFFER = 0x8A11, DYNAMIC_STORAGE_BIT = 0x0100, STREAM_DRAW = 0x88E0, STATIC_DRAW = 0x88E4, DYNAMIC_DRAW = 0x88E8;
    public const uint VERTEX_SHADER = 0x8B31, FRAGMENT_SHADER = 0x8B30, COMPILE_STATUS = 0x8B81, LINK_STATUS = 0x8B82, INFO_LOG_LENGTH = 0x8B84;
    public const uint BLEND = 0x0BE2, DEPTH_TEST = 0x0B71, STENCIL_TEST = 0x0B90, CULL_FACE = 0x0B44, SCISSOR_TEST = 0x0C11, POLYGON_OFFSET_FILL = 0x8037, PRIMITIVE_RESTART = 0x8F9D, FRAMEBUFFER_SRGB = 0x8DB9, DEBUG_OUTPUT = 0x92E0, DEBUG_OUTPUT_SYNCHRONOUS = 0x8242, PROGRAM_POINT_SIZE = 0x8642, DEPTH_CLAMP = 0x864F, SAMPLE_ALPHA_TO_COVERAGE = 0x809E, RASTERIZER_DISCARD = 0x8C89;
    public const uint FRONT = 0x0404, BACK = 0x0405, FRONT_AND_BACK = 0x0408, CW = 0x0900, CCW = 0x0901;
    public const uint FUNC_ADD = 0x8006, FUNC_SUBTRACT = 0x800A, FUNC_REVERSE_SUBTRACT = 0x800B, MIN = 0x8007, MAX = 0x8008;
    public const uint LOWER_LEFT = 0x8CA1, UPPER_LEFT = 0x8CA2, NEGATIVE_ONE_TO_ONE = 0x935E, ZERO_TO_ONE = 0x935F;
    public const uint COLOR = 0x1800, DEPTH = 0x1801, STENCIL = 0x1802;
    public const uint PACK_ALIGNMENT = 0x0D05, UNPACK_ALIGNMENT = 0x0CF5, UNPACK_ROW_LENGTH = 0x0CF2;
    public const uint KEEP = 0x1E00, POINT = 0x1B00, LINE = 0x1B01, FILL = 0x1B02;

    public static delegate* unmanaged<uint, void> Clear;
    public static delegate* unmanaged<int, int, int, int, void> Viewport;
    public static delegate* unmanaged<int, float, float, float, float, void> ViewportIndexedf;
    public static delegate* unmanaged<double, double, void> DepthRange;
    public static delegate* unmanaged<int, int, int, int, void> Scissor;
    public static delegate* unmanaged<uint, void> Enable;
    public static delegate* unmanaged<uint, void> Disable;
    public static delegate* unmanaged<uint, uint, void> Enablei;
    public static delegate* unmanaged<uint, uint, void> Disablei;
    public static delegate* unmanaged<uint, uint, uint, uint, uint, void> BlendFuncSeparatei;
    public static delegate* unmanaged<uint, uint, uint, void> BlendEquationSeparatei;
    public static delegate* unmanaged<float, float, float, float, void> BlendColor;
    public static delegate* unmanaged<uint, byte, byte, byte, byte, void> ColorMaski;
    public static delegate* unmanaged<uint, void> DepthFunc;
    public static delegate* unmanaged<byte, void> DepthMask;
    public static delegate* unmanaged<uint, uint, int, uint, void> StencilFuncSeparate;
    public static delegate* unmanaged<uint, uint, uint, uint, void> StencilOpSeparate;
    public static delegate* unmanaged<uint, uint, void> StencilMaskSeparate;
    public static delegate* unmanaged<uint, void> CullFace;
    public static delegate* unmanaged<uint, void> FrontFace;
    public static delegate* unmanaged<float, float, void> PolygonOffset;
    public static delegate* unmanaged<uint, uint, void> PolygonMode;
    public static delegate* unmanaged<uint, uint, void> ClipControl;
    public static delegate* unmanaged<uint, void> PrimitiveRestartIndex;
    public static delegate* unmanaged<float, void> LineWidth;
    public static delegate* unmanaged<float, void> PointSize;

    public static delegate* unmanaged<uint, int, uint*, void> CreateTextures;
    public static delegate* unmanaged<int, uint*, void> DeleteTextures;
    public static delegate* unmanaged<uint, int, uint, int, int, void> TextureStorage2D;
    public static delegate* unmanaged<uint, int, uint, int, int, int, void> TextureStorage3D;
    public static delegate* unmanaged<uint, int, int, int, int, int, uint, uint, void*, void> TextureSubImage2D;
    public static delegate* unmanaged<uint, int, int, int, int, int, int, int, uint, uint, void*, void> TextureSubImage3D;
    public static delegate* unmanaged<uint, int, int, int, int, int, uint, int, void*, void> CompressedTextureSubImage2D;
    public static delegate* unmanaged<uint, int, int, int, int, int, int, int, uint, int, void*, void> CompressedTextureSubImage3D;
    public static delegate* unmanaged<uint, uint, int, void> TextureParameteri;
    public static delegate* unmanaged<uint, uint, int*, void> TextureParameteriv;
    public static delegate* unmanaged<uint, uint, void> BindTextureUnit;
    public static delegate* unmanaged<uint, int, uint, uint, int, void*, void> GetTextureImage;
    public static delegate* unmanaged<uint, int, int, int, int, int, int, int, uint, uint, int, void*, void> GetTextureSubImage;
    public static delegate* unmanaged<uint, int, int, int, int, int, int, int, int, void*, void> GetCompressedTextureSubImage;
    public static delegate* unmanaged<uint, uint, int, int, int, int, uint, uint, int, int, int, int, int, int, int, void> CopyImageSubData;
    public static delegate* unmanaged<int, uint*, void> CreateSamplers;
    public static delegate* unmanaged<uint, uint, int, void> SamplerParameteri;
    public static delegate* unmanaged<uint, uint, float, void> SamplerParameterf;
    public static delegate* unmanaged<uint, uint, float*, void> SamplerParameterfv;
    public static delegate* unmanaged<uint, uint, void> BindSampler;

    public static delegate* unmanaged<int, uint*, void> CreateFramebuffers;
    public static delegate* unmanaged<int, uint*, void> DeleteFramebuffers;
    public static delegate* unmanaged<uint, uint, uint, int, void> NamedFramebufferTexture;
    public static delegate* unmanaged<uint, uint, uint, int, int, void> NamedFramebufferTextureLayer;
    public static delegate* unmanaged<uint, int, uint*, void> NamedFramebufferDrawBuffers;
    public static delegate* unmanaged<uint, uint, uint> CheckNamedFramebufferStatus;
    public static delegate* unmanaged<uint, uint, void> BindFramebuffer;
    public static delegate* unmanaged<uint, uint, int, int, int, int, int, int, int, int, uint, uint, void> BlitNamedFramebuffer;
    public static delegate* unmanaged<uint, uint, int, float*, void> ClearNamedFramebufferfv;
    public static delegate* unmanaged<uint, uint, int, float, int, void> ClearNamedFramebufferfi;
    public static delegate* unmanaged<uint, uint, int, int*, void> ClearNamedFramebufferiv;

    public static delegate* unmanaged<int, uint*, void> CreateBuffers;
    public static delegate* unmanaged<int, uint*, void> DeleteBuffers;
    public static delegate* unmanaged<uint, nint, void*, uint, void> NamedBufferData;
    public static delegate* unmanaged<uint, nint, nint, void*, void> NamedBufferSubData;
    public static delegate* unmanaged<uint, uint, uint, void> BindBufferBase;
    public static delegate* unmanaged<uint, uint, uint, nint, nint, void> BindBufferRange;
    public static delegate* unmanaged<int, uint*, void> CreateVertexArrays;
    public static delegate* unmanaged<uint, void> BindVertexArray;
    public static delegate* unmanaged<uint, uint, void> VertexArrayElementBuffer;
    public static delegate* unmanaged<uint, int, int, int, void> DrawArraysInstanced;
    public static delegate* unmanaged<uint, int, uint, void*, int, int, void> DrawElementsInstancedBaseVertex;

    public static delegate* unmanaged<uint, uint> CreateShader;
    public static delegate* unmanaged<uint, int, byte**, int*, void> ShaderSource;
    public static delegate* unmanaged<uint, void> CompileShader;
    public static delegate* unmanaged<uint, uint, int*, void> GetShaderiv;
    public static delegate* unmanaged<uint, int, int*, byte*, void> GetShaderInfoLog;
    public static delegate* unmanaged<uint, void> DeleteShader;
    public static delegate* unmanaged<uint> CreateProgram;
    public static delegate* unmanaged<uint, uint, void> AttachShader;
    public static delegate* unmanaged<uint, void> LinkProgram;
    public static delegate* unmanaged<uint, uint, int*, void> GetProgramiv;
    public static delegate* unmanaged<uint, int, int*, byte*, void> GetProgramInfoLog;
    public static delegate* unmanaged<uint, void> UseProgram;
    public static delegate* unmanaged<uint, byte*, int> GetUniformLocation;
    public static delegate* unmanaged<uint, int, int, int*, void> ProgramUniform1iv;
    public static delegate* unmanaged<uint, int, int, void> ProgramUniform1i;
    public static delegate* unmanaged<uint, int, float, void> ProgramUniform1f;

    public static delegate* unmanaged<uint> GetError;
    public static delegate* unmanaged<uint, int, uint*, void> CreateQueries;
    public static delegate* unmanaged<uint, uint, void> BeginQuery;
    public static delegate* unmanaged<uint, void> EndQuery;
    public static delegate* unmanaged<uint, uint, uint*, void> GetQueryObjectuiv;
    public const uint SAMPLES_PASSED = 0x8914, QUERY_RESULT = 0x8866;
    public static delegate* unmanaged<void> Finish;
    public static delegate* unmanaged<void> Flush;
    public static delegate* unmanaged<uint, int, void> PixelStorei;
    public static delegate* unmanaged<uint, byte*> GetString;
    public static delegate* unmanaged<delegate* unmanaged<uint, uint, uint, uint, int, byte*, void*, void>, void*, void> DebugMessageCallback;

    private const string GL_PREFIX = "gl", EMPTY_LOG = "";
    private const char TERMINATOR = '\0';
    private const int SOURCE_COUNT = 1, MIN_LOG_LENGTH = 1;
    private const uint INVALID_HANDLE = 0;

    private static nint _LoadEntry(string entry)
    {
        var name = GL_PREFIX + entry;
        var p = (nint)SDL_GL_GetProcAddress(name);
        if (p == 0) throw new InvalidOperationException($"OpenGL entry point {name} is missing (need OpenGL 4.5).");

        return p;
    }

    internal static bool CubeMipmaps { get; private set; }

    public static void Load()
    {
        CubeMipmaps = true;
        Clear = (delegate* unmanaged<uint, void>)_LoadEntry(nameof(Clear));
        Viewport = (delegate* unmanaged<int, int, int, int, void>)_LoadEntry(nameof(Viewport));
        ViewportIndexedf = (delegate* unmanaged<int, float, float, float, float, void>)_LoadEntry(nameof(ViewportIndexedf));
        DepthRange = (delegate* unmanaged<double, double, void>)_LoadEntry(nameof(DepthRange));
        Scissor = (delegate* unmanaged<int, int, int, int, void>)_LoadEntry(nameof(Scissor));
        Enable = (delegate* unmanaged<uint, void>)_LoadEntry(nameof(Enable));
        Disable = (delegate* unmanaged<uint, void>)_LoadEntry(nameof(Disable));
        Enablei = (delegate* unmanaged<uint, uint, void>)_LoadEntry(nameof(Enablei));
        Disablei = (delegate* unmanaged<uint, uint, void>)_LoadEntry(nameof(Disablei));
        BlendFuncSeparatei = (delegate* unmanaged<uint, uint, uint, uint, uint, void>)_LoadEntry(nameof(BlendFuncSeparatei));
        BlendEquationSeparatei = (delegate* unmanaged<uint, uint, uint, void>)_LoadEntry(nameof(BlendEquationSeparatei));
        BlendColor = (delegate* unmanaged<float, float, float, float, void>)_LoadEntry(nameof(BlendColor));
        ColorMaski = (delegate* unmanaged<uint, byte, byte, byte, byte, void>)_LoadEntry(nameof(ColorMaski));
        DepthFunc = (delegate* unmanaged<uint, void>)_LoadEntry(nameof(DepthFunc));
        DepthMask = (delegate* unmanaged<byte, void>)_LoadEntry(nameof(DepthMask));
        StencilFuncSeparate = (delegate* unmanaged<uint, uint, int, uint, void>)_LoadEntry(nameof(StencilFuncSeparate));
        StencilOpSeparate = (delegate* unmanaged<uint, uint, uint, uint, void>)_LoadEntry(nameof(StencilOpSeparate));
        StencilMaskSeparate = (delegate* unmanaged<uint, uint, void>)_LoadEntry(nameof(StencilMaskSeparate));
        CullFace = (delegate* unmanaged<uint, void>)_LoadEntry(nameof(CullFace));
        FrontFace = (delegate* unmanaged<uint, void>)_LoadEntry(nameof(FrontFace));
        PolygonOffset = (delegate* unmanaged<float, float, void>)_LoadEntry(nameof(PolygonOffset));
        PolygonMode = (delegate* unmanaged<uint, uint, void>)_LoadEntry(nameof(PolygonMode));
        ClipControl = (delegate* unmanaged<uint, uint, void>)_LoadEntry(nameof(ClipControl));
        PrimitiveRestartIndex = (delegate* unmanaged<uint, void>)_LoadEntry(nameof(PrimitiveRestartIndex));
        LineWidth = (delegate* unmanaged<float, void>)_LoadEntry(nameof(LineWidth));
        PointSize = (delegate* unmanaged<float, void>)_LoadEntry(nameof(PointSize));

        CreateTextures = (delegate* unmanaged<uint, int, uint*, void>)_LoadEntry(nameof(CreateTextures));
        DeleteTextures = (delegate* unmanaged<int, uint*, void>)_LoadEntry(nameof(DeleteTextures));
        TextureStorage2D = (delegate* unmanaged<uint, int, uint, int, int, void>)_LoadEntry(nameof(TextureStorage2D));
        TextureStorage3D = (delegate* unmanaged<uint, int, uint, int, int, int, void>)_LoadEntry(nameof(TextureStorage3D));
        TextureSubImage2D = (delegate* unmanaged<uint, int, int, int, int, int, uint, uint, void*, void>)_LoadEntry(nameof(TextureSubImage2D));
        TextureSubImage3D = (delegate* unmanaged<uint, int, int, int, int, int, int, int, uint, uint, void*, void>)_LoadEntry(nameof(TextureSubImage3D));
        CompressedTextureSubImage2D = (delegate* unmanaged<uint, int, int, int, int, int, uint, int, void*, void>)_LoadEntry(nameof(CompressedTextureSubImage2D));
        CompressedTextureSubImage3D = (delegate* unmanaged<uint, int, int, int, int, int, int, int, uint, int, void*, void>)_LoadEntry(nameof(CompressedTextureSubImage3D));
        TextureParameteri = (delegate* unmanaged<uint, uint, int, void>)_LoadEntry(nameof(TextureParameteri));
        TextureParameteriv = (delegate* unmanaged<uint, uint, int*, void>)_LoadEntry(nameof(TextureParameteriv));
        BindTextureUnit = (delegate* unmanaged<uint, uint, void>)_LoadEntry(nameof(BindTextureUnit));
        GetTextureImage = (delegate* unmanaged<uint, int, uint, uint, int, void*, void>)_LoadEntry(nameof(GetTextureImage));
        GetTextureSubImage = (delegate* unmanaged<uint, int, int, int, int, int, int, int, uint, uint, int, void*, void>)_LoadEntry(nameof(GetTextureSubImage));
        GetCompressedTextureSubImage = (delegate* unmanaged<uint, int, int, int, int, int, int, int, int, void*, void>)_LoadEntry(nameof(GetCompressedTextureSubImage));
        CopyImageSubData = (delegate* unmanaged<uint, uint, int, int, int, int, uint, uint, int, int, int, int, int, int, int, void>)_LoadEntry(nameof(CopyImageSubData));
        CreateSamplers = (delegate* unmanaged<int, uint*, void>)_LoadEntry(nameof(CreateSamplers));
        SamplerParameteri = (delegate* unmanaged<uint, uint, int, void>)_LoadEntry(nameof(SamplerParameteri));
        SamplerParameterf = (delegate* unmanaged<uint, uint, float, void>)_LoadEntry(nameof(SamplerParameterf));
        SamplerParameterfv = (delegate* unmanaged<uint, uint, float*, void>)_LoadEntry(nameof(SamplerParameterfv));
        BindSampler = (delegate* unmanaged<uint, uint, void>)_LoadEntry(nameof(BindSampler));

        CreateFramebuffers = (delegate* unmanaged<int, uint*, void>)_LoadEntry(nameof(CreateFramebuffers));
        DeleteFramebuffers = (delegate* unmanaged<int, uint*, void>)_LoadEntry(nameof(DeleteFramebuffers));
        NamedFramebufferTexture = (delegate* unmanaged<uint, uint, uint, int, void>)_LoadEntry(nameof(NamedFramebufferTexture));
        NamedFramebufferTextureLayer = (delegate* unmanaged<uint, uint, uint, int, int, void>)_LoadEntry(nameof(NamedFramebufferTextureLayer));
        NamedFramebufferDrawBuffers = (delegate* unmanaged<uint, int, uint*, void>)_LoadEntry(nameof(NamedFramebufferDrawBuffers));
        CheckNamedFramebufferStatus = (delegate* unmanaged<uint, uint, uint>)_LoadEntry(nameof(CheckNamedFramebufferStatus));
        BindFramebuffer = (delegate* unmanaged<uint, uint, void>)_LoadEntry(nameof(BindFramebuffer));
        BlitNamedFramebuffer = (delegate* unmanaged<uint, uint, int, int, int, int, int, int, int, int, uint, uint, void>)_LoadEntry(nameof(BlitNamedFramebuffer));
        ClearNamedFramebufferfv = (delegate* unmanaged<uint, uint, int, float*, void>)_LoadEntry(nameof(ClearNamedFramebufferfv));
        ClearNamedFramebufferfi = (delegate* unmanaged<uint, uint, int, float, int, void>)_LoadEntry(nameof(ClearNamedFramebufferfi));
        ClearNamedFramebufferiv = (delegate* unmanaged<uint, uint, int, int*, void>)_LoadEntry(nameof(ClearNamedFramebufferiv));

        CreateBuffers = (delegate* unmanaged<int, uint*, void>)_LoadEntry(nameof(CreateBuffers));
        DeleteBuffers = (delegate* unmanaged<int, uint*, void>)_LoadEntry(nameof(DeleteBuffers));
        NamedBufferData = (delegate* unmanaged<uint, nint, void*, uint, void>)_LoadEntry(nameof(NamedBufferData));
        NamedBufferSubData = (delegate* unmanaged<uint, nint, nint, void*, void>)_LoadEntry(nameof(NamedBufferSubData));
        BindBufferBase = (delegate* unmanaged<uint, uint, uint, void>)_LoadEntry(nameof(BindBufferBase));
        BindBufferRange = (delegate* unmanaged<uint, uint, uint, nint, nint, void>)_LoadEntry(nameof(BindBufferRange));
        CreateVertexArrays = (delegate* unmanaged<int, uint*, void>)_LoadEntry(nameof(CreateVertexArrays));
        BindVertexArray = (delegate* unmanaged<uint, void>)_LoadEntry(nameof(BindVertexArray));
        VertexArrayElementBuffer = (delegate* unmanaged<uint, uint, void>)_LoadEntry(nameof(VertexArrayElementBuffer));
        DrawArraysInstanced = (delegate* unmanaged<uint, int, int, int, void>)_LoadEntry(nameof(DrawArraysInstanced));
        DrawElementsInstancedBaseVertex = (delegate* unmanaged<uint, int, uint, void*, int, int, void>)_LoadEntry(nameof(DrawElementsInstancedBaseVertex));

        CreateShader = (delegate* unmanaged<uint, uint>)_LoadEntry(nameof(CreateShader));
        ShaderSource = (delegate* unmanaged<uint, int, byte**, int*, void>)_LoadEntry(nameof(ShaderSource));
        CompileShader = (delegate* unmanaged<uint, void>)_LoadEntry(nameof(CompileShader));
        GetShaderiv = (delegate* unmanaged<uint, uint, int*, void>)_LoadEntry(nameof(GetShaderiv));
        GetShaderInfoLog = (delegate* unmanaged<uint, int, int*, byte*, void>)_LoadEntry(nameof(GetShaderInfoLog));
        DeleteShader = (delegate* unmanaged<uint, void>)_LoadEntry(nameof(DeleteShader));
        CreateProgram = (delegate* unmanaged<uint>)_LoadEntry(nameof(CreateProgram));
        AttachShader = (delegate* unmanaged<uint, uint, void>)_LoadEntry(nameof(AttachShader));
        LinkProgram = (delegate* unmanaged<uint, void>)_LoadEntry(nameof(LinkProgram));
        GetProgramiv = (delegate* unmanaged<uint, uint, int*, void>)_LoadEntry(nameof(GetProgramiv));
        GetProgramInfoLog = (delegate* unmanaged<uint, int, int*, byte*, void>)_LoadEntry(nameof(GetProgramInfoLog));
        UseProgram = (delegate* unmanaged<uint, void>)_LoadEntry(nameof(UseProgram));
        GetUniformLocation = (delegate* unmanaged<uint, byte*, int>)_LoadEntry(nameof(GetUniformLocation));
        ProgramUniform1iv = (delegate* unmanaged<uint, int, int, int*, void>)_LoadEntry(nameof(ProgramUniform1iv));
        ProgramUniform1i = (delegate* unmanaged<uint, int, int, void>)_LoadEntry(nameof(ProgramUniform1i));
        ProgramUniform1f = (delegate* unmanaged<uint, int, float, void>)_LoadEntry(nameof(ProgramUniform1f));

        GetError = (delegate* unmanaged<uint>)_LoadEntry(nameof(GetError));
        CreateQueries = (delegate* unmanaged<uint, int, uint*, void>)_LoadEntry(nameof(CreateQueries));
        BeginQuery = (delegate* unmanaged<uint, uint, void>)_LoadEntry(nameof(BeginQuery));
        EndQuery = (delegate* unmanaged<uint, void>)_LoadEntry(nameof(EndQuery));
        GetQueryObjectuiv = (delegate* unmanaged<uint, uint, uint*, void>)_LoadEntry(nameof(GetQueryObjectuiv));
        Finish = (delegate* unmanaged<void>)_LoadEntry(nameof(Finish));
        Flush = (delegate* unmanaged<void>)_LoadEntry(nameof(Flush));
        PixelStorei = (delegate* unmanaged<uint, int, void>)_LoadEntry(nameof(PixelStorei));
        GetString = (delegate* unmanaged<uint, byte*>)_LoadEntry(nameof(GetString));
        DebugMessageCallback = (delegate* unmanaged<delegate* unmanaged<uint, uint, uint, uint, int, byte*, void*, void>, void*, void>)_LoadEntry(nameof(DebugMessageCallback));
    }

    public static string Str(uint name) => Marshal.PtrToStringUTF8((nint)GetString(name)) ?? string.Empty;

    public static int Uniform(uint program, string name)
    {
        var bytes = Encoding.UTF8.GetBytes(name + TERMINATOR);
        fixed (byte* p = bytes) return GetUniformLocation(program, p);
    }

    internal static CompileStage? CachedStage { get; set; }

    private static uint _StartShader(uint stage, string source, string? pixel = null)
    {
        var shader = CreateShader(stage);
        if (shader == INVALID_HANDLE) return shader;

        var bytes = Encoding.UTF8.GetBytes(source);
        fixed (byte* p = bytes)
        {
            var ptr = p;
            var len = bytes.Length;
            if (CachedStage?.Invoke(shader, source, p, len, pixel) != true)
                ShaderSource(shader, SOURCE_COUNT, &ptr, &len);
        }

        CompileShader(shader);
        return shader;
    }

    public static uint Compile(uint stage, string source, out string log, string? pixel = null)
    {
        log = EMPTY_LOG;
        var shader = _StartShader(stage, source, pixel);
        if (shader == INVALID_HANDLE) return shader;

        int ok;
        GetShaderiv(shader, COMPILE_STATUS, &ok);
        if (ok == 0)
        {
            int n;
            GetShaderiv(shader, INFO_LOG_LENGTH, &n);
            var buf = new byte[Math.Max(MIN_LOG_LENGTH, n)];
            fixed (byte* b = buf) GetShaderInfoLog(shader, buf.Length, null, b);
            log = Encoding.UTF8.GetString(buf).TrimEnd(TERMINATOR);
            DeleteShader(shader);
            return INVALID_HANDLE;
        }

        return shader;
    }

    public static uint Link(uint vs, uint fs, out string log, uint program = INVALID_HANDLE)
    {
        if (program == INVALID_HANDLE) program = CreateProgram();
        AttachShader(program, vs);
        AttachShader(program, fs);
        LinkProgram(program);
        int ok;
        GetProgramiv(program, LINK_STATUS, &ok);
        log = EMPTY_LOG;
        if (ok == 0)
        {
            int n;
            GetProgramiv(program, INFO_LOG_LENGTH, &n);
            var buf = new byte[Math.Max(MIN_LOG_LENGTH, n)];
            fixed (byte* b = buf) GetProgramInfoLog(program, buf.Length, null, b);
            log = Encoding.UTF8.GetString(buf).TrimEnd(TERMINATOR);
            return INVALID_HANDLE;
        }

        return program;
    }
}
