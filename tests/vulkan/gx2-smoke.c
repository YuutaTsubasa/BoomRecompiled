// Exercise the live GX2 ABI without a game executable or a display server.
#include <vulkan/vulkan.h>
static unsigned passCount;
#define vkCmdBeginRendering(command,info) (++passCount, (vkCmdBeginRendering)(command,info))
#define GX2 1
#include "../../src/Boom.Vulkan/runtime.c"
#undef vkCmdBeginRendering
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

static void checkStorage(U id,U target,U color,const float *vertices)
{
    enum { size = 512*1024, repeats = 32 };
    float black[4] = {0}, collapsed[6] = {0};
    static float triangle[size/sizeof(float)];
    memcpy(triangle,vertices,sizeof collapsed);
    boomDisable(0x0B71);
    boomEnable(0x0C11);
    boomScissor(0,0,1,2);
    boomClearNamedFramebufferfv(target,0x1800,0,black);
    boomNamedBufferData(id,size,NULL,0x88E4);
    boomNamedBufferSubData(id,0,sizeof collapsed,triangle);
    boomBindBufferBase(0x90D2,40,id);
    VkDeviceSize start = cursor;
    unsigned before = passCount;
    for (U i = 0; i < repeats; ++i) boomDrawArraysInstanced(4,0,3,1);
    READY();
    VkDeviceSize overhead = repeats*(aligned(sizeof fetch)+aligned(sizeof alpha));
    VkDeviceSize bytes = cursor-start-overhead;
    printf("GX2 storage staging: %u bytes for %u draws of %u bytes\n",(U)bytes,repeats,size);
    REQUIRE(bytes == size);
    REQUIRE(drawPassOpen && passCount == before+1);

    // Mutations must leave the draws on the left intact. Only the last
    // draw on the right has a non-degenerate triangle again.
    boomScissor(1,0,1,2);
    boomNamedBufferSubData(id,0,sizeof collapsed,collapsed);
    boomDrawArraysInstanced(4,0,3,1);
    boomScissor(1,1,1,1);
    boomNamedBufferData(id,size,triangle,0x88E4);
    boomBindBufferBase(0x90D2,40,id);
    boomDrawArraysInstanced(4,0,3,1);
    U pixels[4];
    boomGetTextureImage(color,0,0x1908,0x1401,sizeof pixels,pixels);
    REQUIRE(!drawPassOpen);
    REQUIRE(pixels[0] == 0xffff0000 && !pixels[1] && pixels[2] == 0xffff0000 && pixels[3] == 0xffff0000);
    // The readback recycled the arena, so the same buffer needs a new upload.
    boomDisable(0x0C11);
    boomDrawArraysInstanced(4,0,3,1);
    VkDeviceSize perDraw = aligned(sizeof fetch)+aligned(sizeof alpha);
    REQUIRE(cursor == size+perDraw);

    // Leave room for exactly one draw that can reuse the snapshot. The
    // following draw must flush, then upload its vertices in the new batch.
    cursor = ARENA-perDraw;
    boomDrawArraysInstanced(4,0,3,1);
    REQUIRE(cursor == ARENA);
    boomDrawArraysInstanced(4,0,3,1);
    REQUIRE(cursor == size+perDraw);
    boomBindBufferRange(0x90D2,40,id,sizeof collapsed,sizeof collapsed);
    boomDrawArraysInstanced(4,0,3,1);
    REQUIRE(cursor == size+2*perDraw+aligned(sizeof collapsed));
}

#ifdef GX2_PIPELINED_PRESENT
// Use the same signal path as the swapchain without requiring a window.
// Read back into the other arena before recycling the submitted batch.
static void checkPresent(U color,U value)
{
    VkSemaphoreCreateInfo info = { .sType = VK_STRUCTURE_TYPE_SEMAPHORE_CREATE_INFO };
    VkSemaphore done;
    VK(vkCreateSemaphore(device,&info,NULL,&done));
    U pixels[4] = {value,0x55667788,0x99aabbcc,0xddeeff00};
    boomTextureSubImage2D(color,0,0,0,2,2,0x1908,0x1401,pixels);
    READY();
    uint64_t batch = stagingBatch;
    VkBuffer first = staging;
    submit(VK_NULL_HANDLE,done);
    REQUIRE(presentPending && !recording && !cursor && stagingBatch != batch);
    U read[4] = {0};
    boomGetTextureImage(color,0,0x1908,0x1401,sizeof read,read);
    REQUIRE(presentPending && staging != first && !memcmp(read,pixels,sizeof read));
    finishPresent();
    REQUIRE(!presentPending);
    vkDestroySemaphore(device,done,NULL);
}
#endif

