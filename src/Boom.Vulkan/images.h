enum { MAX_IMAGES = 16384, MAX_FBO = 4096, MAX_SAMPLERS = 1024 };
typedef struct {
    VkImage image;
    VkImageView view;
    VkDeviceMemory memory;
    VkFormat format;
    VkImageAspectFlags aspect;
    VkImageLayout layout;
    U width, height, layers;
} Image;
typedef struct { U color, depth; bool used; } Framebuffer;
typedef struct { VkSampler sampler; U min, mag, s, t; float border[4]; } Sampler;
static Image images[MAX_IMAGES];
static Framebuffer fb[MAX_FBO];
static Sampler samplers[MAX_SAMPLERS];
static U framebuffer, units[5], filters[5], samplerCount, nextImage = 1, nextFbo = 1;

static void destroy(Image *t)
{
    vkDestroyImageView(device, t->view, NULL);
    vkDestroyImage(device, t->image, NULL);
    vkFreeMemory(device, t->memory, NULL);
    memset(t, 0, sizeof *t);
}

static void closeImages(void)
{
    for (U i = 0; i < MAX_IMAGES; i++) if (images[i].image) destroy(&images[i]);
    for (U i = 0; i <= samplerCount; ++i) vkDestroySampler(device, samplers[i].sampler, NULL);
}

static void createImage(Image *t, VkFormat format, U w, U h)
{
    REQUIRE(w && h && !t->image);
    bool depth = format == packedDepth;
    t->aspect = depth ? VK_IMAGE_ASPECT_DEPTH_BIT | VK_IMAGE_ASPECT_STENCIL_BIT : VK_IMAGE_ASPECT_COLOR_BIT;
    t->width = w; t->height = h; t->format = format;
    VkImageUsageFlags usage = VK_IMAGE_USAGE_TRANSFER_SRC_BIT | VK_IMAGE_USAGE_TRANSFER_DST_BIT;
    if (depth) usage |= VK_IMAGE_USAGE_DEPTH_STENCIL_ATTACHMENT_BIT;
    else {
        usage |= VK_IMAGE_USAGE_SAMPLED_BIT;
        if (format == VK_FORMAT_R8G8B8A8_UNORM && t->layers == 1) usage |= VK_IMAGE_USAGE_COLOR_ATTACHMENT_BIT;
    }
    VkImageCreateInfo info = { .sType = VK_STRUCTURE_TYPE_IMAGE_CREATE_INFO,
        .flags = t->layers == 6 ? VK_IMAGE_CREATE_CUBE_COMPATIBLE_BIT : 0,
        .imageType = VK_IMAGE_TYPE_2D, .format = format, .extent = {w,h,1},
        .mipLevels = 1, .arrayLayers = t->layers, .samples = VK_SAMPLE_COUNT_1_BIT, .usage = usage };
    VK(vkCreateImage(device, &info, NULL, &t->image));
    VkMemoryRequirements req;
    vkGetImageMemoryRequirements(device, t->image, &req);
    allocate(req, VK_MEMORY_PROPERTY_DEVICE_LOCAL_BIT, &t->memory);
    READY();
    VK(vkBindImageMemory(device, t->image, t->memory, 0));
    VkImageViewCreateInfo view = { .sType = VK_STRUCTURE_TYPE_IMAGE_VIEW_CREATE_INFO,
        .image = t->image, .viewType = t->layers == 6 ? VK_IMAGE_VIEW_TYPE_CUBE : VK_IMAGE_VIEW_TYPE_2D,
        .format = format, .subresourceRange = { t->aspect, 0, 1, 0, t->layers } };
    VK(vkCreateImageView(device, &view, NULL, &t->view));
}

