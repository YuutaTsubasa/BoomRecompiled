// Only the operations used by Pica and the LCD compositor cross this boundary.
typedef struct {
    U program, color, depth, cull, test, write, stencil;
    VkPrimitiveTopology topology;
    VkFrontFace front;
    VkCompareOp compare;
    VkStencilOpState ops;
    VkPipelineColorBlendAttachmentState blend;
} Key;
static Key key;
static VkViewport viewport;
static VkRect2D clip;
static bool clipped, measuring, measured;
static float constants[4];
static U push[8];

API void boomViewport(int x,int y,int w,int h) { viewport = (VkViewport){(float)x,(float)y,(float)w,(float)h,0,1}; }
API void boomScissor(int x,int y,int w,int h)
{
    clip.offset.x = x < 0 ? 0 : x;
    clip.offset.y = y < 0 ? 0 : y;
    if (x < 0) w += x;
    if (y < 0) h += y;
    clip.extent = (VkExtent2D){ w > 0 ? (U)w : 0, h > 0 ? (U)h : 0 };
}
static void enable(U feature, bool on)
{
    switch (feature) {
    case 0x0C11: clipped = on; break;
    case 0x0B71: key.test = on; break;
    case 0x0B90: key.stencil = on; break;
    case 0x0B44: key.cull = on; break;
    default: fault("Unexpected capability",feature);
    }
}
API void boomEnable(U feature) { enable(feature,true); }
API void boomDisable(U feature) { enable(feature,false); }
API void boomEnablei(U f,U i) { REQUIRE(f == 0xBE2 && !i); key.blend.blendEnable = true; }
API void boomDisablei(U f,U i) { REQUIRE(f == 0xBE2 && !i); key.blend.blendEnable = false; }
API void boomDepthFunc(U op) { key.compare = (VkCompareOp)(op - 0x200); }
API void boomDepthMask(B mask) { key.write = mask; }
API void boomCullFace(U face) { REQUIRE(face == 0x405); }
// The LCD blit flips Y once at presentation. A positive Vulkan viewport reverses winding.
API void boomFrontFace(U face) { key.front = face == 0x901 ? VK_FRONT_FACE_CLOCKWISE : VK_FRONT_FACE_COUNTER_CLOCKWISE; }
API void boomClipControl(U origin,U depth) { REQUIRE(origin == 0x8CA1 && depth == 0x935F); }

