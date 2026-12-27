using System.Runtime.InteropServices;

namespace Boom.Wiiu.Gpu;

internal static unsafe partial class Gl
{
    private const string VULKAN_PREFIX = "boom";

    internal static void LoadVulkan(nint library)
    {
        const string cubeSupport = "boomSupportsCubeMips";
        CubeMipmaps = NativeLibrary.TryGetExport(library, cubeSupport, out var support) && ((delegate* unmanaged<int>)support)() != 0;
        nint Bind(string name) => NativeLibrary.GetExport(library, VULKAN_PREFIX + name);
        ViewportIndexedf = (delegate* unmanaged<int, float, float, float, float, void>)Bind(nameof(ViewportIndexedf));
        DepthRange = (delegate* unmanaged<double, double, void>)Bind(nameof(DepthRange));
        Scissor = (delegate* unmanaged<int, int, int, int, void>)Bind(nameof(Scissor));
        Enable = (delegate* unmanaged<uint, void>)Bind(nameof(Enable));
        Disable = (delegate* unmanaged<uint, void>)Bind(nameof(Disable));
        Enablei = (delegate* unmanaged<uint, uint, void>)Bind(nameof(Enablei));
        Disablei = (delegate* unmanaged<uint, uint, void>)Bind(nameof(Disablei));
        BlendFuncSeparatei = (delegate* unmanaged<uint, uint, uint, uint, uint, void>)Bind(nameof(BlendFuncSeparatei));
        BlendEquationSeparatei = (delegate* unmanaged<uint, uint, uint, void>)Bind(nameof(BlendEquationSeparatei));
        BlendColor = (delegate* unmanaged<float, float, float, float, void>)Bind(nameof(BlendColor));
        ColorMaski = (delegate* unmanaged<uint, byte, byte, byte, byte, void>)Bind(nameof(ColorMaski));
        DepthFunc = (delegate* unmanaged<uint, void>)Bind(nameof(DepthFunc));
        DepthMask = (delegate* unmanaged<byte, void>)Bind(nameof(DepthMask));
        StencilFuncSeparate = (delegate* unmanaged<uint, uint, int, uint, void>)Bind(nameof(StencilFuncSeparate));
        StencilOpSeparate = (delegate* unmanaged<uint, uint, uint, uint, void>)Bind(nameof(StencilOpSeparate));
        StencilMaskSeparate = (delegate* unmanaged<uint, uint, void>)Bind(nameof(StencilMaskSeparate));
        CullFace = (delegate* unmanaged<uint, void>)Bind(nameof(CullFace));
        FrontFace = (delegate* unmanaged<uint, void>)Bind(nameof(FrontFace));
        PolygonOffset = (delegate* unmanaged<float, float, void>)Bind(nameof(PolygonOffset));
        ClipControl = (delegate* unmanaged<uint, uint, void>)Bind(nameof(ClipControl));
        PrimitiveRestartIndex = (delegate* unmanaged<uint, void>)Bind(nameof(PrimitiveRestartIndex));
        CreateTextures = (delegate* unmanaged<uint, int, uint*, void>)Bind(nameof(CreateTextures));
        TextureStorage2D = (delegate* unmanaged<uint, int, uint, int, int, void>)Bind(nameof(TextureStorage2D));
        TextureStorage3D = (delegate* unmanaged<uint, int, uint, int, int, int, void>)Bind(nameof(TextureStorage3D));
        TextureSubImage2D = (delegate* unmanaged<uint, int, int, int, int, int, uint, uint, void*, void>)Bind(nameof(TextureSubImage2D));
        TextureSubImage3D = (delegate* unmanaged<uint, int, int, int, int, int, int, int, uint, uint, void*, void>)Bind(nameof(TextureSubImage3D));
        CompressedTextureSubImage2D = (delegate* unmanaged<uint, int, int, int, int, int, uint, int, void*, void>)Bind(nameof(CompressedTextureSubImage2D));
        CompressedTextureSubImage3D = (delegate* unmanaged<uint, int, int, int, int, int, int, int, uint, int, void*, void>)Bind(nameof(CompressedTextureSubImage3D));
        TextureParameteri = (delegate* unmanaged<uint, uint, int, void>)Bind(nameof(TextureParameteri));
        TextureParameteriv = (delegate* unmanaged<uint, uint, int*, void>)Bind(nameof(TextureParameteriv));
        BindTextureUnit = (delegate* unmanaged<uint, uint, void>)Bind(nameof(BindTextureUnit));
        GetTextureImage = (delegate* unmanaged<uint, int, uint, uint, int, void*, void>)Bind(nameof(GetTextureImage));
        GetTextureSubImage = (delegate* unmanaged<uint, int, int, int, int, int, int, int, uint, uint, int, void*, void>)Bind(nameof(GetTextureSubImage));
        GetCompressedTextureSubImage = (delegate* unmanaged<uint, int, int, int, int, int, int, int, int, void*, void>)Bind(nameof(GetCompressedTextureSubImage));
        CopyImageSubData = (delegate* unmanaged<uint, uint, int, int, int, int, uint, uint, int, int, int, int, int, int, int, void>)Bind(nameof(CopyImageSubData));
        CreateSamplers = (delegate* unmanaged<int, uint*, void>)Bind(nameof(CreateSamplers));
        SamplerParameteri = (delegate* unmanaged<uint, uint, int, void>)Bind(nameof(SamplerParameteri));
        SamplerParameterf = (delegate* unmanaged<uint, uint, float, void>)Bind(nameof(SamplerParameterf));
        BindSampler = (delegate* unmanaged<uint, uint, void>)Bind(nameof(BindSampler));
        CreateFramebuffers = (delegate* unmanaged<int, uint*, void>)Bind(nameof(CreateFramebuffers));
        NamedFramebufferTexture = (delegate* unmanaged<uint, uint, uint, int, void>)Bind(nameof(NamedFramebufferTexture));
        NamedFramebufferTextureLayer = (delegate* unmanaged<uint, uint, uint, int, int, void>)Bind(nameof(NamedFramebufferTextureLayer));
        NamedFramebufferDrawBuffers = (delegate* unmanaged<uint, int, uint*, void>)Bind(nameof(NamedFramebufferDrawBuffers));
        CheckNamedFramebufferStatus = (delegate* unmanaged<uint, uint, uint>)Bind(nameof(CheckNamedFramebufferStatus));
        BindFramebuffer = (delegate* unmanaged<uint, uint, void>)Bind(nameof(BindFramebuffer));
        BlitNamedFramebuffer = (delegate* unmanaged<uint, uint, int, int, int, int, int, int, int, int, uint, uint, void>)Bind(nameof(BlitNamedFramebuffer));
        ClearNamedFramebufferfv = (delegate* unmanaged<uint, uint, int, float*, void>)Bind(nameof(ClearNamedFramebufferfv));
        ClearNamedFramebufferfi = (delegate* unmanaged<uint, uint, int, float, int, void>)Bind(nameof(ClearNamedFramebufferfi));
        ClearNamedFramebufferiv = (delegate* unmanaged<uint, uint, int, int*, void>)Bind(nameof(ClearNamedFramebufferiv));
        CreateBuffers = (delegate* unmanaged<int, uint*, void>)Bind(nameof(CreateBuffers));
        NamedBufferData = (delegate* unmanaged<uint, nint, void*, uint, void>)Bind(nameof(NamedBufferData));
        NamedBufferSubData = (delegate* unmanaged<uint, nint, nint, void*, void>)Bind(nameof(NamedBufferSubData));
        BindBufferBase = (delegate* unmanaged<uint, uint, uint, void>)Bind(nameof(BindBufferBase));
        BindBufferRange = (delegate* unmanaged<uint, uint, uint, nint, nint, void>)Bind(nameof(BindBufferRange));
        CreateVertexArrays = (delegate* unmanaged<int, uint*, void>)Bind(nameof(CreateVertexArrays));
        BindVertexArray = (delegate* unmanaged<uint, void>)Bind(nameof(BindVertexArray));
        VertexArrayElementBuffer = (delegate* unmanaged<uint, uint, void>)Bind(nameof(VertexArrayElementBuffer));
        DrawArraysInstanced = (delegate* unmanaged<uint, int, int, int, void>)Bind(nameof(DrawArraysInstanced));
        DrawElementsInstancedBaseVertex = (delegate* unmanaged<uint, int, uint, void*, int, int, void>)Bind(nameof(DrawElementsInstancedBaseVertex));
        CreateShader = (delegate* unmanaged<uint, uint>)Bind(nameof(CreateShader));
        ShaderSource = (delegate* unmanaged<uint, int, byte**, int*, void>)Bind(nameof(ShaderSource));
        CompileShader = (delegate* unmanaged<uint, void>)Bind(nameof(CompileShader));
        GetShaderiv = (delegate* unmanaged<uint, uint, int*, void>)Bind(nameof(GetShaderiv));
        GetShaderInfoLog = (delegate* unmanaged<uint, int, int*, byte*, void>)Bind(nameof(GetShaderInfoLog));
        DeleteShader = (delegate* unmanaged<uint, void>)Bind(nameof(DeleteShader));
        CreateProgram = (delegate* unmanaged<uint>)Bind(nameof(CreateProgram));
        AttachShader = (delegate* unmanaged<uint, uint, void>)Bind(nameof(AttachShader));
        LinkProgram = (delegate* unmanaged<uint, void>)Bind(nameof(LinkProgram));
        GetProgramiv = (delegate* unmanaged<uint, uint, int*, void>)Bind(nameof(GetProgramiv));
        GetProgramInfoLog = (delegate* unmanaged<uint, int, int*, byte*, void>)Bind(nameof(GetProgramInfoLog));
        UseProgram = (delegate* unmanaged<uint, void>)Bind(nameof(UseProgram));
        GetUniformLocation = (delegate* unmanaged<uint, byte*, int>)Bind(nameof(GetUniformLocation));
        ProgramUniform1iv = (delegate* unmanaged<uint, int, int, int*, void>)Bind(nameof(ProgramUniform1iv));
        ProgramUniform1i = (delegate* unmanaged<uint, int, int, void>)Bind(nameof(ProgramUniform1i));
        ProgramUniform1f = (delegate* unmanaged<uint, int, float, void>)Bind(nameof(ProgramUniform1f));
        PixelStorei = (delegate* unmanaged<uint, int, void>)Bind(nameof(PixelStorei));
        GetString = (delegate* unmanaged<uint, byte*>)Bind(nameof(GetString));
    }
}
