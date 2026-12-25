#include "ops.h"

enum { COLORS = 8, SLOTS = 64 };
typedef struct {
    U program, targets, restart, depthTest, write, stencil, clamp, bias, coverage;
    VkFormat color[COLORS], depth, stencilFormat;
    VkPrimitiveTopology topology;
    VkCullModeFlags cull;
    VkFrontFace front;
    VkCompareOp compare;
    VkStencilOpState sides[2];
    VkPipelineColorBlendAttachmentState blend[COLORS];
} DrawState;
static DrawState state;
static VkViewport viewport;
static VkRect2D clip;
static bool clipped, discard, culling, restarting;
static U restartIndex;
static float constants[4], slope, unitsBias;
static int fetch[32];
static struct { int func; float ref; } alpha;

API void boomClipControl(U origin,U depth) { REQUIRE(origin == 0x8CA2 && depth == 0x935E); }
API void boomViewportIndexedf(U index,float x,float y,float w,float h)
{
    REQUIRE(!index);
    // GL_UPPER_LEFT reverses the Y axis in clip space, preserving top-down target storage.
    viewport.x = x;
    viewport.y = y+h;
    viewport.width = w;
    viewport.height = -h;
}
static float clampDepth(double x) { return x < 0 ? 0 : x > 1 ? 1 : (float)x; }
API void boomDepthRange(double nearZ,double farZ)
{
    viewport.minDepth = clampDepth(nearZ);
    viewport.maxDepth = clampDepth(farZ);
}
API void boomScissor(int x,int y,int w,int h)
{
    clip.offset.x = x < 0 ? 0 : x;
    clip.offset.y = y < 0 ? 0 : y;
    if (x < 0) w += x;
    if (y < 0) h += y;
    clip.extent = (VkExtent2D){ w > 0 ? (U)w : 0, h > 0 ? (U)h : 0 };
}
static void enable(U feature,bool on)
{
    switch (feature) {
    case 0x0C11: clipped = on; break;
    case 0x0B71: state.depthTest = on; break;
    case 0x0B90: state.stencil = on; break;
    case 0x0B44: culling = on; break;
    case 0x8037: state.bias = on; break;
    case 0x8F9D: restarting = on; break;
    case 0x864F: state.clamp = on; break;
    case 0x809E: state.coverage = on; break;
    case 0x8C89: discard = on; break;
    default: fault("Unexpected GX2 capability",feature);
    }
}
API void boomEnable(U f) { enable(f,true); }
API void boomDisable(U f) { enable(f,false); }
API void boomPrimitiveRestartIndex(U index) { restartIndex = index; }
API void boomPolygonOffset(float factorValue,float offset) { slope = factorValue; unitsBias = offset; }
API void boomDepthFunc(U op) { state.compare = (VkCompareOp)(op-0x200); }
API void boomDepthMask(B mask) { state.write = mask; }
API void boomCullFace(U face)
{
    state.cull = face == 0x404 ? VK_CULL_MODE_FRONT_BIT :
        face == 0x405 ? VK_CULL_MODE_BACK_BIT : VK_CULL_MODE_FRONT_AND_BACK;
}
API void boomFrontFace(U face) { state.front = face == 0x901 ? VK_FRONT_FACE_COUNTER_CLOCKWISE : VK_FRONT_FACE_CLOCKWISE; }
API void boomStencilFuncSeparate(U face,U func,int ref,U mask)
{
    VkStencilOpState *side = &state.sides[face == 0x405];
    side->compareOp = (VkCompareOp)(func-0x200);
    side->compareMask = mask;
    side->reference = ref;
}
API void boomStencilOpSeparate(U face,U fail,U depth,U pass)
{
    VkStencilOpState *side = &state.sides[face == 0x405];
    side->failOp = stencilOp(fail);
    side->depthFailOp = stencilOp(depth);
    side->passOp = stencilOp(pass);
}
API void boomStencilMaskSeparate(U face,U mask)
{
    if (face != 0x405) state.sides[0].writeMask = mask;
    if (face != 0x404) state.sides[1].writeMask = mask;
}
API void boomEnablei(U f,U i) { REQUIRE(f == 0xBE2 && i < COLORS); state.blend[i].blendEnable = true; }
API void boomDisablei(U f,U i) { REQUIRE(f == 0xBE2 && i < COLORS); state.blend[i].blendEnable = false; }
API void boomBlendFuncSeparatei(U i,U src,U dst,U a,U b)
{
    REQUIRE(i < COLORS);
    state.blend[i].srcColorBlendFactor = factor(src);
    state.blend[i].dstColorBlendFactor = factor(dst);
    state.blend[i].srcAlphaBlendFactor = factor(a);
    state.blend[i].dstAlphaBlendFactor = factor(b);
}
API void boomBlendEquationSeparatei(U i,U rgb,U a)
{
    REQUIRE(i < COLORS);
    state.blend[i].colorBlendOp = equation(rgb);
    state.blend[i].alphaBlendOp = equation(a);
}
API void boomBlendColor(float r,float g,float b,float a)
{
    constants[0] = r; constants[1] = g; constants[2] = b; constants[3] = a;
}
API void boomColorMaski(U i,B r,B g,B b,B a)
{
    REQUIRE(i < COLORS);
    state.blend[i].colorWriteMask = r | g*2 | b*4 | a*8;
}
API int boomGetUniformLocation(U p,const char *name)
{
    (void)p;
    if (!strcmp(name,"vbStride")) return 0;
    if (!strcmp(name,"vbBase")) return 1;
    if (!strcmp(name,"alphaFunc")) return 2;
    if (!strcmp(name,"alphaRef")) return 3;
    return -1;
}
API void boomProgramUniform1iv(U p,int loc,int n,const int *values)
{
    REQUIRE(p == state.program && (U)loc < 2 && n == 16);
    memcpy(fetch+16*loc,values,16*sizeof(int));
}
API void boomProgramUniform1i(U p,int loc,int value) { REQUIRE(p == state.program && loc == 2); alpha.func = value; }
API void boomProgramUniform1f(U p,int loc,float value) { REQUIRE(p == state.program && loc == 3); alpha.ref = value; }

