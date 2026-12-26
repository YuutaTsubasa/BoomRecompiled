// GX2 creates one immutable host image per cached surface, including for
// individual mip levels. Render-target slices and sampled views share storage.
enum { MAX_IMAGES = 65536, MAX_FBO = 32768, MAX_SAMPLERS = 4096, MAX_UNITS = 64 };
typedef struct { VkFormat format; U bytes, block; } Storage;

// The current shader translator emits floating point samplers and outputs.
// Preserve the guest bytes for integer aliases using normalized or float views.
// RGBA8 sRGB decoding applies only on sample, as framebuffer sRGB is disabled.
static Storage storage(U format)
{
    switch (format) {
    case 0x8229: return (Storage){VK_FORMAT_R8_UNORM,1,1};
    case 0x822B: return (Storage){VK_FORMAT_R8G8_UNORM,2,1};
    case 0x8058: return (Storage){VK_FORMAT_R8G8B8A8_UNORM,4,1};
    case 0x8C43: return (Storage){VK_FORMAT_R8G8B8A8_UNORM,4,1};
    case 0x822A: return (Storage){VK_FORMAT_R16_UNORM,2,1};
    case 0x822C: return (Storage){VK_FORMAT_R16G16_UNORM,4,1};
    case 0x805B: return (Storage){VK_FORMAT_R16G16B16A16_UNORM,8,1};
    case 0x822D: return (Storage){VK_FORMAT_R16_SFLOAT,2,1};
    case 0x822F: return (Storage){VK_FORMAT_R16G16_SFLOAT,4,1};
    case 0x881A: return (Storage){VK_FORMAT_R16G16B16A16_SFLOAT,8,1};
    case 0x822E: return (Storage){VK_FORMAT_R32_SFLOAT,4,1};
    case 0x8230: return (Storage){VK_FORMAT_R32G32_SFLOAT,8,1};
    case 0x8814: return (Storage){VK_FORMAT_R32G32B32A32_SFLOAT,16,1};
    case 0x8236: return (Storage){VK_FORMAT_R32_SFLOAT,4,1};
    case 0x823C: return (Storage){VK_FORMAT_R32G32_SFLOAT,8,1};
    case 0x8D70: return (Storage){VK_FORMAT_R32G32B32A32_SFLOAT,16,1};
    case 0x8232: return (Storage){VK_FORMAT_R8_UNORM,1,1};
    case 0x8238: return (Storage){VK_FORMAT_R8G8_UNORM,2,1};
    case 0x8D7C: return (Storage){VK_FORMAT_R8G8B8A8_UNORM,4,1};
    case 0x8234: return (Storage){VK_FORMAT_R16_UNORM,2,1};
    case 0x823A: return (Storage){VK_FORMAT_R16G16_UNORM,4,1};
    case 0x8D76: return (Storage){VK_FORMAT_R16G16B16A16_UNORM,8,1};
    case 0x8F94: return (Storage){VK_FORMAT_R8_SNORM,1,1};
    case 0x8F95: return (Storage){VK_FORMAT_R8G8_SNORM,2,1};
    case 0x8F97: return (Storage){VK_FORMAT_R8G8B8A8_SNORM,4,1};
    case 0x8F98: return (Storage){VK_FORMAT_R16_SNORM,2,1};
    case 0x8F99: return (Storage){VK_FORMAT_R16G16_SNORM,4,1};
    case 0x8F9B: return (Storage){VK_FORMAT_R16G16B16A16_SNORM,8,1};
    case 0x8D62: return (Storage){VK_FORMAT_B5G6R5_UNORM_PACK16,2,1};
    case 0x8057: return (Storage){VK_FORMAT_A1R5G5B5_UNORM_PACK16,2,1};
    case 0x8056: return (Storage){VK_FORMAT_B4G4R4A4_UNORM_PACK16,2,1};
    case 0x8059: return (Storage){VK_FORMAT_A2B10G10R10_UNORM_PACK32,4,1};
    case 0x8C3A: return (Storage){VK_FORMAT_B10G11R11_UFLOAT_PACK32,4,1};
    case 0x81A5: return (Storage){VK_FORMAT_D16_UNORM,2,1};
    case 0x8CAC: return (Storage){VK_FORMAT_D32_SFLOAT,4,1};
    case 0x88F0: return (Storage){packedDepth,4,1};
    case 0x8CAD: return (Storage){VK_FORMAT_D32_SFLOAT_S8_UINT,8,1};
    case 0x83F1: return (Storage){VK_FORMAT_BC1_RGBA_UNORM_BLOCK,8,4};
    case 0x8C4D: return (Storage){VK_FORMAT_BC1_RGBA_SRGB_BLOCK,8,4};
    case 0x83F2: return (Storage){VK_FORMAT_BC2_UNORM_BLOCK,16,4};
    case 0x8C4E: return (Storage){VK_FORMAT_BC2_SRGB_BLOCK,16,4};
    case 0x83F3: return (Storage){VK_FORMAT_BC3_UNORM_BLOCK,16,4};
    case 0x8C4F: return (Storage){VK_FORMAT_BC3_SRGB_BLOCK,16,4};
    case 0x8DBB: return (Storage){VK_FORMAT_BC4_UNORM_BLOCK,8,4};
    case 0x8DBC: return (Storage){VK_FORMAT_BC4_SNORM_BLOCK,8,4};
    case 0x8DBD: return (Storage){VK_FORMAT_BC5_UNORM_BLOCK,16,4};
    case 0x8DBE: return (Storage){VK_FORMAT_BC5_SNORM_BLOCK,16,4};
    default: return (Storage){0};
    }
}

