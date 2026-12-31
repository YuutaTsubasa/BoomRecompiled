using System.Runtime.InteropServices;

namespace Boom.Wiiu.Gpu;

internal static unsafe partial class Gl
{
    private const string VULKAN_PREFIX = "boom";

    private const string CLEAR_TEXTURE = "glClearTexImage";
    internal static delegate* unmanaged<uint, int, uint, uint, void*, void> ClearTexImage;

    internal static void LoadSurfaceClear() =>
        ClearTexImage = (delegate* unmanaged<uint, int, uint, uint, void*, void>)(nint)SDL.SDL3.SDL_GL_GetProcAddress(CLEAR_TEXTURE);

    internal static void LoadVulkan(nint library)
    {
        NativeLibrary.TryGetExport(library, VULKAN_PREFIX + nameof(ClearTexImage), out var clear);
        ClearTexImage = (delegate* unmanaged<uint, int, uint, uint, void*, void>)clear;
        nint Bind(string name) => NativeLibrary.GetExport(library, VULKAN_PREFIX + name);
        Viewport = (delegate* unmanaged<int, int, int, int, void>)Bind(nameof(Viewport));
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
        ClipControl = (delegate* unmanaged<uint, uint, void>)Bind(nameof(ClipControl));
        CreateTextures = (delegate* unmanaged<uint, int, uint*, void>)Bind(nameof(CreateTextures));
        DeleteTextures = (delegate* unmanaged<int, uint*, void>)Bind(nameof(DeleteTextures));
        TextureStorage2D = (delegate* unmanaged<uint, int, uint, int, int, void>)Bind(nameof(TextureStorage2D));
        TextureSubImage2D = (delegate* unmanaged<uint, int, int, int, int, int, uint, uint, void*, void>)Bind(nameof(TextureSubImage2D));
        TextureParameteri = (delegate* unmanaged<uint, uint, int, void>)Bind(nameof(TextureParameteri));
        BindTextureUnit = (delegate* unmanaged<uint, uint, void>)Bind(nameof(BindTextureUnit));
        GetTextureImage = (delegate* unmanaged<uint, int, uint, uint, int, void*, void>)Bind(nameof(GetTextureImage));
        GetTextureSubImage = (delegate* unmanaged<uint, int, int, int, int, int, int, int, uint, uint, int, void*, void>)Bind(nameof(GetTextureSubImage));
        CopyImageSubData = (delegate* unmanaged<uint, uint, int, int, int, int, uint, uint, int, int, int, int, int, int, int, void>)Bind(nameof(CopyImageSubData));
        CreateSamplers = (delegate* unmanaged<int, uint*, void>)Bind(nameof(CreateSamplers));
        SamplerParameteri = (delegate* unmanaged<uint, uint, int, void>)Bind(nameof(SamplerParameteri));
        SamplerParameterfv = (delegate* unmanaged<uint, uint, float*, void>)Bind(nameof(SamplerParameterfv));
        BindSampler = (delegate* unmanaged<uint, uint, void>)Bind(nameof(BindSampler));
        CreateFramebuffers = (delegate* unmanaged<int, uint*, void>)Bind(nameof(CreateFramebuffers));
        DeleteFramebuffers = (delegate* unmanaged<int, uint*, void>)Bind(nameof(DeleteFramebuffers));
        NamedFramebufferTexture = (delegate* unmanaged<uint, uint, uint, int, void>)Bind(nameof(NamedFramebufferTexture));
        NamedFramebufferDrawBuffers = (delegate* unmanaged<uint, int, uint*, void>)Bind(nameof(NamedFramebufferDrawBuffers));
        BindFramebuffer = (delegate* unmanaged<uint, uint, void>)Bind(nameof(BindFramebuffer));
        BlitNamedFramebuffer = (delegate* unmanaged<uint, uint, int, int, int, int, int, int, int, int, uint, uint, void>)Bind(nameof(BlitNamedFramebuffer));
        ClearNamedFramebufferfv = (delegate* unmanaged<uint, uint, int, float*, void>)Bind(nameof(ClearNamedFramebufferfv));
        CreateBuffers = (delegate* unmanaged<int, uint*, void>)Bind(nameof(CreateBuffers));
        NamedBufferData = (delegate* unmanaged<uint, nint, void*, uint, void>)Bind(nameof(NamedBufferData));
        NamedBufferSubData = (delegate* unmanaged<uint, nint, nint, void*, void>)Bind(nameof(NamedBufferSubData));
        BindBufferBase = (delegate* unmanaged<uint, uint, uint, void>)Bind(nameof(BindBufferBase));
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
        ProgramUniform1i = (delegate* unmanaged<uint, int, int, void>)Bind(nameof(ProgramUniform1i));
        ProgramUniform1f = (delegate* unmanaged<uint, int, float, void>)Bind(nameof(ProgramUniform1f));
        GetError = (delegate* unmanaged<uint>)Bind(nameof(GetError));
        CreateQueries = (delegate* unmanaged<uint, int, uint*, void>)Bind(nameof(CreateQueries));
        BeginQuery = (delegate* unmanaged<uint, uint, void>)Bind(nameof(BeginQuery));
        EndQuery = (delegate* unmanaged<uint, void>)Bind(nameof(EndQuery));
        GetQueryObjectuiv = (delegate* unmanaged<uint, uint, uint*, void>)Bind(nameof(GetQueryObjectuiv));
        GetString = (delegate* unmanaged<uint, byte*>)Bind(nameof(GetString));
    }
}