static void transition(Image *t, VkImageLayout layout)
{
    if (layout == t->layout && (layout == VK_IMAGE_LAYOUT_SHADER_READ_ONLY_OPTIMAL ||
        layout == VK_IMAGE_LAYOUT_TRANSFER_SRC_OPTIMAL)) return;
    VkImageMemoryBarrier b = { .sType = VK_STRUCTURE_TYPE_IMAGE_MEMORY_BARRIER, .oldLayout = t->layout,
        .newLayout = layout, .srcQueueFamilyIndex = VK_QUEUE_FAMILY_IGNORED, .dstQueueFamilyIndex = VK_QUEUE_FAMILY_IGNORED,
        .image = t->image, .subresourceRange = { t->aspect, 0, 1, 0, t->layers },
        .srcAccessMask = t->layout == VK_IMAGE_LAYOUT_UNDEFINED ? 0 : VK_ACCESS_MEMORY_WRITE_BIT,
        .dstAccessMask = VK_ACCESS_MEMORY_READ_BIT | VK_ACCESS_MEMORY_WRITE_BIT };
    vkCmdPipelineBarrier(cmd, VK_PIPELINE_STAGE_ALL_COMMANDS_BIT, VK_PIPELINE_STAGE_ALL_COMMANDS_BIT,
        0, 0, NULL, 0, NULL, 1, &b);
    t->layout = layout;
}

API void boomCreateTextures(U type, int count, U *out)
{
    REQUIRE(count == 1);
    while (nextImage < MAX_IMAGES && images[nextImage].layers) nextImage++;
    REQUIRE(nextImage < MAX_IMAGES);
    images[nextImage].layers = type == 0x8513 ? 6 : 1;
    *out = nextImage++;
}
API void boomDeleteTextures(int count, const U *ids)
{
    READY();
    flush();
    READY();
    for (int i = 0; i < count; i++) {
        U id = ids[i];
        if (!id || id >= MAX_IMAGES) continue;
        destroy(&images[id]);
        if (id < nextImage) nextImage = id;
        for (int j = 0; j < 5; j++) if (units[j] == id) units[j] = 0;
    }
}
API void boomTextureStorage2D(U id, int levels, U format, int w, int h)
{
    REQUIRE(id && id < MAX_IMAGES && levels == 1 && w > 0 && h > 0);
    REQUIRE(format == 0x88F0 || format == 0x8230 || format == 0x8058);
    createImage(&images[id], format == 0x88F0 ? packedDepth :
        format == 0x8230 ? VK_FORMAT_R32G32_SFLOAT : VK_FORMAT_R8G8B8A8_UNORM, w, h);
}
API void boomBindTextureUnit(U unit, U id) { if (unit < 5) units[unit] = id; }
API void boomBindSampler(U unit, U id) { if (unit < 5) filters[unit] = id; }
API void boomCreateSamplers(int count, U *out)
{
    REQUIRE(count == 1 && samplerCount + 1 < MAX_SAMPLERS);
    *out = ++samplerCount;
}
API void boomSamplerParameteri(U id, U name, int value)
{
    REQUIRE(id < MAX_SAMPLERS);
    Sampler *s = &samplers[id];
    switch (name) {
    case 0x2800: s->mag = value; break;
    case 0x2801: s->min = value; break;
    case 0x2802: s->s = value; break;
    case 0x2803: s->t = value; break;
    }
}
API void boomSamplerParameterfv(U id, U name, const float *values)
{
    REQUIRE(id < MAX_SAMPLERS && name == 0x1004);
    memcpy(samplers[id].border, values, sizeof samplers[id].border);
}
static VkSamplerAddressMode wrap(U mode)
{
    switch (mode) {
    case 0x2901: return VK_SAMPLER_ADDRESS_MODE_REPEAT;
    case 0x8370: return VK_SAMPLER_ADDRESS_MODE_MIRRORED_REPEAT;
    case 0x812D: return VK_SAMPLER_ADDRESS_MODE_CLAMP_TO_BORDER;
    default: return VK_SAMPLER_ADDRESS_MODE_CLAMP_TO_EDGE;
    }
}
static void sampler(U id)
{
    REQUIRE(id < MAX_SAMPLERS);
    Sampler *s = &samplers[id];
    if (s->sampler) return;
    VkSamplerCreateInfo info = { .sType = VK_STRUCTURE_TYPE_SAMPLER_CREATE_INFO,
        .magFilter = !id || s->mag == 0x2601 ? VK_FILTER_LINEAR : VK_FILTER_NEAREST,
        .minFilter = !id || s->min == 0x2601 ? VK_FILTER_LINEAR : VK_FILTER_NEAREST,
        .addressModeU = wrap(s->s), .addressModeV = wrap(s->t), .addressModeW = VK_SAMPLER_ADDRESS_MODE_CLAMP_TO_EDGE,
        .borderColor = s->border[3] == 0 ? VK_BORDER_COLOR_FLOAT_TRANSPARENT_BLACK :
            s->border[0] == 1 ? VK_BORDER_COLOR_FLOAT_OPAQUE_WHITE : VK_BORDER_COLOR_FLOAT_OPAQUE_BLACK };
    VK(vkCreateSampler(device, &info, NULL, &s->sampler));
}
// The LCD always requests linear clamp, represented by sampler zero.
API void boomTextureParameteri(U id, U name, int value)
{
    REQUIRE(id && name >= 0x2800 && name <= 0x2803 && (value == 0x2601 || value == 0x812F));
}