#include "gx2_bc.h"

typedef struct View {
    VkImageView handle;
    VkComponentMapping mapping;
    VkImageViewType type;
    U layer;
    bool render;
    struct View *next;
} View;
typedef struct {
    VkImage image;
    VkImageView view;
    VkDeviceMemory memory;
    VkFormat format, sampled;
    VkImageAspectFlags aspect;
    VkImageLayout layout;
    VkFormatFeatureFlags features;
    U target, width, height, layers, levels, bytes, block, internal;
    B *blocks;
    View *views;
} Image;
typedef struct { U color[8], slice[8], depth, depthSlice; } Framebuffer;
typedef struct {
    U min, mag, s, t, r, compare;
    float aniso;
    VkSampler handle[2][2];
} Sampler;
static Image images[MAX_IMAGES], fallback[VK_IMAGE_VIEW_TYPE_2D_ARRAY+1][2];
static Framebuffer fb[MAX_FBO];
static Sampler samplers[MAX_SAMPLERS];
static U framebuffer, units[MAX_UNITS], filters[MAX_UNITS], samplerCount, nextImage = 1, nextFbo = 1;
static VkComponentMapping mappings[MAX_UNITS];
static VkImageViewType imageType(const Image *t)
{
    switch (t->target) {
    case 0x806F: return VK_IMAGE_VIEW_TYPE_3D;
    case 0x8C1A: return VK_IMAGE_VIEW_TYPE_2D_ARRAY;
    case 0x8513: return VK_IMAGE_VIEW_TYPE_CUBE;
    default: return VK_IMAGE_VIEW_TYPE_2D;
    }
}

static size_t bcSliceBytes(const Image *t,U level)
{
    return (size_t)(((t->width>>level)+3)/4)*(((t->height>>level)+3)/4)*t->bytes;
}

static size_t bcLevelOffset(const Image *t,U level)
{
    size_t offset = 0;
    for (U i = 0; i < level; ++i) offset += t->layers*bcSliceBytes(t,i);
    return offset;
}

static U arraySize(Image *t) { return t->target == 0x806F ? 1 : t->layers; }

