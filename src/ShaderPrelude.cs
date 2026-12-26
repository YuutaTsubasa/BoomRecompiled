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

    internal const string SURFACE_FILTER = """
        vec4 sampleSurface(sampler2D image, vec2 uv) {
            vec2 dx=dFdx(uv), dy=dFdy(uv);
            vec2 size=vec2(textureSize(image,0));
            vec2 a=dx*size, b=dy*size;
            float span=max(dot(a,a),dot(b,b));
            if(span<=1.21) return textureGrad(image,uv,dx,dy);
            // Limit the radius at UV discontinuities and leave 1:1 copies alone.
            float scale=smoothstep(1.21,4.,span)*min(1.,8.*inversesqrt(span));
            vec2 x=(.375*dx+.125*dy)*scale;
            vec2 y=(.125*dx-.375*dy)*scale;
            return .25*(textureGrad(image,uv-x,dx,dy)+textureGrad(image,uv+x,dx,dy)
                       +textureGrad(image,uv-y,dx,dy)+textureGrad(image,uv+y,dx,dy));
        }

        """;
}
