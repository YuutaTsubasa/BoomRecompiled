// Exercise the runtime backend offscreen without a window, ROM or game shaders.
#include "../../src/Boom.Vulkan/runtime.c"
#include "depth-copy.h"
#include "interpolation.h"

static U stage(U type,const char *text)
{
    U id = boomCreateShader(type);
    int n = (int)strlen(text);
    boomShaderSource(id,1,&text,&n);
    boomCompileShader(id);
    return id;
}

static void checkSurfaceClear(U color, U depth)
{
    const U tint = 0x7f01ee39u;
    const U nearPixel = 0x000000c5u, farPixel = 0xffffff1au;
    U pixels[4] = {0};
    boomClearTexImage(color,0,0x1908,0x1401,&tint);
    boomClearTexImage(depth,0,0x84F9,0x84FA,&nearPixel);
    boomGetTextureImage(color,0,0x1908,0x1401,sizeof pixels,pixels);
    for (U i=0; i<4; ++i) REQUIRE(pixels[i] == tint);
    boomGetTextureImage(depth,0,0x84F9,0x84FA,sizeof pixels,pixels);
    for (U i=0; i<4; ++i) REQUIRE(pixels[i] == nearPixel);
    boomClearTexImage(depth,0,0x84F9,0x84FA,&farPixel);
    boomGetTextureImage(depth,0,0x84F9,0x84FA,sizeof pixels,pixels);
    for (U i=0; i<4; ++i) REQUIRE(pixels[i] == farPixel);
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
    U color = 0, depth = 0, target = 0, cube = 0;
    boomCreateTextures(0x0DE1,1,&color);
    boomTextureStorage2D(color,1,0x8058,2,2);
    boomCreateTextures(0x0DE1,1,&depth);
    boomTextureStorage2D(depth,1,0x88F0,2,2);
    boomCreateTextures(0x8513,1,&cube);
    boomTextureStorage2D(cube,1,0x8058,1,1);
    boomCreateFramebuffers(1,&target);
    boomNamedFramebufferTexture(target,0x8CE0,color,0);
    boomNamedFramebufferTexture(target,0x821A,depth,0);
    boomBindFramebuffer(0x8CA9,target);
    checkSurfaceClear(color,depth);
    READY();
    U values[] = {0x123456ff,0x22334401,0xffffff00,0x78563412};
    U read[4] = {0};
    boomTextureSubImage2D(depth,0,0,0,2,2,0x84F9,0x84FA,values);
    boomGetTextureImage(depth,0,0x84F9,0x84FA,sizeof read,read);
    REQUIRE(!memcmp(values,read,sizeof read));
    checkDepthCopy(target,values);
    READY();

    const char *vs = "#version 450\n"
        "void main(){ vec2 p=vec2((gl_VertexIndex<<1)&2,gl_VertexIndex&2); gl_Position=vec4(p*2.-1.,0.,1.); }";
    U vertex = stage(0x8B31,vs);
    U fragment = stage(0x8B30,"#version 450\nlayout(location=0) out vec4 c;"
        "layout(binding=2) uniform Tint {vec4 tint;}; void main(){c=tint;}");
    U p = boomCreateProgram();
    boomAttachShader(p,vertex);
    boomAttachShader(p,fragment);
    boomLinkProgram(p);
    boomUseProgram(p);
    float red[] = {1,0,0,1};
    U buf = 0;
    for (U i = 0; i < 3; ++i) {
        boomCreateBuffers(1,&buf);
        boomNamedBufferData(buf,sizeof red,red,0);
        boomBindBufferBase(0,i,buf);
        boomBindTextureUnit(i,cube); // unused descriptors
    }
    boomBindTextureUnit(3,cube);
    U order[] = {7,8,9};
    boomCreateBuffers(1,&buf);
    boomNamedBufferData(buf,sizeof order,order,0);
    boomVertexArrayElementBuffer(1,buf);
    boomViewport(0,0,2,2);
    boomColorMaski(0,1,1,1,1);
    boomDrawElementsInstancedBaseVertex(4,3,0x1405,NULL,1,-7);

    VkDeviceSize firstDraw = cursor;
    boomNamedBufferSubData(slots[2],0,sizeof red,red);
    boomDrawElementsInstancedBaseVertex(4,3,0x1405,NULL,1,-7);
    REQUIRE(cursor == firstDraw);
    float blue[] = {0,0,1,1};
    boomNamedBufferSubData(slots[2],0,sizeof blue,blue);
    boomDrawElementsInstancedBaseVertex(4,3,0x1405,NULL,1,-7);
    REQUIRE(cursor == firstDraw + aligned(sizeof blue));
    boomGetTextureImage(color,0,0x80E1,0x1401,sizeof read,read);
    for (U i = 0; i < 4; ++i) REQUIRE(read[i] == 0xff0000ff);
    boomNamedBufferSubData(slots[2],0,sizeof red,red);
    boomDrawElementsInstancedBaseVertex(4,3,0x1405,NULL,1,-7);
    REQUIRE(cursor == firstDraw);

    vertex = stage(0x8B31,vs);
    fragment = stage(0x8B30,"#version 450\nlayout(location=0) out vec4 c;"
        "layout(binding=0) uniform sampler2D tex; layout(push_constant) uniform Layer {float g;};"
        "void main(){c=texture(tex,vec2(.5))+vec4(0,g,0,0);}");
    p = boomCreateProgram();
    boomAttachShader(p,vertex);
    boomAttachShader(p,fragment);
    boomLinkProgram(p);
    boomLcd(p);
    boomUseProgram(p);
    boomBindFramebuffer(0x8CA9,0);
    boomBindTextureUnit(0,color);
    boomProgramUniform1f(p,0,1);
    boomDrawArraysInstanced(4,0,3,1);
    boomGetTextureImage(0,0,0x80E1,0x1401,sizeof read,read);
    for (U i = 0; i < 4; ++i) REQUIRE(read[i] == 0xffffff00);
    boomPresent();

    // Selecting the touch window must leave the first LCD's image intact.
    boomSelectWindow(1);
    boomResize(3,2);
    boomResize(1,2);
    float magenta[] = {1,0,1,1};
    boomClearNamedFramebufferfv(0,0x1800,0,magenta);
    boomPresent();
    boomSelectWindow(0);
    boomGetTextureImage(0,0,0x80E1,0x1401,sizeof read,read);
    for (U i = 0; i < 4; ++i) REQUIRE(read[i] == 0xffffff00);
    boomSelectWindow(1);
    boomGetTextureImage(0,0,0x80E1,0x1401,2*sizeof(U),read);
    REQUIRE(read[0] == 0xffff00ff && read[1] == 0xffff00ff);
    boomSelectWindow(0);
}

int main(void)
{
    check();
    if (!boomError()) checkInterpolation();
    boomClose();
    if (boomError()) { fprintf(stderr,"%s\n",boomError()); return 1; }
    puts("CTR Vulkan depth/stencil, indexed draw, LCD composition and readback passed");
    return 0;
}
