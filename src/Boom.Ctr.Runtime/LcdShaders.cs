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

        const int crystalHint=7,fireHint=8,fireOpen=10,artStyle=11;
        const int pauseArt=12,pauseMenu=13,moveGuide=14;
        const float barTop=64.,barLeft=132.,barInset=7.,barSlope=.123;
        const float portraitRadius=60.,portraitY=76.,accentWidth=8.;
        const float dividerOffset=57.,toggleOffset=29.;
        const vec2 fireFace=vec2(40.,104.),crystalFace=vec2(52.,63.);
        const float fireZoom=.74,crystalZoom=.92;

        vec3 hintSample(vec2 p){
            return textureLod(lcd,p/vec2(320.,240.),0.).rgb;
        }

        bool hintOutline(vec2 pos,float stepX){
            const float edge=.23;
            for(float x=pos.x+stepX; x>sx && x<sx+sw; x+=stepX){
                vec3 c=hintSample(vec2(x,pos.y));
                if(max(max(c.r,c.g),c.b)<edge) return true;
            }
            return false;
        }

        vec3 hintArt(vec2 p){
            vec2 pos=vec2(sx,sy)+vec2(sw,sh)*p;
            vec3 c=hintSample(pos);
            vec3 background=hintSample(vec2(sx-5.,pos.y));
            bool paper=c.r>c.g+.10 && c.g>c.b+.045 && c.g<c.b+.17 && c.r<.83;
            if(length(c-background)<.22 && !hintOutline(pos,-1.)) discard;
            if(paper && !hintOutline(pos,1.)) discard;
            return c;
        }

        const vec2 fireBody=vec2(180.,73.),crystalBody=vec2(205.,63.);
        const float fireHalfWidth=110.,firePortraitEdge=108.;
        const float crystalHandEdge=134.,threeLineHeight=200.,thirdLineEnd=124.,fifthLineEnd=162.;

        const float fireLineHeight=19.,fireFirstLine=78.,fireLineCenter=88.,fireTextPadding=7.,sampleStride=2.,rowStride=4.;

        bool fireTextMargin(vec2 pos){
            float row=fireLineCenter+max(0.,floor((pos.y-fireFirstLine)/fireLineHeight))*fireLineHeight;
            float mirror=2.*fireBody.x-pos.x-fireTextPadding;
            for(float x=fireBody.x+fireHalfWidth-sampleStride;x>=mirror;x-=sampleStride){
                for(float y=row-rowStride;y<=row+rowStride;y+=rowStride){
                    if(hintSample(vec2(x,y)).g>.5) return false;
                }
            }
            return true;
        }

        vec3 hintInstruction(vec2 pos,bool fire,vec3 paper){
            vec3 c=hintSample(pos);
            if(fire){
                float ink=max(max(c.r,c.g),c.b);
                if(pos.x<firePortraitEdge && ink>.12 && fireTextMargin(pos)) return paper;
                return mix(paper,c,smoothstep(.12,.32,ink));
            }
            bool blue=c.b>.46 && c.b>c.r+.12;
            bool shine=c.b>.9 && c.b>=max(c.r,c.g);
            if(blue || shine) return c;
            if(pos.x<crystalHandEdge && pos.y>=(height>threeLineHeight ? fifthLineEnd : thirdLineEnd)) return paper;
            return mix(paper,vec3(1.,.98,.93),1.-smoothstep(.08,.54,c.r));
        }

        vec3 hintStrip(vec2 p){
            bool fire=style==fireHint || style==fireOpen;
            vec3 accent=fire ? vec3(1.,.535,.373) : vec3(.46,.88,.81);
            vec3 paper=vec3(.063,.09,.09);
            float center=(barTop+height)*.5;
            float right=width-barInset;
            float x=p.x+(p.y-center)*barSlope;
            if(p.y<barTop || x<barLeft || x>=right){
                vec2 face=p-vec2(portraitRadius,portraitY);
                float d=length(face);
                if(d>portraitRadius) discard;
                if(d>portraitRadius-4.) return paper;
                if(d>portraitRadius-7.) return accent;
                return hintSample(fire ? fireFace+face*fireZoom : crystalFace+face*crystalZoom);
            }

            if(x<barLeft+accentWidth) return accent;
            if(abs(p.y-center)<29. && abs(x-(right-dividerOffset))<1.) return vec3(.32,.36,.36);
            vec2 sign=abs(p-vec2(right-toggleOffset,center));
            if((sign.x<11. && sign.y<2.) || (style<=fireHint && sign.x<2. && sign.y<11.)) return vec3(1.);

            vec2 title=(p-vec2(207.,center))/min(1.4,104./sw);
            if(abs(title.x)<sw*.5 && abs(title.y)<sh*.5){
                vec3 c=hintSample(vec2(sx,sy)+vec2(sw,sh)*.5+title);
                return mix(paper,accent,smoothstep(.41,.77,c.r-c.b));
            }

            const float scale=1.32,shortHeight=168.,halfBody=22.;
            float halfText=halfBody+(height-shortHeight)*.5/scale;
            vec2 body=(p-vec2(411.,center))/scale;
            if(abs(body.x)>(fire ? fireHalfWidth : 103.) || abs(body.y)>halfText) return paper;
            vec2 origin=(fire ? fireBody : crystalBody)+vec2(0.,halfText);
            return hintInstruction(body+origin,fire,paper);
        }

        void main(){
            vec2 size=vec2(width,height);
            if(style==artStyle){
                color=vec4(hintArt(uv),1.);
                return;
            }
            if(style>=crystalHint && style<artStyle){
                color=vec4(hintStrip(uv*size),1.);
                return;
            }
            vec2 span=vec2(sw,sh);
            vec2 pixel=uv*span;
            const vec3 ink=vec3(.018,.032,.090);
            if(style==pauseArt){
                float artWidth=max(height*sw/sh,width*.84);
                vec2 pos=(uv-vec2(.303,.5))*size/vec2(artWidth,artWidth*sh/sw)+.5;
                vec3 art=texture(lcd,pos).rgb;
                float shade=smoothstep(.36,.70,uv.x+.05*(uv.y-.5));
                float falloff=smoothstep(.30,.76,length((uv-vec2(.30,.48))*vec2(1.3,1.)));
                color=vec4(mix(art*(1.-.55*falloff),ink,shade),1.);
                return;
            }
            if(style==moveGuide){
                float guideWidth=min(width*.54,height*sw/sh);
                vec2 pos=(uv-vec2(.27,.5))*size/vec2(guideWidth,guideWidth*sh/sw)+.5;
                vec2 backdrop=vec2(uv.x,.56+abs(uv.y-.5)*.86);
                vec3 metal=texture(lcd,backdrop).rgb;
                vec3 base=mix(ink,metal,.72*(1.-smoothstep(.35,.86,uv.x)));
                vec2 fade=smoothstep(vec2(0.),vec2(.018,.035),1.-pos);
                float visible=fade.x*fade.y*smoothstep(0.,.025,pos.y);
                color=vec4(mix(base,texture(lcd,clamp(pos,0.,1.)).rgb,visible),1.);
                return;
            }
            // Narrow bilinear transitions on enlarged native LCD layers only.
            // Leave the blur, subtitle threshold and high-res 3D snapshot alone.
            if(rotated==0 && (style==0 || style==2 || style==3 || style==6 || style==pauseMenu)){
                vec2 f=fract(pixel-.5);
                vec2 strength=clamp(1.-fwidth(pixel),0.,1.);
                pixel+=(smoothstep(vec2(0.),vec2(1.),f)-f)*strength;
            }
            vec2 tc=(vec2(sx,sy)+clamp(pixel,vec2(.5),span-.5))/textureSize(lcd,0);
            if(rotated==1) tc=1.-uv.yx;
            #ifdef VULKAN
            // Keep both interpolation stages in float until the final UNORM store.
            vec3 rgb=filteredBytes(tc)/255.;
            #else
            vec3 rgb=texture(lcd,tc).rgb;
            #endif
            if(style==pauseMenu){
                vec2 d=abs((uv-.5)*size)-size*.5+16.;
                if(length(max(d,0.))>16.) discard;
            }else if(style==1){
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