// Share device allocations across the many small guest textures. These have
// the same lifetime as the managed surface cache. Resizeable window images
// and images requiring a dedicated allocation keep independent ownership.
typedef struct Page {
    VkDeviceMemory allocation;
    VkDeviceSize used, size;
    U types;
    struct Page *next;
} Page;
static Page *pages;
static void bindImage(Image *t)
{
    VkMemoryDedicatedRequirements dedicated = { .sType = VK_STRUCTURE_TYPE_MEMORY_DEDICATED_REQUIREMENTS };
    VkMemoryRequirements2 req = { .sType = VK_STRUCTURE_TYPE_MEMORY_REQUIREMENTS_2, .pNext = &dedicated };
    VkImageMemoryRequirementsInfo2 info = { .sType = VK_STRUCTURE_TYPE_IMAGE_MEMORY_REQUIREMENTS_INFO_2, .image = t->image };
    vkGetImageMemoryRequirements2(device,&info,&req);
    VkMemoryRequirements r = req.memoryRequirements;
    if (!t->target || dedicated.requiresDedicatedAllocation) {
        U i = 0;
        while (i < memory.memoryTypeCount && (!(r.memoryTypeBits & (1u<<i)) ||
               !(memory.memoryTypes[i].propertyFlags & VK_MEMORY_PROPERTY_DEVICE_LOCAL_BIT))) ++i;
        REQUIRE(i < memory.memoryTypeCount);
        VkMemoryDedicatedAllocateInfo image = { .sType = VK_STRUCTURE_TYPE_MEMORY_DEDICATED_ALLOCATE_INFO, .image = t->image };
        VkMemoryAllocateInfo alloc = { .sType = VK_STRUCTURE_TYPE_MEMORY_ALLOCATE_INFO, .pNext = &image,
            .allocationSize = r.size, .memoryTypeIndex = i };
        VK(vkAllocateMemory(device,&alloc,NULL,&t->memory));
        VK(vkBindImageMemory(device,t->image,t->memory,0));
        return;
    }
    for (Page *p = pages; p; p = p->next) {
        VkDeviceSize offset = (p->used+r.alignment-1) & ~(r.alignment-1);
        if (p->types != r.memoryTypeBits || offset+r.size > p->size) continue;
        VK(vkBindImageMemory(device,t->image,p->allocation,offset));
        p->used = offset+r.size;
        return;
    }
    Page *page = calloc(1,sizeof *page);
    REQUIRE(page);
    page->next = pages;
    pages = page;
    page->types = r.memoryTypeBits;
    page->used = r.size;
    if (r.size < 32*1024*1024) r.size = 32*1024*1024;
    page->size = r.size;
    allocate(r,VK_MEMORY_PROPERTY_DEVICE_LOCAL_BIT,&page->allocation);
    READY();
    VK(vkBindImageMemory(device,t->image,page->allocation,0));
}

static void destroy(Image *t)
{
    while (t->views) {
        View *v = t->views;
        t->views = v->next;
        vkDestroyImageView(device,v->handle,NULL);
        free(v);
    }
    vkDestroyImage(device,t->image,NULL);
    vkFreeMemory(device,t->memory,NULL);
    free(t->blocks);
    memset(t,0,sizeof *t);
}
static void closeImages(void)
{
    for (U i = 0; i < nextImage; ++i) destroy(images+i);
    for (U i = 0; i <= VK_IMAGE_VIEW_TYPE_2D_ARRAY; ++i)
        for (U j = 0; j < 2; ++j) destroy(&fallback[i][j]);
    for (U i = 0; i <= samplerCount; ++i)
        for (U j = 0; j < 2; ++j) for (U k = 0; k < 2; ++k)
            vkDestroySampler(device,samplers[i].handle[j][k],NULL);
    while (pages) {
        Page *p = pages;
        pages = p->next;
        vkFreeMemory(device,p->allocation,NULL);
        free(p);
    }
}

