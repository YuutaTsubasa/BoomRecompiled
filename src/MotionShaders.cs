namespace Boom;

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
                for(int step=8;step>0;step/=2) {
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
        vec3 sampleFrame(vec2 p,bool current) {
            ivec2 q=ivec2(floor(p));
            vec2 f=fract(p);
            ivec2 r=q+ivec2(1,0), s=q+ivec2(0,1);
            vec3 x=current ? mix(curr(q),curr(r),f.x) : mix(prev(q),prev(r),f.x);
            vec3 y=current ? mix(curr(s),curr(q+1),f.x) : mix(prev(s),prev(q+1),f.x);
            return mix(x,y,f.y);
        }
        void main() {
            ivec2 p=ivec2(gl_GlobalInvocationID.xy);
            if(any(greaterThanEqual(p,imageSize(a)))) return;
            vec3 x=prev(p), y=curr(p);
            vec3 color=y;
            ivec2 extent=imageSize(motion)-ivec2(2,1);
            float cut=imageLoad(motion,ivec2(extent.x+1,0)).r;
            if(cut<.25 && diff(x,y)>.004) {
                vec2 pos=(vec2(p)-3.5)/8.;
                // Quadratic B-spline weights keep both motion and its variance
                // continuous across block boundaries, including block centers.
                ivec2 cell=ivec2(floor(pos+.5));
                vec2 f=pos-vec2(cell);
                vec2 w[3]=vec2[3](.5*(.5-f)*(.5-f),.75-f*f,.5*(.5+f)*(.5+f));
                vec2 v=vec2(0.);
                float square=0., error=0.;
                for(int j=0;j<3;j++) for(int i=0;i<3;i++) {
                    ivec2 q=clamp(cell+ivec2(i,j)-1,ivec2(0),extent);
                    vec3 m=imageLoad(motion,q).rgb;
                    float weight=w[i].x*w[j].y;
                    v+=weight*m.xy;
                    square+=weight*dot(m.xy,m.xy);
                    error+=weight*m.z;
                }
                float trust=(1.-smoothstep(1.,13.,square-dot(v,v)))*(1.-smoothstep(.035,.11,error));
                color=phase<.5 ? x : y;
                if(trust>0.) {
                    vec3 left=sampleFrame(vec2(p)-phase*v,false);
                    vec3 right=sampleFrame(vec2(p)+(1.-phase)*v,true);
                    trust*=1.-smoothstep(.05,.16,diff(left,right));
                    color=mix(color,mix(left,right,phase),trust);
                }
            }
            imageStore(result,p,vec4(color,1.));
        }
        """;
}
