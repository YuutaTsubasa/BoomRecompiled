// Headless test for Boom.Tests synthetic pairs or one local PICA replay.
#include <vulkan/vulkan.h>
#include <stdbool.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>

enum { WIDTH = 64, HEIGHT = 48, LEFT = 3, TOP = 5, RIGHT = 59, BOTTOM = 41 };
static const unsigned char texels[4][4] = {
    { 230, 17, 65, 255 }, { 15, 209, 72, 192 },
    { 28, 74, 243, 128 }, { 245, 170, 9, 127 }
};

typedef struct {
    VkBuffer handle;
    VkDeviceMemory memory;
    VkDeviceSize size;
} Buffer;

typedef struct {
    VkImage handle;
    VkDeviceMemory memory;
    VkImageView view;
} Image;

static VkInstance instance;
static VkPhysicalDevice gpu;
static VkDevice device;
static VkQueue queue;
static VkCommandPool pool;
static VkCommandBuffer cmd;
static VkDescriptorPool descriptors;
static VkDescriptorSetLayout layouts[3];
static VkDescriptorSet sets[3];
static VkPipelineLayout pipelineLayout;
static VkRenderPass pass;
static VkFramebuffer framebuffer;
static VkPipeline pipeline;
static Buffer vertices, vsParams, psParams, lights, readback;
static bool lit;
static Image target;
enum { MAX_TEXTURES = 3, MAX_SAMPLED = MAX_TEXTURES + 1, LUT_UNIT = 4, LUT_WIDTH = 256, LUT_ROWS = 24 };
typedef struct {
    uint32_t unit, width, height, params, border;
    Buffer upload;
    Image image;
    VkSampler sampler;
} Texture;
static Texture textures[MAX_SAMPLED];
static uint32_t textureCount;
static const VkImageSubresourceRange color = { VK_IMAGE_ASPECT_COLOR_BIT, 0, 1, 0, 1 };
static const VkImageSubresourceRange depthStencil = {
    VK_IMAGE_ASPECT_DEPTH_BIT | VK_IMAGE_ASPECT_STENCIL_BIT, 0, 1, 0, 1
};
static uint32_t targetWidth = WIDTH, targetHeight = HEIGHT, vertexCount = 3;
static VkPrimitiveTopology topology = VK_PRIMITIVE_TOPOLOGY_TRIANGLE_LIST;
static unsigned char *reference;

typedef struct {
    int32_t x, y, width, height;
    int32_t left, top, clipWidth, clipHeight;
    uint32_t mask, blend, factors, constant;
} Raster;

enum { MAX_DRAWS = 8 };
static uint32_t step, drawCount;
static bool sequence, lcd, withTransfer;
static bool transition, sawUnlitChange;
static unsigned char *priorColor, *priorReference;
static Raster states[MAX_DRAWS];
static const Raster *state;
static Buffer initial;

static FILE *drawFile(const char *name)
{
    char path[64];
    if (sequence) snprintf(path, sizeof(path), "draw-%u/%s", step + 1, name);
    else snprintf(path, sizeof(path), "%s%s", step ? "second/" : "", name);
    return fopen(path, "rb");
}

static void fail(const char *message)
{
    fprintf(stderr, "%s\n", message);
    exit(EXIT_FAILURE);
}

static void check(VkResult result, const char *operation)
{
    if (result == VK_SUCCESS) return;
    fprintf(stderr, "%s returned %d\n", operation, (int)result);
    exit(EXIT_FAILURE);
}
#define VK(call) check((call), #call)

static uint32_t selectDevice(void)
{
    uint32_t count = 0;
    VK(vkEnumeratePhysicalDevices(instance, &count, NULL));
    if (!count) fail("No Vulkan device");
    VkPhysicalDevice *devices = calloc(count, sizeof(*devices));
    if (!devices) fail("Device list allocation failed");
    VK(vkEnumeratePhysicalDevices(instance, &count, devices));
    for (uint32_t i = 0; i < count; ++i) {
        uint32_t n = 0;
        vkGetPhysicalDeviceQueueFamilyProperties(devices[i], &n, NULL);
        VkQueueFamilyProperties *families = calloc(n, sizeof(*families));
        if (!families) fail("Queue list allocation failed");
        vkGetPhysicalDeviceQueueFamilyProperties(devices[i], &n, families);
        for (uint32_t j = 0; j < n; ++j) {
            if (!(families[j].queueFlags & VK_QUEUE_GRAPHICS_BIT)) continue;
            if (withTransfer && !(families[j].queueFlags & VK_QUEUE_COMPUTE_BIT)) continue;
            gpu = devices[i];
            free(families);
            free(devices);
            return j;
        }
        free(families);
    }
    fail(withTransfer ? "No Vulkan queue supporting graphics and compute" : "No Vulkan graphics queue");
    return 0;
}

static bool lastVertex;

static bool supportsLastVertex(VkPhysicalDeviceProvokingVertexFeaturesEXT *features)
{
    uint32_t count = 0;
    VK(vkEnumerateDeviceExtensionProperties(gpu, NULL, &count, NULL));
    if (!count) return false;
    VkExtensionProperties *extensions = calloc(count, sizeof(*extensions));
    if (!extensions) fail("Extension list allocation failed");
    VK(vkEnumerateDeviceExtensionProperties(gpu, NULL, &count, extensions));
    bool found = false;
    for (uint32_t i = 0; i < count; ++i)
        if (!strcmp(extensions[i].extensionName, VK_EXT_PROVOKING_VERTEX_EXTENSION_NAME)) found = true;
    free(extensions);
    if (!found) return false;
    VkPhysicalDeviceFeatures2 query = {
        .sType = VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_FEATURES_2, .pNext = features
    };
    PFN_vkGetPhysicalDeviceFeatures2 getFeatures =
        (PFN_vkGetPhysicalDeviceFeatures2)vkGetInstanceProcAddr(instance, "vkGetPhysicalDeviceFeatures2");
    if (!getFeatures) return false;
    getFeatures(gpu, &query);
    return features->provokingVertexLast;
}