static void pixels(Image *t, U x, U y, U w, U h, U format, void *data, bool read)
{
    REQUIRE(t->image && data && w && h && w <= t->width && h <= t->height && x <= t->width-w && y <= t->height-h);
    bool depth = t->aspect != VK_IMAGE_ASPECT_COLOR_BIT;
    if (depth) { REQUIRE(format == 0x84F9); }
    else if (t->format == VK_FORMAT_R32G32_SFLOAT) { REQUIRE(format == 0x8227); }
    else { REQUIRE(format == 0x1908 || format == 0x80E1 || (read && format == 0x80E0)); }
    VkDeviceSize n = (VkDeviceSize)w*h;
    VkDeviceSize bytes = n * (depth ? 5 : t->format == VK_FORMAT_R32G32_SFLOAT ? 8 : 4);
    reserve(aligned(bytes));
    READY();
    B *p = mapped + cursor;
    VkBufferImageCopy copy[2] = {{
        .bufferOffset = cursor, .imageSubresource = {depth ? VK_IMAGE_ASPECT_DEPTH_BIT : VK_IMAGE_ASPECT_COLOR_BIT,0,0,1},
        .imageOffset = {(int)x,(int)y,0}, .imageExtent = {w,h,1} }};
    copy[1] = copy[0];
    copy[1].bufferOffset += n * 4;
    copy[1].imageSubresource.aspectMask = VK_IMAGE_ASPECT_STENCIL_BIT;
    cursor += aligned(bytes);
    if (!read) {
        if (depth) {
            for (U i = 0; i < n; ++i) {
                U v = ((U*)data)[i];
                ((U*)p)[i] = uploadDepth(v >> 8);
                p[4*n+i] = (B)v;
            }
        } else if (format == 0x80E1) {
            for (U i = 0; i < n; i++) {
                U v = ((U*)data)[i];
                ((U*)p)[i] = (v & 0xff00ff00u) | ((v & 255) << 16) | ((v >> 16) & 255);
            }
        } else memcpy(p, data, (size_t)bytes);
        transition(t, VK_IMAGE_LAYOUT_TRANSFER_DST_OPTIMAL);
        vkCmdCopyBufferToImage(cmd, staging, t->image, t->layout, depth ? 2 : 1, copy);
        return;
    }
    transition(t, VK_IMAGE_LAYOUT_TRANSFER_SRC_OPTIMAL);
    vkCmdCopyImageToBuffer(cmd, t->image, t->layout, staging, depth ? 2 : 1, copy);
    VkMemoryBarrier host = { .sType = VK_STRUCTURE_TYPE_MEMORY_BARRIER,
        .srcAccessMask = VK_ACCESS_TRANSFER_WRITE_BIT, .dstAccessMask = VK_ACCESS_HOST_READ_BIT };
    vkCmdPipelineBarrier(cmd, VK_PIPELINE_STAGE_TRANSFER_BIT, VK_PIPELINE_STAGE_HOST_BIT, 0, 1, &host, 0,NULL,0,NULL);
    flush();
    READY();
    if (depth) {
        for (U i = 0; i < n; i++) ((U*)data)[i] = (downloadDepth(((U*)p)[i]) << 8) | p[4*n+i];
    } else if (format == 0x80E0 || format == 0x80E1) {
        U stride = format == 0x80E0 ? 3 : 4;
        for (U i = 0; i < n; ++i) {
            B *out = (B*)data + i*stride;
            out[0] = p[4*i+2]; out[1] = p[4*i+1]; out[2] = p[4*i];
            if (stride == 4) out[3] = p[4*i+3];
        }
    } else memcpy(data, p, (size_t)bytes);
}
API void boomClearTexImage(U id, int level, U format, U type, const void *pixel)
{
    REQUIRE(id < MAX_IMAGES && !level && pixel);
    Image *t = &images[id];
    REQUIRE(t->image && t->layers == 1);
    bool depth = t->format == packedDepth;
    REQUIRE(depth ? (format == 0x84F9 && type == 0x84FA) :
        (t->format == VK_FORMAT_R8G8B8A8_UNORM && format == 0x1908 && type == 0x1401));
    begin();
    READY();
    transition(t, VK_IMAGE_LAYOUT_TRANSFER_DST_OPTIMAL);
    VkImageSubresourceRange range = {t->aspect,0,1,0,1};
    if (depth) {
        U packed;
        memcpy(&packed, pixel, sizeof packed);
        VkClearDepthStencilValue value = {(float)(packed >> 8) / 16777215.0f, packed & 0xffu};
        vkCmdClearDepthStencilImage(cmd,t->image,t->layout,&value,1,&range);
        return;
    }
    const B *bytes = pixel;
    VkClearColorValue color = { .float32 = {bytes[0]/255.0f, bytes[1]/255.0f, bytes[2]/255.0f, bytes[3]/255.0f} };
    vkCmdClearColorImage(cmd,t->image,t->layout,&color,1,&range);
}