static VkStencilOp stencilOp(U op)
{
    static const U table[] = {0x1E00,0,0x1E01,0x1E02,0x1E03,0x150A,0x8507,0x8508};
    for (U i = 0; i < 8; ++i) if (table[i] == op) return (VkStencilOp)i;
    fault("Stencil op",op);
    return VK_STENCIL_OP_KEEP;
}
API void boomStencilFuncSeparate(U face,U func,int ref,U mask)
{
    REQUIRE(face == 0x408);
    key.ops.compareOp = (VkCompareOp)(func-0x200);
    key.ops.compareMask = mask;
    key.ops.reference = ref;
}
API void boomStencilOpSeparate(U face,U fail,U depth,U pass)
{
    REQUIRE(face == 0x408);
    key.ops.failOp = stencilOp(fail);
    key.ops.depthFailOp = stencilOp(depth);
    key.ops.passOp = stencilOp(pass);
}
API void boomStencilMaskSeparate(U face,U mask) { REQUIRE(face == 0x408); key.ops.writeMask = mask; }
static VkBlendFactor factor(U f)
{
    static const U table[] = {0,1,0x300,0x301,0x306,0x307,0x302,0x303,0x304,0x305,0x8001,0x8002,0x8003,0x8004,0x308};
    for (U i = 0; i < 15; ++i) if (table[i] == f) return (VkBlendFactor)i;
    fault("Blend factor",f);
    return VK_BLEND_FACTOR_ZERO;
}
static VkBlendOp equation(U op)
{
    static const U table[] = {0x8006,0x800A,0x800B,0x8007,0x8008};
    for (U i = 0; i < 5; ++i) if (table[i] == op) return (VkBlendOp)i;
    fault("Blend equation",op);
    return VK_BLEND_OP_ADD;
}
API void boomBlendFuncSeparatei(U i,U src,U dst,U a,U b)
{
    REQUIRE(!i);
    key.blend.srcColorBlendFactor = factor(src);
    key.blend.dstColorBlendFactor = factor(dst);
    key.blend.srcAlphaBlendFactor = factor(a);
    key.blend.dstAlphaBlendFactor = factor(b);
}
API void boomBlendEquationSeparatei(U i,U rgb,U alpha)
{
    REQUIRE(!i);
    key.blend.colorBlendOp = equation(rgb);
    key.blend.alphaBlendOp = equation(alpha);
}
API void boomBlendColor(float r,float g,float b,float a)
{
    constants[0] = r; constants[1] = g; constants[2] = b; constants[3] = a;
}
API void boomColorMaski(U i,B r,B g,B b,B a) { REQUIRE(!i); key.blend.colorWriteMask = r | g*2 | b*4 | a*8; }
API void boomProgramUniform1i(U program,int i,int value) { REQUIRE(program == key.program && (U)i < 8); push[i] = value; }
API void boomProgramUniform1f(U program,int i,float value) { REQUIRE(program == key.program && (U)i < 8); memcpy(push+i,&value,4); }
API void boomCreateQueries(U type,int n,U *result) { REQUIRE(type == 0x8914 && n == 1); *result = 1; }
API void boomBeginQuery(U type,U id) { REQUIRE(type == 0x8914 && id == 1); measuring = true; measured = false; }
API void boomEndQuery(U type) { REQUIRE(type == 0x8914); measuring = false; }
API void boomGetQueryObjectuiv(U id,U name,U *result)
{
    *result = 0;
    REQUIRE(id == 1 && name == 0x8866);
    if (!measured) return;
    flush();
    READY();
    VK(vkGetQueryPoolResults(device,query,0,1,sizeof(U),result,sizeof(U),VK_QUERY_RESULT_WAIT_BIT));
}

typedef struct { B *data; size_t size, capacity; } Buffer;
static Buffer buffers[16];
static U countBuffers, slots[4], indices;
API void boomCreateBuffers(int n,U *out)
{
    REQUIRE(n == 1 && countBuffers < 15);
    *out = ++countBuffers;
}
API void boomNamedBufferData(U id,intptr_t size,void *data,U usage)
{
    (void)usage;
    REQUIRE(id && id <= countBuffers && size > 0 && size <= ARENA);
    Buffer *b = buffers+id;
    if ((size_t)size > b->capacity) {
        B *p = realloc(b->data,size);
        REQUIRE(p);
        b->data = p;
        b->capacity = size;
    }
    b->size = size;
    if (data) memcpy(b->data,data,size);
    else memset(b->data,0,size);
}
API void boomNamedBufferSubData(U id,intptr_t offset,intptr_t size,void *data)
{
    REQUIRE(id && id <= countBuffers && offset >= 0 && size >= 0 && (size_t)offset+(size_t)size <= buffers[id].size);
    memcpy(buffers[id].data+offset,data,size);
}
API void boomBindBufferBase(U type,U slot,U id)
{
    (void)type;
    REQUIRE(slot < 4 && id <= countBuffers);
    slots[slot] = id;
}
// Vertices are pulled from storage. Neither pass has vertex attributes.
API void boomCreateVertexArrays(int n,U *out) { REQUIRE(n == 1); *out = 1; }
API void boomBindVertexArray(U id) { REQUIRE(id == 1); }
API void boomVertexArrayElementBuffer(U vao,U id) { REQUIRE(vao == 1 && id <= countBuffers); indices = id; }