static void init(bool depth)
{
    VkApplicationInfo app = { .sType = VK_STRUCTURE_TYPE_APPLICATION_INFO, .apiVersion = VK_API_VERSION_1_0 };
    if (depth) {
        PFN_vkEnumerateInstanceVersion version =
            (PFN_vkEnumerateInstanceVersion)vkGetInstanceProcAddr(NULL, "vkEnumerateInstanceVersion");
        uint32_t supported;
        if (version && version(&supported) == VK_SUCCESS && supported >= VK_API_VERSION_1_1)
            app.apiVersion = VK_API_VERSION_1_1;
    }
    VkInstanceCreateInfo ic = { .sType = VK_STRUCTURE_TYPE_INSTANCE_CREATE_INFO, .pApplicationInfo = &app };
    VK(vkCreateInstance(&ic, NULL, &instance));
    uint32_t family = selectDevice();
    VkPhysicalDeviceProperties props;
    vkGetPhysicalDeviceProperties(gpu, &props);
    printf("Vulkan device: %s\n", props.deviceName);
    float priority = 0;
    VkDeviceQueueCreateInfo qc = {
        .sType = VK_STRUCTURE_TYPE_DEVICE_QUEUE_CREATE_INFO, .queueFamilyIndex = family,
        .queueCount = 1, .pQueuePriorities = &priority
    };
    VkDeviceCreateInfo dc = {
        .sType = VK_STRUCTURE_TYPE_DEVICE_CREATE_INFO, .queueCreateInfoCount = 1, .pQueueCreateInfos = &qc
    };
    // Matching OpenGL's vertex convention also affects interpolation rounding on Mesa.
    const char *extension = VK_EXT_PROVOKING_VERTEX_EXTENSION_NAME;
    VkPhysicalDeviceProvokingVertexFeaturesEXT features = {
        .sType = VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_PROVOKING_VERTEX_FEATURES_EXT
    };
    lastVertex = app.apiVersion >= VK_API_VERSION_1_1 && props.apiVersion >= VK_API_VERSION_1_1 &&
        supportsLastVertex(&features);
    if (lastVertex) {
        features.transformFeedbackPreservesProvokingVertex = VK_FALSE;
        dc.pNext = &features;
        dc.enabledExtensionCount = 1;
        dc.ppEnabledExtensionNames = &extension;
    }
    if (depth) printf("Provoking vertex: %s\n", lastVertex ? "last" : "first (fallback)");
    VK(vkCreateDevice(gpu, &dc, NULL, &device));
    vkGetDeviceQueue(device, family, 0, &queue);
    VkCommandPoolCreateInfo pc = { .sType = VK_STRUCTURE_TYPE_COMMAND_POOL_CREATE_INFO, .queueFamilyIndex = family };
    VK(vkCreateCommandPool(device, &pc, NULL, &pool));
    VkCommandBufferAllocateInfo ac = {
        .sType = VK_STRUCTURE_TYPE_COMMAND_BUFFER_ALLOCATE_INFO, .commandPool = pool,
        .level = VK_COMMAND_BUFFER_LEVEL_PRIMARY, .commandBufferCount = 1
    };
    VK(vkAllocateCommandBuffers(device, &ac, &cmd));
}

static VkDeviceMemory allocate(VkMemoryRequirements req, VkMemoryPropertyFlags flags)
{
    VkPhysicalDeviceMemoryProperties props;
    vkGetPhysicalDeviceMemoryProperties(gpu, &props);
    for (uint32_t i = 0; i < props.memoryTypeCount; ++i) {
        if (!(req.memoryTypeBits & (1u << i))) continue;
        if ((props.memoryTypes[i].propertyFlags & flags) != flags) continue;
        VkMemoryAllocateInfo info = {
            .sType = VK_STRUCTURE_TYPE_MEMORY_ALLOCATE_INFO, .allocationSize = req.size, .memoryTypeIndex = i
        };
        VkDeviceMemory memory;
        VK(vkAllocateMemory(device, &info, NULL, &memory));
        return memory;
    }
    fail("No compatible memory type");
    return VK_NULL_HANDLE;
}

static Buffer buffer(VkBufferUsageFlags usage, size_t bytes, const void *data)
{
    Buffer b = { .size = bytes };
    VkBufferCreateInfo info = { .sType = VK_STRUCTURE_TYPE_BUFFER_CREATE_INFO, .size = bytes, .usage = usage };
    VK(vkCreateBuffer(device, &info, NULL, &b.handle));
    VkMemoryRequirements req;
    vkGetBufferMemoryRequirements(device, b.handle, &req);
    b.memory = allocate(req, VK_MEMORY_PROPERTY_HOST_VISIBLE_BIT | VK_MEMORY_PROPERTY_HOST_COHERENT_BIT);
    VK(vkBindBufferMemory(device, b.handle, b.memory, 0));
    if (data) {
        void *mapped;
        VK(vkMapMemory(device, b.memory, 0, bytes, 0, &mapped));
        memcpy(mapped, data, bytes);
        vkUnmapMemory(device, b.memory);
    }
    return b;
}

static Image image(uint32_t width, uint32_t height, VkFormat format, VkImageUsageFlags usage)
{
    bool depth = (usage & VK_IMAGE_USAGE_DEPTH_STENCIL_ATTACHMENT_BIT) != 0;
    Image im;
    VkImageCreateInfo info = {
        .sType = VK_STRUCTURE_TYPE_IMAGE_CREATE_INFO, .imageType = VK_IMAGE_TYPE_2D,
        .format = format, .extent = { width, height, 1 },
        .mipLevels = 1, .arrayLayers = 1, .samples = VK_SAMPLE_COUNT_1_BIT,
        .tiling = VK_IMAGE_TILING_OPTIMAL, .usage = usage
    };
    VK(vkCreateImage(device, &info, NULL, &im.handle));
    VkMemoryRequirements req;
    vkGetImageMemoryRequirements(device, im.handle, &req);
    im.memory = allocate(req, VK_MEMORY_PROPERTY_DEVICE_LOCAL_BIT);
    VK(vkBindImageMemory(device, im.handle, im.memory, 0));
    VkImageViewCreateInfo vc = {
        .sType = VK_STRUCTURE_TYPE_IMAGE_VIEW_CREATE_INFO, .image = im.handle,
        .viewType = VK_IMAGE_VIEW_TYPE_2D, .format = info.format, .subresourceRange = depth ? depthStencil : color
    };
    VK(vkCreateImageView(device, &vc, NULL, &im.view));
    return im;
}

static void synthetic(bool pica)
{
    // One oversized triangle, with (0,0) at the top left of a positive-height viewport.
    const float triangle[3][8] = {
        { -1,-1,0,1, 0,0,0,0 }, { 3,-1,0,1, 2,0,0,0 }, { -1,3,0,1, 0,2,0,0 }
    };
    if (pica) {
        float attributes[3][16][4] = {0};
        for (int i = 0; i < 3; ++i) memcpy(attributes[i], triangle[i], sizeof(triangle[i]));
        float vs[102][4] = {0}, fs[9][4] = {0};
        vs[101][0] = 1;    // projection.x after c[96], ints[4] and misc
        fs[7][0] = 127;    // alphaRef.x after konst[6] and bufferInit
        vertices = buffer(VK_BUFFER_USAGE_STORAGE_BUFFER_BIT, sizeof(attributes), attributes);
        vsParams = buffer(VK_BUFFER_USAGE_UNIFORM_BUFFER_BIT, sizeof(vs), vs);
        psParams = buffer(VK_BUFFER_USAGE_UNIFORM_BUFFER_BIT, sizeof(fs), fs);
    } else {
        int32_t fetch[32] = { sizeof(triangle[0]) };
        struct { int32_t function; float ref; float pad[2]; } alpha = { 4, 0.5f, {0,0} };
        vertices = buffer(VK_BUFFER_USAGE_STORAGE_BUFFER_BIT, sizeof(triangle), triangle);
        vsParams = buffer(VK_BUFFER_USAGE_STORAGE_BUFFER_BIT, sizeof(fetch), fetch);
        psParams = buffer(VK_BUFFER_USAGE_UNIFORM_BUFFER_BIT, sizeof(alpha), &alpha);
    }
    textureCount = 1;
    textures[0] = (Texture){ .width = 2, .height = 2, .params = 0x2200,
        .upload = buffer(VK_BUFFER_USAGE_TRANSFER_SRC_BIT, sizeof(texels), texels) };
}

