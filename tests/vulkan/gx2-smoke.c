// Exercise the live GX2 ABI without a game executable or a display server.
#define GX2 1
#include "../../src/Boom.Vulkan/runtime.c"

static U stage(U type,const char *text)
{
    U id = boomCreateShader(type);
    int n = (int)strlen(text);
    boomShaderSource(id,1,&text,&n);
    boomCompileShader(id);
    return id;
}

static void check(void)
{
    VkInstance vk;
    boomInstance(0,NULL,&vk);
    READY();
    boomDevice(VK_NULL_HANDLE);
    READY();
    boomResize(4,4);
    boomResize(2,2);
    U color = 0, second = 0, depth = 0, target = 0, tex = 0;
    boomCreateTextures(0x0DE1,1,&color);
    boomTextureStorage2D(color,1,0x8058,2,2);
    boomCreateTextures(0x8C1A,1,&second);
    boomTextureStorage3D(second,1,0x8058,2,2,2);
    boomCreateTextures(0x0DE1,1,&depth);
    boomTextureStorage2D(depth,1,0x88F0,2,2);
    boomCreateFramebuffers(1,&target);
    boomNamedFramebufferTexture(target,0x8CE0,color,0);
    boomNamedFramebufferTextureLayer(target,0x8CE1,second,0,1);
    boomNamedFramebufferTexture(target,0x821A,depth,0);
    boomBindFramebuffer(0x8CA9,target);
    boomClearNamedFramebufferfi(target,0x84F9,0,1,39);
    U read[4] = {0};
    boomGetTextureImage(depth,0,0x84F9,0x84FA,sizeof read,read);
    for (U i = 0; i < 4; ++i) REQUIRE(read[i] == 0xffffff27);
    boomCreateTextures(0x0DE1,1,&tex);
    boomTextureStorage2D(tex,1,0x83F1,4,4);
    U red[2] = {0xf800,0};
    boomCompressedTextureSubImage2D(tex,0,0,0,4,4,0x83F1,sizeof red,red);
    boomGetCompressedTextureSubImage(tex,0,0,0,0,4,4,1,sizeof read,read);
    REQUIRE(!memcmp(red,read,sizeof red));
    boomBindTextureUnit(3,tex);
    int swizzle[] = {0x1905,0x1904,0x1903,0x1906};
    boomTextureParameteriv(tex,0x8E46,swizzle);

    U vertex = stage(0x8B31,"#version 450\n"
        "layout(std430,set=0,binding=40) readonly buffer V { vec2 pt[]; };"
        "layout(std430,set=2,binding=0) readonly buffer Fetch { int stride[16]; int base[16]; };"
        "void main(){gl_Position=vec4(pt[gl_VertexIndex*stride[0]+base[0]],0.25,1.0);}");
    U fragment = stage(0x8B30,"#version 450\n"
        "layout(set=1,binding=3) uniform sampler2D tex;"
        "layout(set=2,binding=1) uniform Alpha { int func; float ref; };"
        "layout(location=0) out vec4 c; layout(location=1) out vec4 d;"
        "void main(){c=texture(tex,vec2(.5));d=vec4(float(func),ref,0,1);}");
    U p = boomCreateProgram();
    boomAttachShader(p,vertex);
    boomAttachShader(p,fragment);
    boomLinkProgram(p);
    boomBinding(p,0,40,-1);
    boomBinding(p,1,3,0);
    boomUseProgram(p);
    int stride[16] = {1};
    boomProgramUniform1iv(p,boomGetUniformLocation(p,"vbStride"),16,stride);
    boomProgramUniform1i(p,boomGetUniformLocation(p,"alphaFunc"),1);
    boomProgramUniform1f(p,boomGetUniformLocation(p,"alphaRef"),1);
    float verts[] = {0,0,-1,-1,3,-1,-1,3};
    U order[] = {0xffff,7,8,9};
    U buf[2] = {0};
    boomCreateBuffers(2,buf);
    boomNamedBufferData(buf[0],sizeof verts,verts,0);
    boomBindBufferRange(0x90D2,40,buf[0],8,sizeof verts-8);
    boomNamedBufferData(buf[1],sizeof order,order,0);
    boomVertexArrayElementBuffer(1,buf[1]);
    boomViewportIndexedf(0,0,0,2,2);
    boomDepthRange(0,1);
    boomEnable(0x0B71);
    boomDepthFunc(0x201);
    boomDepthMask(1);
    boomEnable(0x8F9D);
    boomPrimitiveRestartIndex(0xffff);
    boomColorMaski(0,1,1,1,1);
    boomColorMaski(1,1,1,0,1);
    float black[4] = {0};
    boomClearNamedFramebufferfv(target,0x1800,1,black);
    boomDrawElementsInstancedBaseVertex(5,4,0x1405,NULL,2,-7);
    boomGetTextureSubImage(second,0,0,0,1,2,2,1,0x1908,0x1401,sizeof read,read);
    for (U i = 0; i < 4; ++i) REQUIRE(read[i] == 0xff00ffff);
    boomBlitNamedFramebuffer(target,0,0,0,2,2,0,2,2,0,0x4000,0x2600);
    boomGetTextureImage(0,0,0x80E1,0x1401,sizeof read,read);
    for (U i = 0; i < 4; ++i) REQUIRE(read[i] == 0xff0000ff);
    boomPresent();

    // Clearing one Z slice must preserve the adjacent slice of a 3D image.
    U volume = 0, layer = 0;
    boomCreateTextures(0x806F,1,&volume);
    boomTextureStorage3D(volume,1,0x8058,2,2,2);
    boomCreateFramebuffers(1,&layer);
    float green[] = {0,1,0,1};
    boomNamedFramebufferTextureLayer(layer,0x8CE0,volume,0,1);
    boomClearNamedFramebufferfv(layer,0x1800,0,green);
    boomNamedFramebufferTextureLayer(layer,0x8CE0,volume,0,0);
    boomClearNamedFramebufferfv(layer,0x1800,0,black);
    boomGetTextureSubImage(volume,0,0,0,0,2,2,1,0x1908,0x1401,sizeof read,read);
    for (U i = 0; i < 4; ++i) REQUIRE(read[i] == 0);
    boomGetTextureSubImage(volume,0,0,0,1,2,2,1,0x1908,0x1401,sizeof read,read);
    for (U i = 0; i < 4; ++i) REQUIRE(read[i] == 0xff00ff00);
}

int main(void)
{
    check();
    boomClose();
    if (boomError()) { fprintf(stderr,"%s\n",boomError()); return 1; }
    puts("GX2 Vulkan BC1, swizzle, depth/stencil, indexed instancing, MRT, slice and blit passed");
    return 0;
}
