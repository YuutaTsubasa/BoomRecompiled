namespace Boom;

// Match patches around their midpoint, so both inputs contribute equally.
// Compute shaders only use image units, leaving game texture bindings alone.
internal static class MotionShaders
{
    private const string INPUTS = """
        #version 450 core
        layout(local_size_x=8,local_size_y=8) in;
        layout(rgba8,binding=0) readonly uniform image2D a;
        layout(rgba8,binding=1) readonly uniform image2D b;
        vec3 prev(ivec2 p) { return imageLoad(a,clamp(p,ivec2(0),imageSize(a)-1)).rgb; }
        vec3 curr(ivec2 p) { return imageLoad(b,clamp(p,ivec2(0),imageSize(b)-1)).rgb; }
        float diff(vec3 x, vec3 y) { return dot(abs(x-y),vec3(.25,.5,.25)); }

        """;

    internal const string MATCH = INPUTS + """
        layout(rgba16f,binding=2) writeonly uniform image2D motion;
        float cost(ivec2 p, ivec2 v) {
            float error=0.;
            ivec2 u=v/2;
            for(int j=-3;j<=3;j+=3) for(int i=-3;i<=3;i+=3) {
                ivec2 q=p+ivec2(i,j);
                error+=diff(prev(q-u),curr(q+v-u));
            }
            return error/9. + .00045*length(vec2(v));
        }
        void main() {
            ivec2 block=ivec2(gl_GlobalInvocationID.xy);
            if(any(greaterThanEqual(block,imageSize(motion)))) return;
            // One extra column contains a scene change estimate.
            if(block.x==imageSize(motion).x-1) {
                if(block.y!=0) return;
                float total=0.;
                for(int i=0;i<16;i++) for(int j=0;j<9;j++) {
                    ivec2 q=(ivec2(i,j)*2+1)*imageSize(a)/ivec2(32,18);
                    total+=diff(prev(q),curr(q));
                }
                imageStore(motion,block,vec4(total/144.));
                return;
            }
            ivec2 p=block*8+4, best=ivec2(0);
            float error=cost(p,best), still=error;
            if(error>.006) {
                for(int step=16;step>0;step/=2) {
                    ivec2 origin=best;
                    for(int j=-1;j<=1;j++) for(int i=-1;i<=1;i++) {
                        if(i==0 && j==0) continue;
                        ivec2 v=origin+ivec2(i,j)*step;
                        float e=cost(p,v);
                        if(e<error) { best=v; error=e; }
                    }
                }
            }
            imageStore(motion,block,vec4(best,error,still));
        }
        """;

    internal const string WARP = INPUTS + """
        layout(rgba16f,binding=2) readonly uniform image2D motion;
        layout(rgba8,binding=3) writeonly uniform image2D result;
        layout(location=0) uniform float phase;
        void main() {
            ivec2 p=ivec2(gl_GlobalInvocationID.xy);
            if(any(greaterThanEqual(p,imageSize(a)))) return;
            vec3 x=prev(p), y=curr(p);
            vec3 color=y;
            ivec2 extent=imageSize(motion)-ivec2(2,1);
            float cut=imageLoad(motion,ivec2(extent.x+1,0)).r;
            if(cut<.25 && diff(x,y)>.004) {
                vec2 pos=(vec2(p)-3.5)/8.;
                ivec2 cell=ivec2(floor(pos));
                vec2 f=fract(pos);
                vec2 v=vec2(0.);
                float weight=0.;
                for(int j=0;j<=1;j++) for(int i=0;i<=1;i++) {
                    vec4 m=imageLoad(motion,clamp(cell+ivec2(i,j),ivec2(0),extent));
                    vec2 w=1.-abs(f-vec2(i,j));
                    float s=w.x*w.y/(.015+m.z);
                    v+=m.xy*s;
                    weight+=s;
                }
                v/=weight;
                ivec2 shift=ivec2(round(v*phase));
                vec3 left=prev(p-shift), right=curr(p+ivec2(round(v))-shift);
                // Reject unreliable vectors at occlusions and moving HUD edges.
                if(diff(left,right)<min(.16,diff(x,y)+.02))
                    color=mix(left,right,phase);
                else color=phase<.5 ? x : y;
            }
            imageStore(result,p,vec4(color,1.));
        }
        """;
}