API void boomTextureSubImage2D(U id, int level, int x, int y, int w, int h, U format, U type, void *data)
{
    REQUIRE(id < MAX_IMAGES && !level);
    (void)type;
    pixels(&images[id], x,y,w,h,format,data,false);
}
API void boomGetTextureSubImage(U id, int level, int x, int y, int z, int w, int h, int d,
                                U format, U type, int size, void *data)
{
    REQUIRE(id < MAX_IMAGES && !level && !z && d == 1 && size >= 0 && w > 0 && h > 0);
    (void)type;
    U stride = format == 0x80E0 ? 3 : images[id].format == VK_FORMAT_R32G32_SFLOAT ? 8 : 4;
    REQUIRE((uint64_t)w*h*stride <= (U)size);
    pixels(&images[id],x,y,w,h,format,data,true);
}
API void boomGetTextureImage(U id, int level, U format, U type, int size, void *data)
{
    REQUIRE(id < MAX_IMAGES);
    boomGetTextureSubImage(id,level,0,0,0,images[id].width,images[id].height,1,format,type,size,data);
}
API void boomCopyImageSubData(U src, U srcType, int level, int x, int y, int z,
                              U dst, U dstType, int mip, int dx, int dy, int dz, int w, int h, int d)
{
    REQUIRE(srcType == dstType && !level && !mip && src < MAX_IMAGES && dst < MAX_IMAGES && d == 1);
    Image *a = &images[src], *b = &images[dst];
    REQUIRE(a != b && a->image && b->image && a->format == b->format && !z && !dz && w > 0 && h > 0);
    REQUIRE(x >= 0 && y >= 0 && dx >= 0 && dy >= 0 && (U)x+w <= a->width && (U)y+h <= a->height);
    REQUIRE((U)dx+w <= b->width && (U)dy+h <= b->height);
    begin();
    READY();
    transition(a, VK_IMAGE_LAYOUT_TRANSFER_SRC_OPTIMAL);
    transition(b, VK_IMAGE_LAYOUT_TRANSFER_DST_OPTIMAL);
    VkImageCopy copy = { {a->aspect,0,0,1}, {x,y,z}, {b->aspect,0,0,1}, {dx,dy,dz}, {(U)w,(U)h,1} };
    vkCmdCopyImage(cmd,a->image,a->layout,b->image,b->layout,1,&copy);
}
API void boomCreateFramebuffers(int count, U *out)
{
    REQUIRE(count == 1);
    while (nextFbo < MAX_FBO && fb[nextFbo].used) nextFbo++;
    REQUIRE(nextFbo < MAX_FBO);
    fb[nextFbo].used = true;
    *out = nextFbo++;
}
API void boomDeleteFramebuffers(int count, const U *ids)
{
    for (int i = 0; i < count; ++i) if (ids[i] && ids[i] < MAX_FBO) {
        memset(&fb[ids[i]], 0, sizeof(Framebuffer));
        if (ids[i] < nextFbo) nextFbo = ids[i];
    }
}
API void boomNamedFramebufferTexture(U id, U slot, U texture, int level)
{
    REQUIRE(id < MAX_FBO && texture < MAX_IMAGES && !level);
    if (slot == 0x8CE0) fb[id].color = texture;
    else fb[id].depth = texture;
}
API void boomNamedFramebufferDrawBuffers(U id, int count, const U *slots)
{
    REQUIRE(count == 1 && id < MAX_FBO && (!*slots || *slots == 0x8CE0));
}
API void boomBindFramebuffer(U type, U id) { (void)type; framebuffer = id; }
API void boomClearNamedFramebufferfv(U id, U buffer, int slot, const float *value)
{
    REQUIRE(id < MAX_FBO && buffer == 0x1800 && !slot);
    Image *t = &images[fb[id].color];
    REQUIRE(t->image);
    begin();
    READY();
    transition(t,VK_IMAGE_LAYOUT_TRANSFER_DST_OPTIMAL);
    VkClearColorValue color;
    memcpy(color.float32,value,sizeof color.float32);
    VkImageSubresourceRange range = {t->aspect,0,1,0,1};
    vkCmdClearColorImage(cmd,t->image,t->layout,&color,1,&range);
}
#include "depth_copy.h"

