// Each runtime has one graphics queue and calls its module on the GPU thread.
// Its existing draw interface uses GL enum values. No OpenGL context is involved.
#include <vulkan/vulkan.h>
#ifdef __APPLE__
#include <glslang/Include/glslang_c_interface.h>
#include <glslang/Public/resource_limits_c.h>
#else
#include <shaderc/shaderc.h>
#endif
#include <stdint.h>
#include <stdbool.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>

#ifdef _WIN32
#define API __declspec(dllexport)
#else
#define API __attribute__((visibility("default")))
#endif
typedef uint32_t U;
typedef uint8_t B;
static char error[512];
static void fault(const char *what, int code)
{
    if (!error[0]) snprintf(error, sizeof error, "%s (%d)", what, code);
}
#define REQUIRE(c) do { if (error[0]) return; if (!(c)) {fault(#c, __LINE__); return;} } while (0)
#define VK(call) do { VkResult result_ = (call); if (result_ != VK_SUCCESS) {fault(#call, result_); return;} } while (0)
#define READY() do { if (error[0]) return; } while (0)
API const char *boomError(void) { return error[0] ? error : NULL; }

static VkInstance instance;
static VkSurfaceKHR surface;
static VkPhysicalDevice gpu;
static VkPhysicalDeviceProperties properties;
static VkPhysicalDeviceMemoryProperties memory;
static VkDevice device;
static VkQueue queue;
static U family;
static VkCommandPool pool;
static VkCommandBuffer cmd;
static VkDescriptorPool descriptors;
static VkQueryPool query;
#ifdef __APPLE__
static bool compiler;
#else
static shaderc_compiler_t compiler;
#endif
static VkFormat packedDepth;
static bool packedBlit;
#ifdef GX2
static bool nativeBC, mirrorClamp;
#endif
static bool recording;
// Keep the single staging arena on mobile devices.
#if defined(GX2) && !defined(__ANDROID__) && !defined(BOOM_IOS)
#define GX2_PIPELINED_PRESENT
static VkFence presentFence;
static bool presentPending;
#endif
#ifdef GX2
static bool drawPassOpen;
static void endRendering(void)
{
    if (!drawPassOpen) return;
    vkCmdEndRendering(cmd);
    drawPassOpen = false;
}
#endif
static U draws;
static uint64_t stagingBatch = 1;
enum { DRAW_LIMIT = 2048, ARENA = 64 * 1024 * 1024 };
static VkBuffer staging;
static VkDeviceMemory heap;
static B *mapped;
static VkDeviceSize cursor, alignment;

#include "present_modes.h"

API void boomInstance(U count, const char **extensions, VkInstance *out)
{
    VkApplicationInfo app = { .sType = VK_STRUCTURE_TYPE_APPLICATION_INFO,
        .pApplicationName = "BoomRecompiled", .apiVersion = VK_API_VERSION_1_3 };
    VkInstanceCreateInfo info = { .sType = VK_STRUCTURE_TYPE_INSTANCE_CREATE_INFO,
        .pApplicationInfo = &app, .enabledExtensionCount = count, .ppEnabledExtensionNames = extensions };
#ifdef GX2_PRESENT_MODES
    const char *names[MAX_INSTANCE_NAMES];
    requestSurfaceModes(&info,names);
#endif
    VK(vkCreateInstance(&info, NULL, &instance));
#ifdef GX2_PRESENT_MODES
    if (info.ppEnabledExtensionNames == names) {
        PFN_vkVoidFunction proc = vkGetInstanceProcAddr(instance,"vkGetPhysicalDeviceSurfaceCapabilities2KHR");
        memcpy(&querySurface,&proc,sizeof(querySurface));
    }
#endif
    *out = instance;
}

