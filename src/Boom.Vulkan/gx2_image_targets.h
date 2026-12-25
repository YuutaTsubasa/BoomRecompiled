API void boomCreateFramebuffers(int count,U *out)
{
    REQUIRE(count == 1 && nextFbo < MAX_FBO);
    *out = nextFbo++;
}
API void boomNamedFramebufferTextureLayer(U id,U slot,U texture,int level,int layer)
{
    REQUIRE(id && id < nextFbo && texture < nextImage && !level && layer >= 0);
    REQUIRE(!texture || (U)layer < images[texture].layers);
    if (slot >= 0x8CE0 && slot < 0x8CE8) {
        fb[id].color[slot-0x8CE0] = texture;
        fb[id].slice[slot-0x8CE0] = layer;
    } else {
        REQUIRE(slot == 0x8D00 || slot == 0x821A);
        fb[id].depth = texture;
        fb[id].depthSlice = layer;
    }
}
API void boomNamedFramebufferTexture(U id,U slot,U texture,int level)
{
    boomNamedFramebufferTextureLayer(id,slot,texture,level,0);
}
API void boomNamedFramebufferDrawBuffers(U id,int count,const U *attachments)
{
    REQUIRE(id < nextFbo && count >= 0 && count <= 8);
    for (int i = 0; i < count; ++i) {
        REQUIRE(!attachments[i] || attachments[i] == 0x8CE0u+i);
        if (!attachments[i]) fb[id].color[i] = 0;
    }
}
API U boomCheckNamedFramebufferStatus(U id,U type)
{
    (void)type;
    if (id >= nextFbo || error[0]) return 0x8CD6;
    if (!id || fb[id].depth) return 0x8CD5;
    for (U i = 0; i < 8; ++i) if (fb[id].color[i]) return 0x8CD5;
    return 0x8CD7;
}
API void boomBindFramebuffer(U type,U id)
{
    REQUIRE(id < nextFbo && (type == 0x8CA9 || type == 0x8D40));
    framebuffer = id;
}

// Image clears address array layers, not Z slices. Load a single 2D view
// with CLEAR so a volume retains the contents of its other slices.
static void clearSlice(Image *t,U slice,U aspect,VkClearValue value)
{
    VkImageView view = attachmentView(t,slice);
    READY();
    bool color = aspect == VK_IMAGE_ASPECT_COLOR_BIT;
    transition(t,color ? VK_IMAGE_LAYOUT_COLOR_ATTACHMENT_OPTIMAL : VK_IMAGE_LAYOUT_DEPTH_STENCIL_ATTACHMENT_OPTIMAL);
    VkRenderingAttachmentInfo attachment = { .sType = VK_STRUCTURE_TYPE_RENDERING_ATTACHMENT_INFO,
        .imageView = view, .imageLayout = t->layout, .loadOp = VK_ATTACHMENT_LOAD_OP_CLEAR,
        .storeOp = VK_ATTACHMENT_STORE_OP_STORE, .clearValue = value };
    VkRenderingInfo info = { .sType = VK_STRUCTURE_TYPE_RENDERING_INFO, .layerCount = 1,
        .renderArea.extent = {t->width,t->height}, .colorAttachmentCount = color ? 1 : 0,
        .pColorAttachments = color ? &attachment : NULL,
        .pDepthAttachment = (aspect & VK_IMAGE_ASPECT_DEPTH_BIT) ? &attachment : NULL,
        .pStencilAttachment = (aspect & VK_IMAGE_ASPECT_STENCIL_BIT) ? &attachment : NULL };
    vkCmdBeginRendering(cmd,&info);
    vkCmdEndRendering(cmd);
}