static void *readBytes(FILE *file, size_t size)
{
    void *data = malloc(size);
    if (!data || fread(data, 1, size, file) != size) fail("Could not read replay payload");
    return data;
}

static Buffer readBuffer(FILE *file, VkBufferUsageFlags usage, size_t size)
{
    void *data = readBytes(file, size);
    Buffer result = buffer(usage, size, data);
    free(data);
    return result;
}

static VkSamplerAddressMode wrap(uint32_t mode)
{
    switch (mode & 7) {
    case 1: case 5: return VK_SAMPLER_ADDRESS_MODE_CLAMP_TO_BORDER;
    case 2: case 6: case 7: return VK_SAMPLER_ADDRESS_MODE_REPEAT;
    case 3: return VK_SAMPLER_ADDRESS_MODE_MIRRORED_REPEAT;
    default: return VK_SAMPLER_ADDRESS_MODE_CLAMP_TO_EDGE;
    }
}

static void readTextures(FILE *file, const uint32_t *header, bool multi)
{
    textureCount = multi ? header[3] : 1;
    if (!textureCount || textureCount > MAX_TEXTURES || (multi && (header[4] || header[7])))
        fail("Invalid texture header");
    if (!multi && (header[7] & ~6u)) fail("Invalid filter flags");
    uint32_t used = 0;
    for (uint32_t i = 0; i < textureCount; ++i) {
        uint32_t fields[5] = { 0, header[3], header[4], header[7], 0 };
        if (multi && fread(fields, sizeof(fields), 1, file) != 1) fail("Missing texture state");
        Texture *t = &textures[i];
        *t = (Texture){ .unit = fields[0], .width = fields[1], .height = fields[2],
            .params = fields[3], .border = fields[4] };
        if (t->unit >= MAX_TEXTURES || (used & (1u << t->unit))) fail("Invalid texture unit");
        used |= 1u << t->unit;
        if (!t->width || !t->height || t->width > 1024 || t->height > 1024 || (t->params & ~0x7706u))
            fail("Invalid texture dimensions or parameters");
        if ((wrap(t->params >> 12) == VK_SAMPLER_ADDRESS_MODE_CLAMP_TO_BORDER ||
             wrap(t->params >> 8) == VK_SAMPLER_ADDRESS_MODE_CLAMP_TO_BORDER) &&
            t->border && t->border != 0xff000000u && t->border != 0xffffffffu) fail("Unsupported border color");
        t->upload = readBuffer(file, VK_BUFFER_USAGE_TRANSFER_SRC_BIT, t->width * t->height * 4);
    }
}

static void readLighting(FILE *file)
{
    // Eight lights with seven vec4 parameters each, then one global ambient vec4.
    lights = readBuffer(file, VK_BUFFER_USAGE_UNIFORM_BUFFER_BIT, (8 * 7 + 1) * 16);
    textures[textureCount++] = (Texture){
        .unit = LUT_UNIT, .width = LUT_WIDTH, .height = LUT_ROWS,
        .upload = readBuffer(file, VK_BUFFER_USAGE_TRANSFER_SRC_BIT, LUT_WIDTH * LUT_ROWS * 2 * sizeof(float))
    };
}

static void replay(void)
{
    // PIC2 replaces PIC1's texture dimensions and filters with a count and per-unit records.
    FILE *file = drawFile("draw.bin");
    uint32_t header[8];
    if (!file || fread(header, 1, sizeof(header), file) != sizeof(header)) fail("Missing draw header");
    lit = !memcmp(header, "PIC3", 4);
    bool perUnit = lit || !memcmp(header, "PIC2", 4);
    if (!perUnit && memcmp(header, "PIC1", 4)) fail("Expected PIC1, PIC2 or PIC3 draw.bin");
    if (step && (targetWidth != header[1] || targetHeight != header[2])) fail("Replay targets differ");
    targetWidth = header[1];
    targetHeight = header[2];
    vertexCount = header[6];
    if (!targetWidth || !targetHeight || targetWidth > 2048 || targetHeight > 2048 ||
        vertexCount < 3 || vertexCount > 65536) fail("Invalid draw dimensions");
    switch (header[5]) {
    case 4: topology = VK_PRIMITIVE_TOPOLOGY_TRIANGLE_LIST; break;
    case 5: topology = VK_PRIMITIVE_TOPOLOGY_TRIANGLE_STRIP; break;
    case 6: topology = VK_PRIMITIVE_TOPOLOGY_TRIANGLE_FAN; break;
    default: fail("Unsupported draw primitive");
    }
    vertices = readBuffer(file, VK_BUFFER_USAGE_STORAGE_BUFFER_BIT, vertexCount * 16 * 16);
    vsParams = readBuffer(file, VK_BUFFER_USAGE_UNIFORM_BUFFER_BIT, 102 * 16);
    psParams = readBuffer(file, VK_BUFFER_USAGE_UNIFORM_BUFFER_BIT, 9 * 16);
    readTextures(file, header, perUnit);
    if (lit) readLighting(file);
    reference = readBytes(file, targetWidth * targetHeight * 4);
    if (fgetc(file) != EOF || ferror(file)) fail("Unexpected data after reference image");
    fclose(file);
}

#include "depth.h"

static void readStates(void)
{
    _Static_assert(sizeof(Raster) == 48, "Unexpected raster layout");
    FILE *file = fopen(sequence ? "sequence.bin" : "pair.bin", "rb");
    char magic[4];
    if (!file || fread(magic, 1, 4, file) != 4) fail("Missing raster header");
    bool lightStart = sequence && !memcmp(magic, "PLS1", 4);
    if (transition && !lightStart) fail("Expected a lighting sequence");
    if (lightStart && !lit) fail("Expected a lit first draw");
    if (!lightStart && memcmp(magic, sequence ? "PSQ1" : "PRC1", 4)) fail("Invalid raster header");
    uint32_t minimum = transition ? 2u : lightStart ? 1u : 3u;
    if (sequence && (fread(&drawCount, sizeof(drawCount), 1, file) != 1 || drawCount < minimum || drawCount > MAX_DRAWS))
        fail("Invalid sequence length");
    if (fread(states, sizeof(Raster), drawCount, file) != drawCount) fail("Missing raster states");
    for (uint32_t i = 0; i < drawCount; ++i) {
        const Raster *r = &states[i];
        if (r->width <= 0 || r->width > 4096 || r->height <= 0 || r->height > 4096 ||
            r->x < -1024 || r->x > 1024 || r->y < -1024 || r->y > 1024 ||
            r->left < 0 || r->left > 2048 || r->top < 0 || r->top > 2048 ||
            r->clipWidth < 0 || r->clipWidth > 2048 || r->clipHeight < 0 || r->clipHeight > 2048 ||
            !r->mask || r->mask > 15 || r->blend > 1) fail("Invalid raster state");
    }
    initial = readBuffer(file, VK_BUFFER_USAGE_TRANSFER_SRC_BIT, targetWidth * targetHeight * 4);
    if (sequence) readDepth(file);
    if (fgetc(file) != EOF || ferror(file)) fail("Unexpected data after replay states");
    fclose(file);
    if (withDepth && !sequence) {
        file = fopen("depth.bin", "rb");
        if (!file || fread(magic, 1, 4, file) != 4 || memcmp(magic, "PDS1", 4)) fail("Expected PDS1 depth states");
        readDepth(file);
        if (fgetc(file) != EOF || ferror(file)) fail("Unexpected data after depth references");
        fclose(file);
    }
}