static VkImageView imageView(Image *t, VkImageViewType type, U layer, bool render, VkComponentMapping mapping)
{
    if (error[0]) return VK_NULL_HANDLE;
    if (!t->image || layer >= t->layers) { fault("Invalid GX2 surface slice",layer); return VK_NULL_HANDLE; }
    for (View *v = t->views; v; v = v->next)
        if (v->type == type && v->render == render && v->layer == layer &&
            !memcmp(&v->mapping,&mapping,sizeof mapping)) return v->handle;
    View *v = calloc(1,sizeof *v);
    if (!v) { fault("GX2 view allocation",0); return VK_NULL_HANDLE; }
    v->next = t->views;
    t->views = v;
    v->type = type;
    v->render = render;
    v->mapping = mapping;
    v->layer = layer;
    VkImageAspectFlags aspect = t->aspect;
    if (!render) aspect &= ~VK_IMAGE_ASPECT_STENCIL_BIT;
    U count = type == VK_IMAGE_VIEW_TYPE_2D ? 1 : arraySize(t);
    VkImageViewCreateInfo view = { .sType = VK_STRUCTURE_TYPE_IMAGE_VIEW_CREATE_INFO,
        .image = t->image, .viewType = type, .format = render ? t->format : t->sampled, .components = mapping,
        .subresourceRange = {aspect,0,render ? 1 : t->levels,layer,count} };
    VkResult result = vkCreateImageView(device,&view,NULL,&v->handle);
    if (result) fault("vkCreateImageView",result);
    return v->handle;
}
static VkImageView attachmentView(Image *t,U slice)
{
    return imageView(t,VK_IMAGE_VIEW_TYPE_2D,slice,true,(VkComponentMapping){0});
}

static void createImage(Image *t,VkFormat format,U w,U h)
{
    REQUIRE(w && h && t->layers && !t->image && format);
    if (!t->levels) t->levels = 1;
    if (t == images) { t->bytes = 4; t->block = 1; }
    bool depth = format == VK_FORMAT_D16_UNORM || format == VK_FORMAT_D32_SFLOAT ||
        format == VK_FORMAT_D24_UNORM_S8_UINT || format == VK_FORMAT_D32_SFLOAT_S8_UINT;
    t->aspect = depth ? VK_IMAGE_ASPECT_DEPTH_BIT : VK_IMAGE_ASPECT_COLOR_BIT;
    if (format == VK_FORMAT_D24_UNORM_S8_UINT || format == VK_FORMAT_D32_SFLOAT_S8_UINT)
        t->aspect |= VK_IMAGE_ASPECT_STENCIL_BIT;
    t->width = w; t->height = h; t->format = format;
    t->sampled = t->internal == 0x8C43 ? VK_FORMAT_R8G8B8A8_SRGB : format;
    VkFormatProperties p;
    vkGetPhysicalDeviceFormatProperties(gpu,format,&p);
    t->features = p.optimalTilingFeatures;
    REQUIRE(t->features & VK_FORMAT_FEATURE_SAMPLED_IMAGE_BIT);
    bool volume = t->target == 0x806F;
    VkImageCreateFlags flags = volume ? VK_IMAGE_CREATE_2D_ARRAY_COMPATIBLE_BIT : 0;
    if (t->target == 0x8513) flags |= VK_IMAGE_CREATE_CUBE_COMPATIBLE_BIT;
    if (t->sampled != format) flags |= VK_IMAGE_CREATE_MUTABLE_FORMAT_BIT;
    VkImageUsageFlags usage = VK_IMAGE_USAGE_TRANSFER_SRC_BIT | VK_IMAGE_USAGE_TRANSFER_DST_BIT | VK_IMAGE_USAGE_SAMPLED_BIT;
    if (depth) usage |= VK_IMAGE_USAGE_DEPTH_STENCIL_ATTACHMENT_BIT;
    else if (t->features & VK_FORMAT_FEATURE_COLOR_ATTACHMENT_BIT) usage |= VK_IMAGE_USAGE_COLOR_ATTACHMENT_BIT;
    VkImageCreateInfo info = { .sType = VK_STRUCTURE_TYPE_IMAGE_CREATE_INFO, .flags = flags,
        .imageType = volume ? VK_IMAGE_TYPE_3D : VK_IMAGE_TYPE_2D, .format = format, .extent = {w,h,volume ? t->layers : 1},
        .mipLevels = t->levels, .arrayLayers = arraySize(t), .samples = VK_SAMPLE_COUNT_1_BIT, .usage = usage };
    VK(vkCreateImage(device,&info,NULL,&t->image));
    bindImage(t);
    READY();
    t->view = imageView(t,imageType(t),0,false,(VkComponentMapping){0});
}