static void clearDepth(U id,int slot,U aspect,float depth,U stencil)
{
    REQUIRE(id < nextFbo && fb[id].depth && !slot);
    Image *t = images+fb[id].depth;
    REQUIRE(t->image && (t->aspect & aspect) == aspect);
    begin();
    READY();
    VkClearDepthStencilValue value = {depth,stencil};
    if (t->target == 0x806F) {
        clearSlice(t,fb[id].depthSlice,aspect,(VkClearValue){ .depthStencil = value });
        return;
    }
    transition(t,VK_IMAGE_LAYOUT_TRANSFER_DST_OPTIMAL);
    VkImageSubresourceRange range = {aspect,0,1,fb[id].depthSlice,1};
    vkCmdClearDepthStencilImage(cmd,t->image,t->layout,&value,1,&range);
}
static void clearColor(U id,int slot,const float *value)
{
    REQUIRE(id < nextFbo && (U)slot < 8 && (!id || fb[id].color[slot]));
    Image *t = images+fb[id].color[slot];
    REQUIRE(t->image && t->aspect == VK_IMAGE_ASPECT_COLOR_BIT && t->block != 4);
    begin();
    READY();
    VkClearColorValue color;
    memcpy(color.float32,value,sizeof color.float32);
    if (t->target == 0x806F) {
        REQUIRE(t->features & VK_FORMAT_FEATURE_COLOR_ATTACHMENT_BIT);
        clearSlice(t,fb[id].slice[slot],t->aspect,(VkClearValue){ .color = color });
        return;
    }
    transition(t,VK_IMAGE_LAYOUT_TRANSFER_DST_OPTIMAL);
    VkImageSubresourceRange range = {t->aspect,0,1,fb[id].slice[slot],1};
    vkCmdClearColorImage(cmd,t->image,t->layout,&color,1,&range);
}
API void boomClearNamedFramebufferfv(U id,U buffer,int slot,const float *value)
{
    if (buffer == 0x1801) clearDepth(id,slot,VK_IMAGE_ASPECT_DEPTH_BIT,*value,0);
    else { REQUIRE(buffer == 0x1800); clearColor(id,slot,value); }
}
API void boomClearNamedFramebufferiv(U id,U buffer,int slot,const int *value)
{
    if (buffer == 0x1802) { clearDepth(id,slot,VK_IMAGE_ASPECT_STENCIL_BIT,0,(U)*value); return; }
    REQUIRE(buffer == 0x1800 && id < nextFbo && (U)slot < 8);
    Image *t = images+fb[id].color[slot];
    float converted[4];
    for (U i = 0; i < 4; ++i) {
        if (t->internal == 0x8236 || t->internal == 0x823C || t->internal == 0x8D70)
            memcpy(&converted[i],value+i,sizeof(float));
        else if (t->internal == 0x8234 || t->internal == 0x823A || t->internal == 0x8D76)
            converted[i] = (float)(U)value[i]/65535.f;
        else converted[i] = (float)(U)value[i]/255.f;
    }
    clearColor(id,slot,converted);
}
API void boomClearNamedFramebufferfi(U id,U buffer,int slot,float depth,int stencil)
{
    REQUIRE(buffer == 0x84F9);
    clearDepth(id,slot,VK_IMAGE_ASPECT_DEPTH_BIT | VK_IMAGE_ASPECT_STENCIL_BIT,depth,(U)stencil);
}
#include "depth_copy.h"

API void boomBlitNamedFramebuffer(U src,U dst,int x,int y,int x1,int y1,
                                  int dx,int dy,int dx1,int dy1,U mask,U filter)
{
    REQUIRE(src < nextFbo && dst < nextFbo && (mask == 0x100 || mask == 0x4000));
    if (x == x1 || y == y1 || dx == dx1 || dy == dy1) return;
    bool depth = mask == 0x100;
    U aspect = depth ? VK_IMAGE_ASPECT_DEPTH_BIT : VK_IMAGE_ASPECT_COLOR_BIT;
    Image *a = images+(depth ? fb[src].depth : fb[src].color[0]);
    Image *b = images+(depth ? fb[dst].depth : fb[dst].color[0]);
    U z = depth ? fb[src].depthSlice : fb[src].slice[0];
    U dz = depth ? fb[dst].depthSlice : fb[dst].slice[0];
    REQUIRE(a->image && b->image && (a->aspect & b->aspect & aspect) && (!depth || a->format == b->format));
    bool blit = (a->features & VK_FORMAT_FEATURE_BLIT_SRC_BIT) && (b->features & VK_FORMAT_FEATURE_BLIT_DST_BIT);
#if defined(__APPLE__) || defined(BOOM_TEST_METAL_DEPTH)
    if (depth && (a->aspect & VK_IMAGE_ASPECT_STENCIL_BIT)) blit = false;
#endif
    REQUIRE(depth || blit);
    REQUIRE((U)x <= a->width && (U)x1 <= a->width && (U)y <= a->height && (U)y1 <= a->height);
    REQUIRE((U)dx <= b->width && (U)dx1 <= b->width && (U)dy <= b->height && (U)dy1 <= b->height);
    if (a == b && z == dz) return;
    begin();
    READY();
    if (a == b) transition(a,VK_IMAGE_LAYOUT_GENERAL);
    else {
        transition(a,VK_IMAGE_LAYOUT_TRANSFER_SRC_OPTIMAL);
        transition(b,VK_IMAGE_LAYOUT_TRANSFER_DST_OPTIMAL);
    }
    int az = sliceZ(a,z), bz = sliceZ(b,dz);
    VkImageBlit region = {imageSlice(a,aspect,z), {{x,y,az},{x1,y1,az+1}},
                          imageSlice(b,aspect,dz), {{dx,dy,bz},{dx1,dy1,bz+1}}};
    if (depth && (!blit || (a->format == packedDepth && !packedBlit))) {
        copyDepth(a,b,region);
        return;
    }
    bool linear = !depth && filter == 0x2601 && (a->features & VK_FORMAT_FEATURE_SAMPLED_IMAGE_FILTER_LINEAR_BIT);
    vkCmdBlitImage(cmd,a->image,a->layout,b->image,b->layout,1,&region,linear ? VK_FILTER_LINEAR : VK_FILTER_NEAREST);
}