static void resources(void)
{
    if (!step) {
        readback = buffer(VK_BUFFER_USAGE_TRANSFER_DST_BIT, targetWidth * targetHeight * 4, NULL);
        target = image(targetWidth, targetHeight, VK_FORMAT_R8G8B8A8_UNORM, VK_IMAGE_USAGE_COLOR_ATTACHMENT_BIT |
            VK_IMAGE_USAGE_TRANSFER_SRC_BIT | VK_IMAGE_USAGE_TRANSFER_DST_BIT);
    }
    for (uint32_t i = 0; i < textureCount; ++i) {
        Texture *t = &textures[i];
        VkFormat format = t->unit == LUT_UNIT ? VK_FORMAT_R32G32_SFLOAT : VK_FORMAT_R8G8B8A8_UNORM;
        VkImageUsageFlags usage = withTransfer ? VK_IMAGE_USAGE_STORAGE_BIT | VK_IMAGE_USAGE_TRANSFER_SRC_BIT
                                           : VK_IMAGE_USAGE_TRANSFER_DST_BIT;
        t->image = image(t->width, t->height, format, usage | VK_IMAGE_USAGE_SAMPLED_BIT);
        VkSamplerCreateInfo sc = {
            .sType = VK_STRUCTURE_TYPE_SAMPLER_CREATE_INFO,
            .magFilter = (t->params & 2) ? VK_FILTER_LINEAR : VK_FILTER_NEAREST,
            .minFilter = (t->params & 4) ? VK_FILTER_LINEAR : VK_FILTER_NEAREST,
            // Keep level zero while allowing a positive LOD to select the minification filter.
            .mipmapMode = VK_SAMPLER_MIPMAP_MODE_NEAREST, .maxLod = 0.25f,
            .addressModeU = wrap(t->params >> 12), .addressModeV = wrap(t->params >> 8),
            .borderColor = t->border == 0xffffffffu ? VK_BORDER_COLOR_FLOAT_OPAQUE_WHITE :
                t->border == 0xff000000u ? VK_BORDER_COLOR_FLOAT_OPAQUE_BLACK : VK_BORDER_COLOR_FLOAT_TRANSPARENT_BLACK
        };
        VK(vkCreateSampler(device, &sc, NULL, &t->sampler));
    }
}

static void writeBuffer(uint32_t set, VkDescriptorSetLayoutBinding binding, const Buffer *source)
{
    VkDescriptorBufferInfo info = { source->handle, 0, source->size };
    VkWriteDescriptorSet write = {
        .sType = VK_STRUCTURE_TYPE_WRITE_DESCRIPTOR_SET, .dstSet = sets[set],
        .dstBinding = binding.binding, .descriptorCount = 1,
        .descriptorType = binding.descriptorType, .pBufferInfo = &info
    };
    vkUpdateDescriptorSets(device, 1, &write, 0, NULL);
}

static void bindings(bool pica)
{
    const VkDescriptorType storage = VK_DESCRIPTOR_TYPE_STORAGE_BUFFER;
    const VkDescriptorType uniform = VK_DESCRIPTOR_TYPE_UNIFORM_BUFFER;
    const VkDescriptorType combined = VK_DESCRIPTOR_TYPE_COMBINED_IMAGE_SAMPLER;
    const VkShaderStageFlags vs = VK_SHADER_STAGE_VERTEX_BIT, fs = VK_SHADER_STAGE_FRAGMENT_BIT;
    // Only descriptors accessed by these particular test shaders are required.
    VkDescriptorSetLayoutBinding buffers[] = {
        { pica ? 0u : 40u, storage, 1, vs, NULL }, { 1, uniform, 1, vs, NULL },
        { 2, uniform, 1, fs, NULL }, { 3, uniform, 1, fs, NULL }
    };
    VkDescriptorSetLayoutBinding sampled[MAX_SAMPLED];
    for (uint32_t i = 0; i < textureCount; ++i)
        sampled[i] = (VkDescriptorSetLayoutBinding){ textures[i].unit, combined, 1, fs, NULL };
    VkDescriptorSetLayoutBinding params[] = { { 0, storage, 1, vs, NULL }, { 1, uniform, 1, fs, NULL } };
    VkDescriptorSetLayoutBinding *groups[] = { buffers, sampled, params };
    uint32_t counts[] = { pica ? 3u + lit : 1u, textureCount, pica ? 0u : 2u };
    for (int i = 0; i < 3; ++i) {
        VkDescriptorSetLayoutCreateInfo lc = {
            .sType = VK_STRUCTURE_TYPE_DESCRIPTOR_SET_LAYOUT_CREATE_INFO,
            .bindingCount = counts[i], .pBindings = groups[i]
        };
        VK(vkCreateDescriptorSetLayout(device, &lc, NULL, &layouts[i]));
    }
    VkPipelineLayoutCreateInfo pc = {
        .sType = VK_STRUCTURE_TYPE_PIPELINE_LAYOUT_CREATE_INFO, .setLayoutCount = 3, .pSetLayouts = layouts
    };
    VK(vkCreatePipelineLayout(device, &pc, NULL, &pipelineLayout));
    VkDescriptorPoolSize sizes[] = { { storage, 2 }, { uniform, 2u + lit }, { combined, textureCount } };
    VkDescriptorPoolCreateInfo dc = {
        .sType = VK_STRUCTURE_TYPE_DESCRIPTOR_POOL_CREATE_INFO, .maxSets = 3,
        .poolSizeCount = 3, .pPoolSizes = sizes
    };
    VK(vkCreateDescriptorPool(device, &dc, NULL, &descriptors));
    VkDescriptorSetAllocateInfo ac = {
        .sType = VK_STRUCTURE_TYPE_DESCRIPTOR_SET_ALLOCATE_INFO, .descriptorPool = descriptors,
        .descriptorSetCount = 3, .pSetLayouts = layouts
    };
    VK(vkAllocateDescriptorSets(device, &ac, sets));
    writeBuffer(0, buffers[0], &vertices);
    if (pica) {
        writeBuffer(0, buffers[1], &vsParams);
        writeBuffer(0, buffers[2], &psParams);
        if (lit) writeBuffer(0, buffers[3], &lights);
    } else {
        writeBuffer(2, params[0], &vsParams);
        writeBuffer(2, params[1], &psParams);
    }
    for (uint32_t i = 0; i < textureCount; ++i) {
        const Texture *t = &textures[i];
        VkDescriptorImageInfo tex = { t->sampler, t->image.view, VK_IMAGE_LAYOUT_SHADER_READ_ONLY_OPTIMAL };
        VkWriteDescriptorSet write = {
            .sType = VK_STRUCTURE_TYPE_WRITE_DESCRIPTOR_SET, .dstSet = sets[1],
            .dstBinding = t->unit, .descriptorCount = 1,
            .descriptorType = combined, .pImageInfo = &tex
        };
        vkUpdateDescriptorSets(device, 1, &write, 0, NULL);
    }
}