API void boomBlitNamedFramebuffer(U src, U dst, int x, int y, int x1, int y1,
                                  int dx, int dy, int dx1, int dy1, U mask, U filter)
{
    REQUIRE(src < MAX_FBO && dst < MAX_FBO);
    bool depth = !(mask & 0x4000);
    Image *a = &images[depth ? fb[src].depth : fb[src].color], *b = &images[depth ? fb[dst].depth : fb[dst].color];
    REQUIRE(a != b && a->image && b->image && a->format == b->format);
    if (x == x1 || y == y1 || dx == dx1 || dy == dy1) return;
    REQUIRE((U)x <= a->width && (U)x1 <= a->width && (U)y <= a->height && (U)y1 <= a->height);
    REQUIRE((U)dx <= b->width && (U)dx1 <= b->width && (U)dy <= b->height && (U)dy1 <= b->height);
    begin();
    READY();
    transition(a,VK_IMAGE_LAYOUT_TRANSFER_SRC_OPTIMAL);
    transition(b,VK_IMAGE_LAYOUT_TRANSFER_DST_OPTIMAL);
    VkImageBlit region = { {a->aspect,0,0,1}, {{x,y,0},{x1,y1,1}}, {b->aspect,0,0,1}, {{dx,dy,0},{dx1,dy1,1}} };
    if (depth && !packedBlit) {
        copyDepth(a,b,region);
        return;
    }
    vkCmdBlitImage(cmd,a->image,a->layout,b->image,b->layout,1,&region,
        filter == 0x2601 ? VK_FILTER_LINEAR : VK_FILTER_NEAREST);
}