static void choose(void)
{
    U n;
    VK(vkEnumeratePhysicalDevices(instance, &n, NULL));
    REQUIRE(n && n <= 64);
    VkPhysicalDevice devices[64];
    VK(vkEnumeratePhysicalDevices(instance, &n, devices));
    int best = 0;
    for (U i = 0; i < n; ++i) {
        VkPhysicalDeviceProperties p;
        vkGetPhysicalDeviceProperties(devices[i], &p);
        if (p.apiVersion < VK_API_VERSION_1_3) continue;
        VkPhysicalDeviceDynamicRenderingFeatures rendering = {
            .sType = VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_DYNAMIC_RENDERING_FEATURES };
        VkPhysicalDeviceFeatures2 features = { .sType = VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_FEATURES_2, .pNext = &rendering };
#ifdef GX2
        VkPhysicalDeviceVulkan12Features extra = { .sType = VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_VULKAN_1_2_FEATURES };
        rendering.pNext = &extra;
#endif
        vkGetPhysicalDeviceFeatures2(devices[i], &features);
#ifdef GX2
#ifdef BOOM_IOS
        fprintf(stderr, "GX2: blend=%u clamp=%u BC=%u anisotropy=%u mirror=%u attachments=%u\n",
            features.features.independentBlend, features.features.depthClamp, features.features.textureCompressionBC,
            features.features.samplerAnisotropy, extra.samplerMirrorClampToEdge, p.limits.maxColorAttachments);
#endif
        if (!features.features.independentBlend || !features.features.depthClamp ||
            !features.features.samplerAnisotropy ||
            p.limits.maxColorAttachments < 8) continue;
#endif
        if (!rendering.dynamicRendering || !features.features.robustBufferAccess) continue;
        VkFormatProperties depth;
        VkFormat format = VK_FORMAT_D24_UNORM_S8_UINT;
        vkGetPhysicalDeviceFormatProperties(devices[i], format, &depth);
        VkFormatFeatureFlags flags = VK_FORMAT_FEATURE_DEPTH_STENCIL_ATTACHMENT_BIT |
            VK_FORMAT_FEATURE_TRANSFER_SRC_BIT | VK_FORMAT_FEATURE_TRANSFER_DST_BIT;
        if ((depth.optimalTilingFeatures & flags) != flags) {
            format = VK_FORMAT_D32_SFLOAT_S8_UINT;
            vkGetPhysicalDeviceFormatProperties(devices[i], format, &depth);
            if ((depth.optimalTilingFeatures & flags) != flags) continue;
        }
        U count = 64;
        VkQueueFamilyProperties q[64];
        vkGetPhysicalDeviceQueueFamilyProperties(devices[i], &count, q);
        int score = p.deviceType == VK_PHYSICAL_DEVICE_TYPE_DISCRETE_GPU ? 3 :
                    p.deviceType == VK_PHYSICAL_DEVICE_TYPE_CPU ? 1 : 2;
        for (U j = 0; j < count && score > best; ++j) {
            if (!(q[j].queueFlags & VK_QUEUE_GRAPHICS_BIT)) continue;
            VkBool32 ok = VK_TRUE;
            if (surface) VK(vkGetPhysicalDeviceSurfaceSupportKHR(devices[i], j, surface, &ok));
            if (ok) {
                VkFormatFeatureFlags blit = VK_FORMAT_FEATURE_BLIT_SRC_BIT | VK_FORMAT_FEATURE_BLIT_DST_BIT;
#ifdef GX2
#ifdef BOOM_TEST_SOFTWARE_BC
                nativeBC = false;
#else
                nativeBC = features.features.textureCompressionBC != VK_FALSE;
#endif
                mirrorClamp = extra.samplerMirrorClampToEdge != VK_FALSE;
#endif
                packedBlit = (depth.optimalTilingFeatures & blit) == blit;
                gpu = devices[i]; family = j; properties = p; packedDepth = format; best = score;
            }
        }
    }
#ifdef GX2
    if (!gpu) fault("Need Vulkan 1.3, dynamic rendering, D24S8 or D32S8 transfers, eight attachments, independent blending, depth clamp and anisotropy",0);
#else
    if (!gpu) fault("Need Vulkan 1.3 dynamic rendering and D24S8 or D32S8 transfers", 0);
#endif
}

static void allocate(VkMemoryRequirements req, VkMemoryPropertyFlags flags, VkDeviceMemory *out)
{
    U i = 0;
    for (; i < memory.memoryTypeCount; ++i)
        if ((req.memoryTypeBits & (1u << i)) && (memory.memoryTypes[i].propertyFlags & flags) == flags) break;
    REQUIRE(i < memory.memoryTypeCount);
    VkMemoryAllocateInfo info = { .sType = VK_STRUCTURE_TYPE_MEMORY_ALLOCATE_INFO,
        .allocationSize = req.size, .memoryTypeIndex = i };
    VK(vkAllocateMemory(device, &info, NULL, out));
}