static void renderTarget(void)
{
    VkAttachmentDescription attachment = {
        .format = VK_FORMAT_R8G8B8A8_UNORM, .samples = VK_SAMPLE_COUNT_1_BIT,
        .loadOp = state ? VK_ATTACHMENT_LOAD_OP_LOAD : VK_ATTACHMENT_LOAD_OP_CLEAR, .storeOp = VK_ATTACHMENT_STORE_OP_STORE,
        .stencilLoadOp = VK_ATTACHMENT_LOAD_OP_DONT_CARE, .stencilStoreOp = VK_ATTACHMENT_STORE_OP_DONT_CARE,
        .initialLayout = state ? VK_IMAGE_LAYOUT_COLOR_ATTACHMENT_OPTIMAL : VK_IMAGE_LAYOUT_UNDEFINED,
        .finalLayout = VK_IMAGE_LAYOUT_TRANSFER_SRC_OPTIMAL
    };
    VkAttachmentDescription attachments[2] = { attachment, {
        .format = VK_FORMAT_D24_UNORM_S8_UINT, .samples = VK_SAMPLE_COUNT_1_BIT,
        .loadOp = VK_ATTACHMENT_LOAD_OP_LOAD, .storeOp = VK_ATTACHMENT_STORE_OP_STORE,
        .stencilLoadOp = VK_ATTACHMENT_LOAD_OP_LOAD, .stencilStoreOp = VK_ATTACHMENT_STORE_OP_STORE,
        .initialLayout = VK_IMAGE_LAYOUT_DEPTH_STENCIL_ATTACHMENT_OPTIMAL, .finalLayout = VK_IMAGE_LAYOUT_TRANSFER_SRC_OPTIMAL
    } };
    uint32_t count = withDepth ? 2 : 1;
    VkImageView views[] = { target.view, zImage.view };
    VkAttachmentReference ref = { 0, VK_IMAGE_LAYOUT_COLOR_ATTACHMENT_OPTIMAL };
    VkAttachmentReference zRef = { 1, VK_IMAGE_LAYOUT_DEPTH_STENCIL_ATTACHMENT_OPTIMAL };
    VkSubpassDescription subpass = {
        .pDepthStencilAttachment = withDepth ? &zRef : NULL,
        .pipelineBindPoint = VK_PIPELINE_BIND_POINT_GRAPHICS, .colorAttachmentCount = 1, .pColorAttachments = &ref
    };
    VkSubpassDependency transfer = {
        .srcSubpass = 0, .dstSubpass = VK_SUBPASS_EXTERNAL,
        .srcStageMask = VK_PIPELINE_STAGE_COLOR_ATTACHMENT_OUTPUT_BIT, .dstStageMask = VK_PIPELINE_STAGE_TRANSFER_BIT,
        .srcAccessMask = VK_ACCESS_COLOR_ATTACHMENT_WRITE_BIT, .dstAccessMask = VK_ACCESS_TRANSFER_READ_BIT
    };
    if (withDepth) {
        transfer.srcStageMask |= depthStages;
        transfer.srcAccessMask |= VK_ACCESS_DEPTH_STENCIL_ATTACHMENT_WRITE_BIT;
    }
    VkRenderPassCreateInfo pc = {
        .sType = VK_STRUCTURE_TYPE_RENDER_PASS_CREATE_INFO, .attachmentCount = count, .pAttachments = attachments,
        .subpassCount = 1, .pSubpasses = &subpass, .dependencyCount = 1, .pDependencies = &transfer
    };
    VK(vkCreateRenderPass(device, &pc, NULL, &pass));
    VkFramebufferCreateInfo fc = {
        .sType = VK_STRUCTURE_TYPE_FRAMEBUFFER_CREATE_INFO, .renderPass = pass,
        .attachmentCount = count, .pAttachments = views, .width = targetWidth, .height = targetHeight, .layers = 1
    };
    VK(vkCreateFramebuffer(device, &fc, NULL, &framebuffer));
}

static VkShaderModule shader(const char *path)
{
    FILE *file = drawFile(path);
    if (!file || fseek(file, 0, SEEK_END)) fail(path);
    long bytes = ftell(file);
    if (bytes <= 0 || bytes % 4) fail("Bad SPIR-V module length");
    rewind(file);
    uint32_t *words = malloc((size_t)bytes);
    if (!words || fread(words, (size_t)bytes, 1, file) != 1) fail(path);
    fclose(file);
    VkShaderModuleCreateInfo sc = {
        .sType = VK_STRUCTURE_TYPE_SHADER_MODULE_CREATE_INFO, .codeSize = (size_t)bytes, .pCode = words
    };
    VkShaderModule module;
    VK(vkCreateShaderModule(device, &sc, NULL, &module));
    free(words);
    return module;
}

static VkBlendFactor factor(uint32_t value)
{
    static const VkBlendFactor factors[] = {
        VK_BLEND_FACTOR_ZERO, VK_BLEND_FACTOR_ONE,
        VK_BLEND_FACTOR_SRC_COLOR, VK_BLEND_FACTOR_ONE_MINUS_SRC_COLOR,
        VK_BLEND_FACTOR_DST_COLOR, VK_BLEND_FACTOR_ONE_MINUS_DST_COLOR,
        VK_BLEND_FACTOR_SRC_ALPHA, VK_BLEND_FACTOR_ONE_MINUS_SRC_ALPHA,
        VK_BLEND_FACTOR_DST_ALPHA, VK_BLEND_FACTOR_ONE_MINUS_DST_ALPHA,
        VK_BLEND_FACTOR_CONSTANT_COLOR, VK_BLEND_FACTOR_ONE_MINUS_CONSTANT_COLOR,
        VK_BLEND_FACTOR_CONSTANT_ALPHA, VK_BLEND_FACTOR_ONE_MINUS_CONSTANT_ALPHA,
        VK_BLEND_FACTOR_SRC_ALPHA_SATURATE, VK_BLEND_FACTOR_ONE
    };
    return factors[value & 15];
}

static VkBlendOp equation(uint32_t value)
{
    static const VkBlendOp ops[] = { VK_BLEND_OP_ADD, VK_BLEND_OP_SUBTRACT, VK_BLEND_OP_REVERSE_SUBTRACT,
        VK_BLEND_OP_MIN, VK_BLEND_OP_MAX, VK_BLEND_OP_ADD, VK_BLEND_OP_ADD, VK_BLEND_OP_ADD };
    return ops[value & 7];
}