static void checkCubeMips(void)
{
    U cube = 0;
    boomCreateTextures(0x8513,1,&cube);
    REQUIRE(boomSupportsCubeMips());
    boomTextureStorage2D(cube,4,0x83F3,8,8);
    boomTextureParameteri(cube,0x813D,3);
    B blocks[4][6*64], read[6*64];
    for (int i = 0; i < 4; ++i) {
        int w = 8>>i, n = i ? 6*16 : 6*64;
        for (int j = 0; j < n; ++j) blocks[i][j] = (B)(i*29+j);
        // +X is black at the base and green only at LOD 2.
        memset(blocks[i],0,16);
        if (i == 2) { blocks[i][8] = 0xe0; blocks[i][9] = 0x07; }
        boomCompressedTextureSubImage3D(cube,i,0,0,0,w,w,6,0x83F3,n,blocks[i]);
    }
    for (int i = 0; i < 4; ++i) {
        int w = 8>>i, n = i ? 6*16 : 6*64;
        boomGetCompressedTextureSubImage(cube,i,0,0,0,w,w,6,n,read);
        REQUIRE(!memcmp(read,blocks[i],n));
    }
    U sampler = 0;
    boomCreateSamplers(1,&sampler);
    boomSamplerParameteri(sampler,0x2801,0x2703);
    boomBindSampler(4,sampler);
    boomBindTextureUnit(4,cube);
}

static void checkBC(void)
{
    B pixels[64];
    B bc1[] = {0,0,255,255,14,0,0,0};
    REQUIRE(bcDecodedFormat(storage(0x8C4D).format) == VK_FORMAT_R8G8B8A8_SRGB);
    bcDecode(VK_FORMAT_R8G8B8A8_SRGB,0x8C4D,2,1,bc1,pixels);
    REQUIRE(pixels[0] == 127 && pixels[3] == 255 && !pixels[4] && !pixels[7]);
    B bc2[16] = {0xA1,0,0,0,0,0,0,0,0,0,255,255,11};
    bcDecode(VK_FORMAT_R8G8B8A8_UNORM,0x83F2,2,1,bc2,pixels);
    REQUIRE(pixels[0] == 170 && pixels[3] == 17 && pixels[4] == 85 && pixels[7] == 170);
    B bc3[16] = {210,0,58};
    bcDecode(VK_FORMAT_R8G8B8A8_UNORM,0x83F3,2,1,bc3,pixels);
    REQUIRE(pixels[3] == 180 && pixels[7] == 30);
    B bc5[16] = {128,127,62,0,0,0,0,0,70,0,58};
    bcDecode(VK_FORMAT_R8G8_SNORM,0x8DBE,2,1,bc5,pixels);
    REQUIRE((int8_t)pixels[0] == -127 && pixels[1] == 60 && pixels[2] == 127 && pixels[3] == 10);
    B blocks[32] = {0};
    for (U i = 0; i < 4; ++i) blocks[8*i] = (B)(i+1);
    memset(pixels,255,sizeof pixels);
    bcDecode(VK_FORMAT_R8_UNORM,0x8DBB,5,5,blocks,pixels);
    REQUIRE(pixels[0] == 1 && pixels[4] == 2 && pixels[20] == 3 && pixels[24] == 4 && pixels[25] == 255);

    U array = 0;
    boomCreateTextures(0x8C1A,1,&array);
    boomTextureStorage3D(array,1,0x8DBB,5,5,2);
    boomCompressedTextureSubImage3D(array,0,0,0,1,5,5,1,0x8DBB,sizeof blocks,blocks);
    boomCopyImageSubData(array,0x8C1A,0,0,0,1,array,0x8C1A,0,0,0,0,5,5,1);
    boomGetCompressedTextureSubImage(array,0,0,0,0,5,5,2,sizeof pixels,pixels);
    REQUIRE(!memcmp(pixels,blocks,sizeof blocks) && !memcmp(pixels+sizeof blocks,blocks,sizeof blocks));
}