static void resetPools(VkCommandPool commands, VkDescriptorPool setsToReset)
{
    VK(vkResetCommandPool(device, commands, 0));
    VK(vkResetDescriptorPool(device, setsToReset, 0));
}

#ifdef GX2_PIPELINED_PRESENT
// Keep one submitted frame alive while the CPU records the next. Image
// transitions stay ordered on the same queue. Only per-batch storage rotates.
typedef struct {
    VkCommandPool pool;
    VkCommandBuffer cmd;
    VkDescriptorPool descriptors;
    VkBuffer staging;
    VkDeviceMemory heap;
    B *mapped;
} Batch;
static Batch previousBatch;

static void swapBatch(void)
{
    Batch current = {pool,cmd,descriptors,staging,heap,mapped};
    pool = previousBatch.pool;
    cmd = previousBatch.cmd;
    descriptors = previousBatch.descriptors;
    staging = previousBatch.staging;
    heap = previousBatch.heap;
    mapped = previousBatch.mapped;
    previousBatch = current;
}

static void finishPresent(void)
{
    if (!presentPending) return;
    VK(vkWaitForFences(device, 1, &presentFence, VK_TRUE, UINT64_MAX));
    VK(vkResetFences(device, 1, &presentFence));
    presentPending = false;
    resetPools(previousBatch.pool, previousBatch.descriptors);
}
#endif

static void begin(void)
{
    READY();
    if (recording) return;
    VkCommandBufferBeginInfo start = { .sType = VK_STRUCTURE_TYPE_COMMAND_BUFFER_BEGIN_INFO,
        .flags = VK_COMMAND_BUFFER_USAGE_ONE_TIME_SUBMIT_BIT };
    VK(vkBeginCommandBuffer(cmd, &start));
    recording = true;
}

// Wait only at guest readbacks, resource retirement, presentation or batch limits.
// Host slices and descriptor sets remain immutable until the queue has finished.
static void submit(VkSemaphore wait, VkSemaphore signal)
{
    READY();
    if (!recording) return;
#ifdef GX2
    endRendering();
#endif
    VK(vkEndCommandBuffer(cmd));
    VkPipelineStageFlags stage = VK_PIPELINE_STAGE_TRANSFER_BIT;
    VkSubmitInfo info = { .sType = VK_STRUCTURE_TYPE_SUBMIT_INFO, .commandBufferCount = 1, .pCommandBuffers = &cmd,
        .waitSemaphoreCount = wait ? 1 : 0, .pWaitSemaphores = &wait, .pWaitDstStageMask = &stage,
        .signalSemaphoreCount = signal ? 1 : 0, .pSignalSemaphores = &signal };
    VkFence fence = VK_NULL_HANDLE;
#ifdef GX2_PIPELINED_PRESENT
    if (signal) {
        REQUIRE(!presentPending);
        fence = presentFence;
    }
#endif
    VK(vkQueueSubmit(queue, 1, &info, fence));
    cursor = draws = 0;
    ++stagingBatch;
    recording = false;
#ifdef GX2_PIPELINED_PRESENT
    if (fence) {
        swapBatch();
        presentPending = true;
        return;
    }
#endif
    VK(vkQueueWaitIdle(queue));
    resetPools(pool, descriptors);
}
static void flush(void) { submit(VK_NULL_HANDLE, VK_NULL_HANDLE); }

static VkDeviceSize aligned(VkDeviceSize bytes) { return (bytes + alignment - 1) & ~(alignment - 1); }
static void reserve(VkDeviceSize bytes)
{
    REQUIRE(bytes <= ARENA);
    if (cursor + bytes > ARENA || draws >= DRAW_LIMIT) flush();
    READY();
    begin();
}

typedef struct {
    B *data;
    size_t size, capacity;
    uint64_t batch;
    VkDeviceSize staged;
} Buffer;

static VkDescriptorBufferInfo upload(const void *data,size_t bytes)
{
    VkDescriptorBufferInfo info = {staging,cursor,bytes};
    memcpy(mapped+cursor,data,bytes);
    cursor += aligned(bytes);
    return info;
}

static VkDescriptorBufferInfo uploadBuffer(Buffer *b)
{
    if (b->batch != stagingBatch) {
        b->staged = upload(b->data,b->size).offset;
        b->batch = stagingBatch;
    }
    return (VkDescriptorBufferInfo){staging,b->staged,b->size};
}