static void uploadTexture(const Texture *t, VkPipelineStageFlags consumer);
#include "transfer.h"
#include "lcd.h"

static void buildPipeline(void)
{
    VkPipelineShaderStageCreateInfo stages[] = {
        { .sType = VK_STRUCTURE_TYPE_PIPELINE_SHADER_STAGE_CREATE_INFO, .stage = VK_SHADER_STAGE_VERTEX_BIT,
          .module = shader("vert.spv"), .pName = "main" },
        { .sType = VK_STRUCTURE_TYPE_PIPELINE_SHADER_STAGE_CREATE_INFO, .stage = VK_SHADER_STAGE_FRAGMENT_BIT,
          .module = shader("frag.spv"), .pName = "main" }
    };
    VkPipelineVertexInputStateCreateInfo vi = { .sType = VK_STRUCTURE_TYPE_PIPELINE_VERTEX_INPUT_STATE_CREATE_INFO };
    VkPipelineInputAssemblyStateCreateInfo ia = {
        .sType = VK_STRUCTURE_TYPE_PIPELINE_INPUT_ASSEMBLY_STATE_CREATE_INFO, .topology = topology
    };
    VkViewport vp = { 0, 0, (float)targetWidth, (float)targetHeight, 0, 1 };
    VkRect2D scissor = { { LEFT, TOP }, { RIGHT - LEFT, BOTTOM - TOP } };
    if (reference) scissor = (VkRect2D){ {0, 0}, {targetWidth, targetHeight} };
    if (state) {
        vp = (VkViewport){ (float)state->x, (float)state->y, (float)state->width, (float)state->height, 0, 1 };
        scissor = (VkRect2D){ {state->left, state->top}, {(uint32_t)state->clipWidth, (uint32_t)state->clipHeight} };
    }
    VkPipelineViewportStateCreateInfo viewport = {
        .sType = VK_STRUCTURE_TYPE_PIPELINE_VIEWPORT_STATE_CREATE_INFO, .viewportCount = 1, .pViewports = &vp,
        .scissorCount = 1, .pScissors = &scissor
    };
    VkPipelineRasterizationStateCreateInfo raster = {
        .sType = VK_STRUCTURE_TYPE_PIPELINE_RASTERIZATION_STATE_CREATE_INFO, .lineWidth = 1.0f
    };
    VkPipelineMultisampleStateCreateInfo ms = {
        .sType = VK_STRUCTURE_TYPE_PIPELINE_MULTISAMPLE_STATE_CREATE_INFO, .rasterizationSamples = VK_SAMPLE_COUNT_1_BIT
    };
    VkPipelineColorBlendAttachmentState rgba = {
        .colorWriteMask = VK_COLOR_COMPONENT_R_BIT | VK_COLOR_COMPONENT_G_BIT | VK_COLOR_COMPONENT_B_BIT | VK_COLOR_COMPONENT_A_BIT
    };
    VkPipelineColorBlendStateCreateInfo blend = {
        .sType = VK_STRUCTURE_TYPE_PIPELINE_COLOR_BLEND_STATE_CREATE_INFO, .attachmentCount = 1, .pAttachments = &rgba
    };
    if (state) {
        uint32_t b = state->factors;
        rgba.colorWriteMask = state->mask;
        rgba.blendEnable = state->blend;
        rgba.colorBlendOp = equation(b);
        rgba.alphaBlendOp = equation(b >> 8);
        rgba.srcColorBlendFactor = factor(b >> 16);
        rgba.dstColorBlendFactor = factor(b >> 20);
        rgba.srcAlphaBlendFactor = factor(b >> 24);
        rgba.dstAlphaBlendFactor = factor(b >> 28);
        for (int i = 0; i < 4; ++i) blend.blendConstants[i] = ((state->constant >> (8 * i)) & 255) / 255.0f;
    }
    VkPipelineRasterizationProvokingVertexStateCreateInfoEXT convention = {
        .sType = VK_STRUCTURE_TYPE_PIPELINE_RASTERIZATION_PROVOKING_VERTEX_STATE_CREATE_INFO_EXT,
        .provokingVertexMode = VK_PROVOKING_VERTEX_MODE_LAST_VERTEX_EXT
    };
    if (lastVertex) raster.pNext = &convention;
    VkPipelineDepthStencilStateCreateInfo zState;
    if (withDepth) zState = depthPipeline(&raster);
    VkDynamicState dynamicState = VK_DYNAMIC_STATE_VIEWPORT;
    VkPipelineDynamicStateCreateInfo dynamic = {
        .sType = VK_STRUCTURE_TYPE_PIPELINE_DYNAMIC_STATE_CREATE_INFO,
        .dynamicStateCount = 1, .pDynamicStates = &dynamicState
    };
    VkGraphicsPipelineCreateInfo gp = {
        .pDynamicState = lcd ? &dynamic : NULL,
        .pDepthStencilState = withDepth ? &zState : NULL,
        .sType = VK_STRUCTURE_TYPE_GRAPHICS_PIPELINE_CREATE_INFO, .stageCount = 2, .pStages = stages,
        .pVertexInputState = &vi, .pInputAssemblyState = &ia, .pViewportState = &viewport,
        .pRasterizationState = &raster, .pMultisampleState = &ms, .pColorBlendState = &blend,
        .layout = pipelineLayout, .renderPass = pass
    };
    VK(vkCreateGraphicsPipelines(device, VK_NULL_HANDLE, 1, &gp, NULL, &pipeline));
    for (int i = 0; i < 2; ++i) vkDestroyShaderModule(device, stages[i].module, NULL);
}

