namespace Boom.Graphics;

internal static class ShaderPrelude
{
    internal const string GLSL = """
        #ifdef VULKAN
        #define BOOM_VERTEX gl_VertexIndex
        #define BOOM_INSTANCE gl_InstanceIndex
        #define BOOM_SAMPLER(slot) layout(set = 1, binding = slot)
        #else
        #define BOOM_VERTEX gl_VertexID
        #define BOOM_INSTANCE gl_InstanceID
        #define BOOM_SAMPLER(slot) layout(binding = slot)
        #endif

        """;
}