// The guest always sees packed D24S8, even on GPUs with only D32FS8.
static U uploadDepth(U depth)
{
    if (packedDepth == VK_FORMAT_D24_UNORM_S8_UINT) return depth;
    float value = (float)((double)depth / 16777215.0);
    U bits;
    memcpy(&bits,&value,sizeof bits);
    return bits;
}

static U downloadDepth(U bits)
{
    if (packedDepth == VK_FORMAT_D24_UNORM_S8_UINT) return bits;
    float value;
    memcpy(&value,&bits,sizeof value);
    if (!(value > 0)) return 0;
    if (value >= 1) return 0xffffff;
    return (U)((double)value * 16777215.0 + 0.5);
}

#ifdef GX2
#include "gx2_images.h"
#include "gx2_pipeline.h"
#else
#include "images.h"
#include "pipeline.h"
#endif
#include "present.h"

static void initBatch(void)
{
    VkCommandPoolCreateInfo cp = { .sType = VK_STRUCTURE_TYPE_COMMAND_POOL_CREATE_INFO, .queueFamilyIndex = family };
    VK(vkCreateCommandPool(device, &cp, NULL, &pool));
    VkCommandBufferAllocateInfo cb = { .sType = VK_STRUCTURE_TYPE_COMMAND_BUFFER_ALLOCATE_INFO,
        .commandPool = pool, .commandBufferCount = 1 };
    VK(vkAllocateCommandBuffers(device, &cb, &cmd));
    VkBufferCreateInfo buf = { .sType = VK_STRUCTURE_TYPE_BUFFER_CREATE_INFO, .size = ARENA,
        .usage = VK_BUFFER_USAGE_TRANSFER_SRC_BIT | VK_BUFFER_USAGE_TRANSFER_DST_BIT | VK_BUFFER_USAGE_STORAGE_BUFFER_BIT |
                 VK_BUFFER_USAGE_UNIFORM_BUFFER_BIT | VK_BUFFER_USAGE_INDEX_BUFFER_BIT };
    VK(vkCreateBuffer(device, &buf, NULL, &staging));
    VkMemoryRequirements req;
    vkGetBufferMemoryRequirements(device, staging, &req);
    allocate(req, VK_MEMORY_PROPERTY_HOST_VISIBLE_BIT | VK_MEMORY_PROPERTY_HOST_COHERENT_BIT, &heap);
    READY();
    VK(vkBindBufferMemory(device, staging, heap, 0));
    VK(vkMapMemory(device, heap, 0, ARENA, 0, (void**)&mapped));
    initLayouts();
}

static void closeBatch(void)
{
    vkDestroyCommandPool(device, pool, NULL);
    vkDestroyDescriptorPool(device, descriptors, NULL);
    if (mapped) vkUnmapMemory(device, heap);
    vkDestroyBuffer(device, staging, NULL);
    vkFreeMemory(device, heap, NULL);
}