static void prepareTarget(bool depth)
{
    VkPipelineStageFlags stages = depth ? depthStages : VK_PIPELINE_STAGE_COLOR_ATTACHMENT_OUTPUT_BIT;
    VkAccessFlags writes = depth ? VK_ACCESS_DEPTH_STENCIL_ATTACHMENT_WRITE_BIT : VK_ACCESS_COLOR_ATTACHMENT_WRITE_BIT;
    VkImageMemoryBarrier barrier = {
        .sType = VK_STRUCTURE_TYPE_IMAGE_MEMORY_BARRIER, .image = depth ? zImage.handle : target.handle,
        .subresourceRange = depth ? depthStencil : color,
        .srcQueueFamilyIndex = VK_QUEUE_FAMILY_IGNORED, .dstQueueFamilyIndex = VK_QUEUE_FAMILY_IGNORED,
        .oldLayout = VK_IMAGE_LAYOUT_UNDEFINED, .newLayout = VK_IMAGE_LAYOUT_TRANSFER_DST_OPTIMAL,
        .dstAccessMask = VK_ACCESS_TRANSFER_WRITE_BIT
    };
    // Only the first draw uploads a seed. Subsequent draws load the preceding Vulkan result.
    if (!step) {
        vkCmdPipelineBarrier(cmd, VK_PIPELINE_STAGE_TOP_OF_PIPE_BIT, VK_PIPELINE_STAGE_TRANSFER_BIT,
            0, 0, NULL, 0, NULL, 1, &barrier);
        VkBufferImageCopy copy = {
            .imageSubresource = { VK_IMAGE_ASPECT_COLOR_BIT, 0, 0, 1 }, .imageExtent = {targetWidth, targetHeight, 1}
        };
        if (depth) vkCmdCopyBufferToImage(cmd, zInitial.handle, zImage.handle, barrier.newLayout, 2, zRegions);
        else vkCmdCopyBufferToImage(cmd, initial.handle, target.handle, barrier.newLayout, 1, &copy);
    }
    barrier.oldLayout = step ? VK_IMAGE_LAYOUT_TRANSFER_SRC_OPTIMAL : VK_IMAGE_LAYOUT_TRANSFER_DST_OPTIMAL;
    barrier.newLayout = depth ? VK_IMAGE_LAYOUT_DEPTH_STENCIL_ATTACHMENT_OPTIMAL : VK_IMAGE_LAYOUT_COLOR_ATTACHMENT_OPTIMAL;
    VkPipelineStageFlags source = VK_PIPELINE_STAGE_TRANSFER_BIT;
    barrier.srcAccessMask = VK_ACCESS_TRANSFER_WRITE_BIT;
    if (step) {
        source |= stages;
        barrier.srcAccessMask = VK_ACCESS_TRANSFER_READ_BIT | writes;
    }
    barrier.dstAccessMask = writes | (depth ? VK_ACCESS_DEPTH_STENCIL_ATTACHMENT_READ_BIT : VK_ACCESS_COLOR_ATTACHMENT_READ_BIT);
    vkCmdPipelineBarrier(cmd, source, stages,
        0, 0, NULL, 0, NULL, 1, &barrier);
}

static void uploadTexture(const Texture *t, VkPipelineStageFlags consumer)
{
    VkImageMemoryBarrier barrier = {
        .sType = VK_STRUCTURE_TYPE_IMAGE_MEMORY_BARRIER, .image = t->image.handle, .subresourceRange = color,
        .srcQueueFamilyIndex = VK_QUEUE_FAMILY_IGNORED, .dstQueueFamilyIndex = VK_QUEUE_FAMILY_IGNORED,
        .oldLayout = VK_IMAGE_LAYOUT_UNDEFINED, .newLayout = VK_IMAGE_LAYOUT_TRANSFER_DST_OPTIMAL,
        .dstAccessMask = VK_ACCESS_TRANSFER_WRITE_BIT
    };
    vkCmdPipelineBarrier(cmd, VK_PIPELINE_STAGE_TOP_OF_PIPE_BIT, VK_PIPELINE_STAGE_TRANSFER_BIT,
        0, 0, NULL, 0, NULL, 1, &barrier);
    VkBufferImageCopy copy = {
        .imageSubresource = { VK_IMAGE_ASPECT_COLOR_BIT, 0, 0, 1 }, .imageExtent = { t->width, t->height, 1 }
    };
    vkCmdCopyBufferToImage(cmd, t->upload.handle, t->image.handle, barrier.newLayout, 1, &copy);
    barrier.oldLayout = barrier.newLayout;
    barrier.newLayout = VK_IMAGE_LAYOUT_SHADER_READ_ONLY_OPTIMAL;
    barrier.srcAccessMask = VK_ACCESS_TRANSFER_WRITE_BIT;
    barrier.dstAccessMask = VK_ACCESS_SHADER_READ_BIT;
    vkCmdPipelineBarrier(cmd, VK_PIPELINE_STAGE_TRANSFER_BIT, consumer,
        0, 0, NULL, 0, NULL, 1, &barrier);
}

static void draw(void)
{
    VkCommandBufferBeginInfo begin = { .sType = VK_STRUCTURE_TYPE_COMMAND_BUFFER_BEGIN_INFO };
    VK(vkBeginCommandBuffer(cmd, &begin));
    if (state) prepareTarget(false);
    if (withDepth) prepareTarget(true);
    if (withTransfer) transferScreens();
    else for (uint32_t i = 0; i < textureCount; ++i) uploadTexture(&textures[i], VK_PIPELINE_STAGE_FRAGMENT_SHADER_BIT);

    VkClearValue clear = {0};
    if (lcd) clear.color.float32[3] = 1.0f;
    VkRenderPassBeginInfo render = {
        .sType = VK_STRUCTURE_TYPE_RENDER_PASS_BEGIN_INFO, .renderPass = pass, .framebuffer = framebuffer,
        .renderArea = { {0, 0}, {targetWidth, targetHeight} }, .clearValueCount = 1, .pClearValues = &clear
    };
    vkCmdBeginRenderPass(cmd, &render, VK_SUBPASS_CONTENTS_INLINE);
    vkCmdBindPipeline(cmd, VK_PIPELINE_BIND_POINT_GRAPHICS, pipeline);
    if (lcd) drawLcd();
    else {
        vkCmdBindDescriptorSets(cmd, VK_PIPELINE_BIND_POINT_GRAPHICS, pipelineLayout, 0, 3, sets, 0, NULL);
        vkCmdDraw(cmd, vertexCount, 1, 0, 0);
    }
    vkCmdEndRenderPass(cmd);

    VkBufferImageCopy copy = {
        .imageSubresource = { VK_IMAGE_ASPECT_COLOR_BIT, 0, 0, 1 }, .imageExtent = { targetWidth, targetHeight, 1 }
    };
    vkCmdCopyImageToBuffer(cmd, target.handle, VK_IMAGE_LAYOUT_TRANSFER_SRC_OPTIMAL, readback.handle, 1, &copy);
    if (withDepth) vkCmdCopyImageToBuffer(cmd, zImage.handle, VK_IMAGE_LAYOUT_TRANSFER_SRC_OPTIMAL, zReadback.handle, 2, zRegions);
    VkMemoryBarrier host = {
        .sType = VK_STRUCTURE_TYPE_MEMORY_BARRIER, .srcAccessMask = VK_ACCESS_TRANSFER_WRITE_BIT,
        .dstAccessMask = VK_ACCESS_HOST_READ_BIT
    };
    vkCmdPipelineBarrier(cmd, VK_PIPELINE_STAGE_TRANSFER_BIT, VK_PIPELINE_STAGE_HOST_BIT,
        0, 1, &host, 0, NULL, 0, NULL);
    VK(vkEndCommandBuffer(cmd));
    VkSubmitInfo submit = {
        .sType = VK_STRUCTURE_TYPE_SUBMIT_INFO, .commandBufferCount = 1, .pCommandBuffers = &cmd
    };
    VK(vkQueueSubmit(queue, 1, &submit, VK_NULL_HANDLE));
    VK(vkQueueWaitIdle(queue));
}