static void checkDriverCache(void)
{
    REQUIRE(boomDriverVersion() == properties.driverVersion && boomPipelineCount() > 0);
    U n = boomReadCache(NULL,0);
    REQUIRE(n >= sizeof(VkPipelineCacheHeaderVersionOne));
    B *data = malloc(n);
    REQUIRE(data && boomReadCache(data,n) == n);
    vkDestroyPipelineCache(device,driverCache,NULL);
    driverCache = VK_NULL_HANDLE;
    REQUIRE(boomOpenCache(data,n) == n && driverCache);
    vkDestroyPipelineCache(device,driverCache,NULL);
    driverCache = VK_NULL_HANDLE;
    data[sizeof(VkPipelineCacheHeaderVersionOne)-1] ^= 1;
    REQUIRE(!boomOpenCache(data,n) && driverCache);
    free(data);
}

static void checkDynamicRaster(U depth)
{
    enum { stencilTest = 0x0B90, cullFace = 0x0B44, front = 0x404, back = 0x405,
        both = 0x408, always = 0x207, keep = 0x1E00, replace = 0x1E01, mask = 0xff };
    boomEnable(stencilTest);
    boomStencilMaskSeparate(both,mask);
    boomStencilOpSeparate(front,keep,keep,replace);
    boomStencilOpSeparate(back,keep,keep,replace);
    enum { cw = 0x900, ccw = 0x901 };
    const struct { U winding; int frontRef,backRef; bool cull; U expected; } cases[] = {
        { cw, 11, 11, false, 11 },
        { cw, 12, 13, false, 13 },
        { ccw,12, 13, false, 12 },
        { ccw,14, 14, true,  12 }
    };
    U first = 0;
    for (U i = 0; i < sizeof cases / sizeof *cases; ++i) {
        boomStencilFuncSeparate(front,always,cases[i].frontRef,mask);
        boomStencilFuncSeparate(back,always,cases[i].backRef,mask);
        boomFrontFace(cases[i].winding);
        if (cases[i].cull) {
            boomEnable(cullFace);
            boomCullFace(both);
        }
        boomDrawElementsInstancedBaseVertex(5,4,0x1405,NULL,2,-7);
        if (!i) first = boomPipelineCount();
        REQUIRE(boomPipelineCount() == first);
        U read[4];
        boomGetTextureImage(depth,0,0x84F9,0x84FA,sizeof read,read);
        for (U pixel = 0; pixel < 4; ++pixel) REQUIRE((read[pixel] & mask) == cases[i].expected);
    }
    boomDisable(cullFace);
    boomDisable(stencilTest);
}

#ifndef __APPLE__
static void checkVariants(U source,U vertex,U second)
{
    const char *pixel = "#version 450\nlayout(location=0) out vec4 c; layout(location=1) out vec4 d;"
        "void main(){c=vec4(1,0,0,1);d=vec4(1,1,0,1);}";
    U n = (U)strlen(pixel);
    int bindings[SLOTS*2*3];
    U words = 0;
    for (U i = 0; i < resources[source].count; ++i) {
        Binding b = resources[source].bindings[i];
        bindings[words++] = b.stage == VK_SHADER_STAGE_FRAGMENT_BIT;
        bindings[words++] = (int)b.slot;
        bindings[words++] = b.kind;
    }
    DrawState particle = cache[pipelines-1].key;
    particle.stencil = true;
    particle.sides[0].compareMask = 127;
    particle.blend[0].blendEnable = true;
    particle.blend[0].srcColorBlendFactor = VK_BLEND_FACTOR_SRC_ALPHA;
    particle.blend[0].dstColorBlendFactor = VK_BLEND_FACTOR_ONE_MINUS_SRC_ALPHA;
    addEffectStates(particle);
    REQUIRE(job.count == 4 && job.prepared[0].key.stencil && !job.prepared[1].key.stencil);
    REQUIRE(job.prepared[3].key.blend[0].srcColorBlendFactor == VK_BLEND_FACTOR_ONE);
    REQUIRE(!job.prepared[3].key.stencil && !job.prepared[3].key.sides[0].compareMask);
    discardVariant();
    REQUIRE(boomStageVariant(source,pixel,n,bindings,words));
    REQUIRE(!boomStageVariant(source,pixel,n,bindings,words));
    boomCompileVariant();
    boomPublishVariant();
    REQUIRE(variantCount >= 1 && !boomStageVariant(source,pixel,n,bindings,words));
    U count = moduleCount;
    U fragment = stage(0x8B30,pixel);
    U p = boomCreateProgram();
    boomAttachShader(p,vertex);
    boomAttachShader(p,fragment);
    boomLinkProgram(p);
    REQUIRE(moduleCount == count);
    DrawState key = cache[pipelines-1].key;
    key.program = p;
    REQUIRE(!takeVariant(key,programs[p]));
    for (U i = 0; i < words; i += 3) boomBinding(p,bindings[i],bindings[i+1],bindings[i+2]);
    key.coverage = !key.coverage;
    REQUIRE(!takeVariant(key,programs[p]));
    VkPipeline prepared = variants[0].pipeline;
    boomUseProgram(p);
    boomDrawElementsInstancedBaseVertex(5,4,0x1405,NULL,2,-7);
    REQUIRE(boomVariantHits() == 1 && cache[pipelines-1].pipeline == prepared);
    U read[4];
    boomGetTextureSubImage(second,0,0,0,0,2,2,1,0x1908,0x1401,sizeof read,read);
    for (U i = 0; i < 4; ++i) REQUIRE(read[i] == 0xff00ffff);
    boomUseProgram(source);
    boomDrawElementsInstancedBaseVertex(5,4,0x1405,NULL,2,-7);
    // A real draw may arrive before a worker result. Publication must then
    // discard the duplicate instead of replacing a live shader module.
    const char *other = "#version 450\nvoid main(){}";
    REQUIRE(boomStageVariant(source,other,(U)strlen(other),NULL,0));
    REQUIRE(!job.count);
    boomCompileVariant();
    stage(0x8B30,other);
    boomPublishVariant();
    ++count;
    REQUIRE(moduleCount == count && !job.pixel.source);
    REQUIRE(boomStageVariant(source,"bad",3,NULL,0));
    boomCompileVariant();
    boomPublishVariant();
    REQUIRE(moduleCount == count && !job.pixel.source && !boomError());
}
#endif

