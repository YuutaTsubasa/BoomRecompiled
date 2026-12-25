namespace Boom.Ctr;

internal static class LcdShaders
{
    internal const string VERTEX = """
        #version 450
        #ifdef VULKAN
        #define VERTEX_ID gl_VertexIndex
        #else
        #define VERTEX_ID gl_VertexID
        #endif
        layout(location=0) out vec2 uv;
        void main(){
            vec2 p=vec2((VERTEX_ID<<1)&2,VERTEX_ID&2);
            gl_Position=vec4(p*2.-1.,0.,1.);
            uv=vec2(p.x,1.-p.y);
        }
        """;
    internal const string FRAGMENT = """
        #version 450
        layout(binding=0) uniform sampler2D lcd;
        #ifdef VULKAN
        layout(push_constant) uniform Layer {
            float sx, sy, sw, sh;
            int style;
            float width, height;
            int rotated;
        };
        #else
        layout(location=0) uniform float sx;
        layout(location=1) uniform float sy;
        layout(location=2) uniform float sw;
        layout(location=3) uniform float sh;
        layout(location=4) uniform int style;
        layout(location=5) uniform float width;
        layout(location=6) uniform float height;
        layout(location=7) uniform int rotated;
        #endif
        layout(location=0) in vec2 uv;
        layout(location=0) out vec4 color;

        vec3 texelBytes(ivec2 p){
            ivec2 last=textureSize(lcd,0)-1;
            return round(texelFetch(lcd,clamp(p,ivec2(0),last),0).rgb*255.);
        }

        vec3 filteredBytes(vec2 tc){
            vec2 pos=tc*textureSize(lcd,0)-.5;
            ivec2 p=ivec2(floor(pos));
            vec2 weight=round(fract(pos)*256.)/256.;
            vec3 a=mix(texelBytes(p),texelBytes(p+ivec2(1,0)),weight.x);
            vec3 b=mix(texelBytes(p+ivec2(0,1)),texelBytes(p+ivec2(1,1)),weight.x);
            return mix(a,b,weight.y);
        }

        bool subtitleInk(vec2 tc,vec3 filtered,bool greenOnly){
            float value=greenOnly ? filtered.g : max(max(filtered.r,filtered.g),filtered.b);
            if(abs(value-.1)>.01) return value>=.1;
            // A one-level filtering difference must not toggle the entire pixel.
            vec3 c=filteredBytes(tc);
            return (greenOnly ? c.g : max(max(c.r,c.g),c.b))>=25.5;
        }

        void main(){
            vec2 size=vec2(width,height);
            vec2 span=vec2(sw,sh);
            vec2 tc=(vec2(sx,sy)+clamp(uv*span,vec2(.5),span-.5))/textureSize(lcd,0);
            if(rotated==1) tc=1.-uv.yx;
            #ifdef VULKAN
            // Keep both interpolation stages in float until the final UNORM store.
            vec3 rgb=filteredBytes(tc)/255.;
            #else
            vec3 rgb=texture(lcd,tc).rgb;
            #endif
            if(style==1){
                vec3 blur=vec3(0);
                for(int y=-2;y<=2;y++)
                for(int x=-2;x<=2;x++) blur+=texture(lcd,tc+vec2(x,y)*.023).rgb;
                rgb=mix(vec3(.025,.068,.135),blur/25.,.23)*(1.-.86*dot(uv-.5,uv-.5));
            }else if(style==2 || style==3 || style==6){
                float radius=style==3 ? min(width,height)*.50 :
                    style==6 ? min(23.,height*.25) : min(16.,height*.15);
                vec2 d=abs((uv-.5)*size)-size*.5+radius;
                float edge=length(max(d,0.))+min(max(d.x,d.y),0.)-radius;
                if(edge>0.) discard;
                if(style!=6 && edge> -2.) rgb=mix(rgb,vec3(.32,.78,.98),.82);
            }else if(style==4){
                vec2 px=1./textureSize(lcd,0);
                if(!subtitleInk(tc,rgb,false)){
                    bool border=false;
                    for(int y=-1;y<=1;y++)
                    for(int x=-1;x<=1;x++){
                        vec2 at=tc+px*vec2(x,y);
                        if(subtitleInk(at,textureLod(lcd,at,0.).rgb,true)) border=true;
                    }
                    if(!border) discard;
                }
            }
            if(style==5){
                float d=length(uv-.5);
                if(d>.5 || (d>.1 && d<.29)) discard;
                rgb=d>.43 || (d>.1 && d<.35) ? vec3(.04,.10,.18) : vec3(1.,.93,.45);
            }
            color=vec4(rgb,1.);
        }
        """;
}
