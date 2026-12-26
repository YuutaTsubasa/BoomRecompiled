using System.Runtime.InteropServices;

namespace Boom.Wiiu.Gpu;

internal static unsafe partial class Vulkan
{
    private const string BINDING = "boomBinding";
    private const int STORAGE = -1, VERTEX = 0, PIXEL = 1, PIXEL_TEXTURE_BASE = 0;

    internal static void Resources(uint program, ShaderDecompiler.StageInfo vertex, ShaderDecompiler.StageInfo pixel)
    {
        var bind = (delegate* unmanaged<uint, int, int, int, void>)NativeLibrary.GetExport(_library, BINDING);
        _Bindings(vertex, pixel, (stage, slot, kind) => bind(program, stage, slot, kind));
        Check();
    }

    private static void _Bindings(ShaderDecompiler.StageInfo vertex, ShaderDecompiler.StageInfo pixel, Action<int, int, int> emit)
    {
        void Stage(ShaderDecompiler.StageInfo info, int stage, int bank, int registers, int textures)
        {
            Array.ForEach(info.UniformBanks, i => emit(stage, bank + i, STORAGE));
            if (info.UsesRegs) emit(stage, registers, STORAGE);
            Array.ForEach(info.Textures, t => emit(stage, textures + t.Unit, (int)t.Kind));
        }

        Stage(vertex, VERTEX, ShaderDecompiler.VS_UNIFORM_BASE, ShaderDecompiler.VS_REG_BINDING, ShaderDecompiler.VS_TEXTURE_BASE);
        Stage(pixel, PIXEL, ShaderDecompiler.PS_UNIFORM_BASE, ShaderDecompiler.PS_REG_BINDING, PIXEL_TEXTURE_BASE);
        Array.ForEach(vertex.VertexBuffers, i => emit(VERTEX, ShaderDecompiler.VERTEX_BUFFER_BASE + i, STORAGE));
    }
}