API void boomDevice(VkSurfaceKHR window)
{
    primary.surface = surface = window;
    choose();
    READY();
    float priority = 1;
    VkDeviceQueueCreateInfo q = { .sType = VK_STRUCTURE_TYPE_DEVICE_QUEUE_CREATE_INFO, .queueFamilyIndex = family,
        .queueCount = 1, .pQueuePriorities = &priority };
    VkPhysicalDeviceDynamicRenderingFeatures rendering = {
        .sType = VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_DYNAMIC_RENDERING_FEATURES, .dynamicRendering = VK_TRUE };
    const char *extensions[2];
    U extensionCount = 0;
    if (surface) extensions[extensionCount++] = VK_KHR_SWAPCHAIN_EXTENSION_NAME;
#ifdef __APPLE__
    extensions[extensionCount++] = "VK_KHR_portability_subset";
#endif
    VkPhysicalDeviceFeatures enabled = { .robustBufferAccess = VK_TRUE };
#ifdef GX2
    VkPhysicalDeviceVulkan12Features extra = { .sType = VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_VULKAN_1_2_FEATURES,
        .samplerMirrorClampToEdge = mirrorClamp };
    rendering.pNext = &extra;
    enabled.independentBlend = enabled.depthClamp = VK_TRUE;
    enabled.textureCompressionBC = nativeBC;
    enabled.samplerAnisotropy = VK_TRUE;
#endif
    VkDeviceCreateInfo create = { .sType = VK_STRUCTURE_TYPE_DEVICE_CREATE_INFO, .pEnabledFeatures = &enabled,
        .pNext = &rendering, .queueCreateInfoCount = 1, .pQueueCreateInfos = &q,
        .enabledExtensionCount = extensionCount, .ppEnabledExtensionNames = extensions };
#ifdef GX2_PRESENT_MODES
    VkPhysicalDeviceSwapchainMaintenance1FeaturesEXT maintenance = {
        .sType = VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_SWAPCHAIN_MAINTENANCE_1_FEATURES_EXT };
    switchModes = supportsPresentModes(&maintenance);
    if (switchModes) {
        maintenance.pNext = &rendering;
        create.pNext = &maintenance;
        extensions[create.enabledExtensionCount++] = VK_EXT_SWAPCHAIN_MAINTENANCE_1_EXTENSION_NAME;
    }
#endif
    VK(vkCreateDevice(gpu, &create, NULL, &device));
    vkGetDeviceQueue(device, family, 0, &queue);
#ifdef GX2_PIPELINED_PRESENT
    VkFenceCreateInfo fence = { .sType = VK_STRUCTURE_TYPE_FENCE_CREATE_INFO };
    VK(vkCreateFence(device, &fence, NULL, &presentFence));
#endif
    vkGetPhysicalDeviceMemoryProperties(gpu, &memory);
    alignment = properties.limits.minUniformBufferOffsetAlignment;
    if (alignment < properties.limits.minStorageBufferOffsetAlignment) alignment = properties.limits.minStorageBufferOffsetAlignment;
    if (alignment < 16) alignment = 16;
    initBatch();
    READY();
#ifdef GX2_PIPELINED_PRESENT
    swapBatch();
    initBatch();
    READY();
#endif
    VkQueryPoolCreateInfo qi = { .sType = VK_STRUCTURE_TYPE_QUERY_POOL_CREATE_INFO,
        .queryType = VK_QUERY_TYPE_OCCLUSION, .queryCount = 1 };
    VK(vkCreateQueryPool(device, &qi, NULL, &query));
#ifdef __APPLE__
    compiler = glslang_initialize_process();
#else
    compiler = shaderc_compiler_initialize();
#endif
    REQUIRE(compiler);
}

#ifdef BOOM_IOS
// The SDL Vulkan loader cannot see the private MoltenVK symbols in this framework.
API void boomMetal(const CAMetalLayer *layer)
{
    const char *names[] = { VK_KHR_SURFACE_EXTENSION_NAME, VK_EXT_METAL_SURFACE_EXTENSION_NAME };
    VkInstance created;
    boomInstance(2, names, &created);
    READY();
    VkMetalSurfaceCreateInfoEXT info = { .sType = VK_STRUCTURE_TYPE_METAL_SURFACE_CREATE_INFO_EXT, .pLayer = layer };
    VkSurfaceKHR window;
    VK(vkCreateMetalSurfaceEXT(created, &info, NULL, &window));
    boomDevice(window);
}
#endif

API const char *boomGetString(U name) { return name == 0x1F02 ? "Vulkan 1.3" : properties.deviceName; }
API U boomGetError(void) { return error[0] ? 1 : 0; }

API void boomClose(void)
{
    if (device) {
        vkDeviceWaitIdle(device);
        closeBatch();
        vkDestroyQueryPool(device, query, NULL);
        closeInterpolation();
        closeWindow(&primary);
#ifdef GX2_PIPELINED_PRESENT
        swapBatch();
        closeBatch();
        vkDestroyFence(device, presentFence, NULL);
#endif
        closeWindow(&secondary);
        destroy(&inactiveImage);
        if (secondary.surface) vkDestroySurfaceKHR(instance,secondary.surface,NULL);
        closePipelines();
        closeImages();
        vkDestroyDevice(device, NULL);
    }
#ifdef __APPLE__
    if (compiler) glslang_finalize_process();
#else
    if (compiler) shaderc_compiler_release(compiler);
#endif
    if (surface) vkDestroySurfaceKHR(instance, surface, NULL);
    if (instance) vkDestroyInstance(instance, NULL);
}