typedef struct {
    B *data;
    size_t size, capacity;
    uint64_t batch;
    VkDeviceSize staged;
} Buffer;
typedef struct { U id; size_t offset, length; } Range;
enum { BUFFER_LIMIT = 16384 };
static Buffer buffers[BUFFER_LIMIT];
static Range ranges[SLOTS];
static U countBuffers, indices;

API void boomCreateBuffers(int n,U *out)
{
    REQUIRE(n > 0 && (U)n < BUFFER_LIMIT-countBuffers);
    for (int i = 0; i < n; ++i) out[i] = ++countBuffers;
}
API void boomNamedBufferData(U id,intptr_t size,void *data,U usage)
{
    REQUIRE(id && id <= countBuffers && size >= 0 && size <= ARENA);
    Buffer *b = &buffers[id];
    if ((size_t)size > b->capacity) {
        B *p = realloc(b->data,size);
        REQUIRE(p);
        b->data = p;
        b->capacity = size;
    }
    b->size = size;
    b->batch = 0;
    if (!size) return;
    if (data) memcpy(b->data,data,size);
    else if (usage != 0x88E0) memset(b->data,0,size);
}
API void boomNamedBufferSubData(U id,intptr_t offset,intptr_t size,void *data)
{
    REQUIRE(id && id <= countBuffers && offset >= 0 && size >= 0 && (size_t)offset+(size_t)size <= buffers[id].size);
    if (!size) return;
    buffers[id].batch = 0;
    memcpy(buffers[id].data+offset,data,size);
}
API void boomBindBufferRange(U type,U slot,U id,intptr_t offset,intptr_t size)
{
    REQUIRE(type == 0x90D2 && slot < SLOTS && id <= countBuffers && offset >= 0 && size >= 0);
    REQUIRE((size_t)offset+(size_t)size <= buffers[id].size);
    ranges[slot] = (Range){id,(size_t)offset,(size_t)size};
}
API void boomBindBufferBase(U type,U slot,U id)
{
    REQUIRE(id <= countBuffers);
    boomBindBufferRange(type,slot,id,0,buffers[id].size);
}
API void boomCreateVertexArrays(int n,U *out) { REQUIRE(n == 1); *out = 1; }
API void boomBindVertexArray(U id) { REQUIRE(id == 1); }
API void boomVertexArrayElementBuffer(U vao,U id) { REQUIRE(vao == 1 && id <= countBuffers); indices = id; }