static void transition(Image *t,VkImageLayout layout)
{
    // Already-readable textures can be bound during a draw pass. Barriers and
    // transfer commands, even consecutive reads of the same image, must be outside it.
    if (layout == t->layout && layout == VK_IMAGE_LAYOUT_SHADER_READ_ONLY_OPTIMAL) return;
    endRendering();
    if (layout == t->layout && layout == VK_IMAGE_LAYOUT_TRANSFER_SRC_OPTIMAL) return;
    VkImageMemoryBarrier b = { .sType = VK_STRUCTURE_TYPE_IMAGE_MEMORY_BARRIER, .oldLayout = t->layout,
        .newLayout = layout, .srcQueueFamilyIndex = VK_QUEUE_FAMILY_IGNORED, .dstQueueFamilyIndex = VK_QUEUE_FAMILY_IGNORED,
        .image = t->image, .subresourceRange = {t->aspect,0,t->levels,0,VK_REMAINING_ARRAY_LAYERS},
        .srcAccessMask = t->layout == VK_IMAGE_LAYOUT_UNDEFINED ? 0 : VK_ACCESS_MEMORY_WRITE_BIT,
        .dstAccessMask = VK_ACCESS_MEMORY_READ_BIT | VK_ACCESS_MEMORY_WRITE_BIT };
    vkCmdPipelineBarrier(cmd,VK_PIPELINE_STAGE_ALL_COMMANDS_BIT,VK_PIPELINE_STAGE_ALL_COMMANDS_BIT,
        0,0,NULL,0,NULL,1,&b);
    t->layout = layout;
}

API void boomCreateTextures(U type,int count,U *out)
{
    REQUIRE(count == 1 && nextImage < MAX_IMAGES);
    images[nextImage].target = type;
    *out = nextImage++;
}
API void boomTextureStorage3D(U id,int levels,U format,int w,int h,int layers)
{
    REQUIRE(id && id < nextImage && levels > 0 && levels <= 31 && layers > 0 && w > 0 && h > 0);
    Image *t = images+id;
    REQUIRE(levels == 1 || (t->target == 0x8513 && w == h && (w >> (levels-1))));
    t->levels = levels;
    Storage desc = storage(format);
    t->bytes = desc.bytes;
    t->block = desc.block;
    t->internal = format;
    t->layers = layers;
    bool decode = !nativeBC && desc.block == 4;
    createImage(t,decode ? bcDecodedFormat(desc.format) : desc.format,w,h);
    READY();
    if (decode) {
        // A compressed readback must preserve the exact guest representation.
        t->blocks = calloc(1,bcLevelOffset(t,t->levels));
        REQUIRE(t->blocks);
    }
}
API int boomSupportsCubeMips(void) { return 1; }

API void boomTextureStorage2D(U id,int levels,U format,int w,int h)
{
    REQUIRE(id && id < nextImage);
    boomTextureStorage3D(id,levels,format,w,h,images[id].target == 0x8513 ? 6 : 1);
}

#include "gx2_image_sampling.h"
#include "gx2_image_transfer.h"
#include "gx2_image_targets.h"