static void checkTransition(const char *name, const unsigned char *actual)
{
    const unsigned minimumChanges = 16;
    size_t bytes = (size_t)targetWidth * targetHeight * 4;
    if (!step) {
        priorColor = malloc(bytes);
        if (!priorColor) fail("Color history allocation failed");
    } else if (!lit) {
        unsigned changed = 0;
        for (size_t i = 0; i < bytes; i += 4) {
            if (memcmp(reference + i, priorReference + i, 4) && memcmp(actual + i, priorColor + i, 4))
                ++changed;
        }
        printf("%s unlit: %u pixels changed in both renders\n", name, changed);
        if (changed >= minimumChanges) sawUnlitChange = true;
    }
    memcpy(priorColor, actual, bytes);
    free(priorReference);
    priorReference = reference;
    reference = NULL;
}

static bool matches(const char *name)
{
    const unsigned char clear[4] = {0};
    void *mapped;
    VK(vkMapMemory(device, readback.memory, 0, readback.size, 0, &mapped));
    unsigned errors = 0, covered = 0, maxDelta = 0, differences = 0, coverageErrors = 0;
    for (uint32_t y = 0; y < targetHeight; ++y) {
        for (uint32_t x = 0; x < targetWidth; ++x) {
            size_t offset = 4 * (y * targetWidth + x);
            const unsigned char *actual = (const unsigned char *)mapped + offset;
            const unsigned char *expected = clear;
            if (reference) expected = reference + offset;
            else if (x >= LEFT && x < RIGHT && y >= TOP && y < BOTTOM) {
                int cell = (x >= WIDTH / 2) + 2 * (y >= HEIGHT / 2);
                if (cell != 3) expected = texels[cell];
            }
            if (memcmp(expected, clear, 4)) covered++;
            if (!memcmp(expected, actual, 4)) continue;
            differences++;
            unsigned delta = 0;
            for (int channel = 0; channel < 4; ++channel) {
                unsigned d = (unsigned)abs(expected[channel] - actual[channel]);
                if (d > delta) delta = d;
            }
            if (delta > maxDelta) maxDelta = delta;
            if (!memcmp(expected, clear, 4) || !memcmp(actual, clear, 4)) coverageErrors++;
            else if (reference && delta <= 1 && (!lcd || actual[3] == 255)) continue;
            if (errors++ == 0) {
                fprintf(stderr, "%s (%u,%u): expected %d %d %d %d, got %d %d %d %d\n",
                    name, x, y, expected[0], expected[1], expected[2], expected[3],
                    actual[0], actual[1], actual[2], actual[3]);
            }
        }
    }
    if (transition) checkTransition(name, mapped);
    vkUnmapMemory(device, readback.memory);
    if (!covered) fail("Empty reference image");
    unsigned total = targetWidth * targetHeight;
    printf("%s %s: %u/%u exact RGBA pixels (%u nonzero), max delta %u, coverage errors %u, errors %u\n",
        errors ? "FAIL" : "PASS", name, total - differences, total, covered, maxDelta, coverageErrors, errors);
    return errors == 0;
}

static void finishDraw(void)
{
    VK(vkResetCommandPool(device, pool, 0));
    if (withTransfer) destroyTransfer();
    vkDestroyPipeline(device, pipeline, NULL);
    vkDestroyPipelineLayout(device, pipelineLayout, NULL);
    vkDestroyDescriptorPool(device, descriptors, NULL);
    for (int i = 0; i < (lcd ? 1 : 3); ++i) vkDestroyDescriptorSetLayout(device, layouts[i], NULL);
    for (uint32_t i = 0; i < textureCount; ++i) {
        const Texture *t = &textures[i];
        vkDestroySampler(device, t->sampler, NULL);
        vkDestroyImageView(device, t->image.view, NULL);
        vkDestroyImage(device, t->image.handle, NULL);
        vkFreeMemory(device, t->image.memory, NULL);
        if (!withTransfer) {
            vkDestroyBuffer(device, t->upload.handle, NULL);
            vkFreeMemory(device, t->upload.memory, NULL);
        }
    }
    Buffer buffers[] = { vertices, vsParams, psParams, lights };
    for (size_t i = 0; !lcd && i < 3u + lit; ++i) {
        vkDestroyBuffer(device, buffers[i].handle, NULL);
        vkFreeMemory(device, buffers[i].memory, NULL);
    }
    free(reference);
    reference = NULL;
}

static bool runDraw(const char *name, bool pica)
{
    resources();
    if (withTransfer) prepareTransfer();
    if (lcd) bindLcd();
    else bindings(pica);
    if (!step) renderTarget();
    buildPipeline();
    draw();
    bool passed = matches(name);
    if (withTransfer && !checkTransfers()) passed = false;
    if (withDepth && !matchesDepth(name)) passed = false;
    finishDraw();
    return passed;
}

int main(int argc, char **argv)
{
    if (argc != 2 || (strcmp(argv[1], "pica") && strcmp(argv[1], "gx2") &&
        strcmp(argv[1], "replay") && strcmp(argv[1], "pair") && strcmp(argv[1], "depth") &&
        strcmp(argv[1], "sequence") && strcmp(argv[1], "transition") && strcmp(argv[1], "lcd") && strcmp(argv[1], "transfer")))
        fail("Expected pica, gx2, replay, pair, depth, sequence, transition, lcd or transfer");
    bool pica = strcmp(argv[1], "gx2") != 0;
    transition = !strcmp(argv[1], "transition");
    sequence = transition || !strcmp(argv[1], "sequence");
    withDepth = sequence || !strcmp(argv[1], "depth");
    bool batch = withDepth || !strcmp(argv[1], "pair");
    withTransfer = !strcmp(argv[1], "transfer");
    lcd = withTransfer || !strcmp(argv[1], "lcd");
    init(withDepth);
    if (lcd) readLcd();
    else if (batch || !strcmp(argv[1], "replay")) replay();
    else synthetic(pica);
    drawCount = batch ? 2 : 1;
    if (batch) readStates();
    bool passed = true;
    for (step = 0; step < drawCount; ++step) {
        char label[32];
        const char *name = argv[1];
        if (batch) {
            state = &states[step];
            name = step ? "second" : "first";
            if (sequence) {
                snprintf(label, sizeof(label), "draw-%u", step + 1);
                name = label;
            }
        }
        if (step) replay();
        if (!runDraw(name, pica)) passed = false;
    }
    if (transition) {
        free(priorColor);
        free(priorReference);
        if (!sawUnlitChange) {
            fprintf(stderr, "No visible unlit draw after lighting\n");
            passed = false;
        }
    }
    if (batch) {
        vkDestroyBuffer(device, initial.handle, NULL);
        vkFreeMemory(device, initial.memory, NULL);
    }
    vkDestroyCommandPool(device, pool, NULL);
    vkDestroyFramebuffer(device, framebuffer, NULL);
    if (withDepth) destroyDepth();
    vkDestroyRenderPass(device, pass, NULL);
    vkDestroyImageView(device, target.view, NULL);
    vkDestroyImage(device, target.handle, NULL);
    vkFreeMemory(device, target.memory, NULL);
    vkDestroyBuffer(device, readback.handle, NULL);
    vkFreeMemory(device, readback.memory, NULL);
    vkDestroyDevice(device, NULL);
    vkDestroyInstance(instance, NULL);
    return passed ? EXIT_SUCCESS : EXIT_FAILURE;
}