static void check(void)
{
    VkInstance vk;
    boomInstance(0,NULL,&vk);
    READY();
    boomDevice(VK_NULL_HANDLE);
    READY();
    REQUIRE(!boomOpenCache(NULL,0) && driverCache);
    checkBC();
    checkCubeMips();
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
    U read[4] = {0};
    U packed[] = {0xff,0x12345607,0x80000100,0xffffff48};
    boomTextureSubImage2D(depth,0,0,0,2,2,0x84F9,0x84FA,packed);
    boomGetTextureImage(depth,0,0x84F9,0x84FA,sizeof read,read);
    REQUIRE(!memcmp(read,packed,sizeof read));
    checkDepthCopy(target,packed);
    READY();
    boomClearNamedFramebufferfi(target,0x84F9,0,1,39);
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
        "layout(set=1,binding=4) uniform samplerCube env;"
        "layout(set=2,binding=1) uniform Alpha { int func; float ref; };"
        "layout(location=0) out vec4 c; layout(location=1) out vec4 d;"
        "void main(){c=texture(tex,vec2(.5))*textureLod(env,vec3(1,0,0),2.0).g;d=vec4(float(func),ref,0,1);}");
    U p = boomCreateProgram();
    boomAttachShader(p,vertex);
    boomAttachShader(p,fragment);
    boomLinkProgram(p);
    boomBinding(p,0,40,-1);
    boomBinding(p,1,3,0);
    boomBinding(p,1,4,3);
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
    // Changing just the slice on a bound framebuffer must start a new pass.
    boomDisable(0x0B71);
    boomColorMaski(1,1,1,1,1);
    boomNamedFramebufferTextureLayer(target,0x8CE1,second,0,0);
    boomProgramUniform1f(p,boomGetUniformLocation(p,"alphaRef"),0);
    boomDrawElementsInstancedBaseVertex(5,4,0x1405,NULL,2,-7);
    boomGetTextureSubImage(second,0,0,0,0,2,2,1,0x1908,0x1401,sizeof read,read);
    for (U i = 0; i < 4; ++i) REQUIRE(read[i] == 0xff0000ff);
    boomGetTextureSubImage(second,0,0,0,1,2,2,1,0x1908,0x1401,sizeof read,read);
    for (U i = 0; i < 4; ++i) REQUIRE(read[i] == 0xff00ffff);
#ifndef __APPLE__
    checkVariants(p,vertex,second);
    READY();
#endif
    boomBlitNamedFramebuffer(target,0,0,0,2,2,0,2,2,0,0x4000,0x2600);
    boomGetTextureImage(0,0,0x80E1,0x1401,sizeof read,read);
    for (U i = 0; i < 4; ++i) REQUIRE(read[i] == 0xff0000ff);
    boomPresent();

    checkDynamicRaster(depth);
    READY();

    // Resize and clear the GamePad independently. Switching back to the TV
    // must restore both its dimensions and the blue pixels from the last blit.
    float padColor[4] = {0,1,0,1};
    boomSelectWindow(1);
    boomResize(3,2);
    boomResize(1,2);
    boomClearNamedFramebufferfv(0,0x1800,0,padColor);
    boomPresent();
    boomSelectWindow(0);
    boomGetTextureImage(0,0,0x80E1,0x1401,sizeof read,read);
    for (U i = 0; i < 4; ++i) REQUIRE(read[i] == 0xff0000ff);
    boomSelectWindow(1);
    boomGetTextureImage(0,0,0x80E1,0x1401,2*sizeof(U),read);
    REQUIRE(read[0] == 0xff00ff00 && read[1] == 0xff00ff00);
    boomSelectWindow(0);

#ifdef GX2_PIPELINED_PRESENT
    // Cycle back to the first batch and reuse its command and staging buffers.
    for (U i = 0; i < 3; ++i) {
        checkPresent(color,i+1);
        READY();
    }
#endif
    checkStorage(buf[0],target,color,verts+2);
    READY();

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

#ifndef __APPLE__
static void checkPreparedStage(U id,const char *source)
{
    enum { capacity = 4096, badStage = 3, sentinel = 0x12345678 };
    U words[capacity] = {sentinel};
    U before = moduleCount;
    VkShaderModule vs = pending[0], fs = pending[1];
    int length = (int)strlen(source);
    REQUIRE(!boomPrepareStage(badStage,source,length,words,sizeof words));
    REQUIRE(!boomPrepareStage(id,NULL,length,words,sizeof words));
    REQUIRE(!boomPrepareStage(id,source,-1,words,sizeof words));
    REQUIRE(!boomPrepareStage(id,source,length,NULL,sizeof words));
    REQUIRE(!boomPrepareStage(id,"bad",3,words,sizeof words));
    REQUIRE(words[0] == sentinel);

    U size = boomPrepareStage(id,source,length,words,sizeof words);
    REQUIRE(size > 0 && size <= sizeof words);
    words[0] = sentinel;
    REQUIRE(!boomPrepareStage(id,source,length,words,size-1));
    REQUIRE(words[0] == sentinel);
    REQUIRE(boomPrepareStage(id,source,length,words,size) == size);
    REQUIRE(!boomError() && moduleCount == before && pending[0] == vs && pending[1] == fs);

    REQUIRE(!boomCachedStage(id,source,length,words,size,sizeof words));
    REQUIRE(moduleCount == before+1 && pending[id-1] && pending[id-1] == modules[before].module);
}

static void checkStageCache(void)
{
    enum { capacity = 4096, vertex = 1, badMagic = 0 };
    U words[capacity];
    const char *source = "#version 450\nvoid main(){gl_Position=vec4(0,1,0,1);}";
    int length = (int)strlen(source);
    U size = boomCachedStage(vertex,source,length,words,0,sizeof words);
    REQUIRE(size > 0 && size <= sizeof words);
    REQUIRE(!boomCachedStage(vertex,source,length,words,0,sizeof words));

    Module *last = modules+moduleCount-1;
    last->length = 0;
    REQUIRE(!boomCachedStage(vertex,source,length,words,size,sizeof words));
    REQUIRE(pending[0] && pending[0] != last->module);
    modules[moduleCount-1].length = 0;
    words[0] = badMagic;
    REQUIRE(boomCachedStage(vertex,source,length,words,size,sizeof words) == size);
    modules[moduleCount-1].length = 0;
    REQUIRE(boomCachedStage(vertex,source,length,words,size-1,sizeof words) == size);
}
#endif

int main(void)
{
    check();
    if (!boomError()) checkInterpolation();
#ifndef __APPLE__
    if (!boomError()) checkStageCache();
    if (!boomError()) checkPreparedStage(1,"#version 450\nvoid main(){gl_Position=vec4(1,0,1,1);}");
    if (!boomError()) checkPreparedStage(2,"#version 450\nvoid main(){gl_FragDepth=0.5;}");
#endif
    if (!boomError()) checkDriverCache();
    boomClose();
    if (boomError()) { fprintf(stderr,"%s\n",boomError()); return 1; }
    puts("GX2 Vulkan BC1, swizzle, depth/stencil, indexed instancing, MRT, slice and blit passed");
    return 0;
}
