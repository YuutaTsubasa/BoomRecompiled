// Headless test for the two synthetic shader pairs emitted by Boom.Tests.
// Run one pair per process, without SDL, a swapchain or game data.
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
static VkSampler sampler;
static VkPipeline pipeline;
static Buffer vertices, vsParams, psParams, upload, readback;
static Image texture, target;
static const VkImageSubresourceRange color = { VK_IMAGE_ASPECT_COLOR_BIT, 0, 1, 0, 1 };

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
            gpu = devices[i];
            free(families);
            free(devices);
            return j;
        }
        free(families);
    }
    fail("No Vulkan graphics queue");
    return 0;
}

static void init(void)
{
    VkInstanceCreateInfo ic = { .sType = VK_STRUCTURE_TYPE_INSTANCE_CREATE_INFO };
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

static Image image(uint32_t width, uint32_t height, VkImageUsageFlags usage)
{
    Image im;
    VkImageCreateInfo info = {
        .sType = VK_STRUCTURE_TYPE_IMAGE_CREATE_INFO, .imageType = VK_IMAGE_TYPE_2D,
        .format = VK_FORMAT_R8G8B8A8_UNORM, .extent = { width, height, 1 },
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
        .viewType = VK_IMAGE_VIEW_TYPE_2D, .format = info.format, .subresourceRange = color
    };
    VK(vkCreateImageView(device, &vc, NULL, &im.view));
    return im;
}

static void inputs(bool pica)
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
    upload = buffer(VK_BUFFER_USAGE_TRANSFER_SRC_BIT, sizeof(texels), texels);
    readback = buffer(VK_BUFFER_USAGE_TRANSFER_DST_BIT, WIDTH * HEIGHT * 4, NULL);
    texture = image(2, 2, VK_IMAGE_USAGE_TRANSFER_DST_BIT | VK_IMAGE_USAGE_SAMPLED_BIT);
    target = image(WIDTH, HEIGHT, VK_IMAGE_USAGE_COLOR_ATTACHMENT_BIT | VK_IMAGE_USAGE_TRANSFER_SRC_BIT);
    VkSamplerCreateInfo sc = {
        .sType = VK_STRUCTURE_TYPE_SAMPLER_CREATE_INFO, .magFilter = VK_FILTER_NEAREST,
        .minFilter = VK_FILTER_NEAREST, .mipmapMode = VK_SAMPLER_MIPMAP_MODE_NEAREST
    };
    VK(vkCreateSampler(device, &sc, NULL, &sampler));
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
        { pica ? 0u : 40u, storage, 1, vs, NULL }, { 1, uniform, 1, vs, NULL }, { 2, uniform, 1, fs, NULL }
    };
    VkDescriptorSetLayoutBinding sampled[] = { { 0, combined, 1, fs, NULL } };
    VkDescriptorSetLayoutBinding params[] = { { 0, storage, 1, vs, NULL }, { 1, uniform, 1, fs, NULL } };
    VkDescriptorSetLayoutBinding *groups[] = { buffers, sampled, params };
    uint32_t counts[] = { pica ? 3u : 1u, 1, pica ? 0u : 2u };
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
    VkDescriptorPoolSize sizes[] = { { storage, 2 }, { uniform, 2 }, { combined, 1 } };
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
    } else {
        writeBuffer(2, params[0], &vsParams);
        writeBuffer(2, params[1], &psParams);
    }
    VkDescriptorImageInfo tex = { sampler, texture.view, VK_IMAGE_LAYOUT_SHADER_READ_ONLY_OPTIMAL };
    VkWriteDescriptorSet write = {
        .sType = VK_STRUCTURE_TYPE_WRITE_DESCRIPTOR_SET, .dstSet = sets[1],
        .dstBinding = sampled[0].binding, .descriptorCount = 1,
        .descriptorType = combined, .pImageInfo = &tex
    };
    vkUpdateDescriptorSets(device, 1, &write, 0, NULL);
}

static void renderTarget(void)
{
    VkAttachmentDescription attachment = {
        .format = VK_FORMAT_R8G8B8A8_UNORM, .samples = VK_SAMPLE_COUNT_1_BIT,
        .loadOp = VK_ATTACHMENT_LOAD_OP_CLEAR, .storeOp = VK_ATTACHMENT_STORE_OP_STORE,
        .stencilLoadOp = VK_ATTACHMENT_LOAD_OP_DONT_CARE, .stencilStoreOp = VK_ATTACHMENT_STORE_OP_DONT_CARE,
        .initialLayout = VK_IMAGE_LAYOUT_UNDEFINED, .finalLayout = VK_IMAGE_LAYOUT_TRANSFER_SRC_OPTIMAL
    };
    VkAttachmentReference ref = { 0, VK_IMAGE_LAYOUT_COLOR_ATTACHMENT_OPTIMAL };
    VkSubpassDescription subpass = {
        .pipelineBindPoint = VK_PIPELINE_BIND_POINT_GRAPHICS, .colorAttachmentCount = 1, .pColorAttachments = &ref
    };
    VkSubpassDependency transfer = {
        .srcSubpass = 0, .dstSubpass = VK_SUBPASS_EXTERNAL,
        .srcStageMask = VK_PIPELINE_STAGE_COLOR_ATTACHMENT_OUTPUT_BIT, .dstStageMask = VK_PIPELINE_STAGE_TRANSFER_BIT,
        .srcAccessMask = VK_ACCESS_COLOR_ATTACHMENT_WRITE_BIT, .dstAccessMask = VK_ACCESS_TRANSFER_READ_BIT
    };
    VkRenderPassCreateInfo pc = {
        .sType = VK_STRUCTURE_TYPE_RENDER_PASS_CREATE_INFO, .attachmentCount = 1, .pAttachments = &attachment,
        .subpassCount = 1, .pSubpasses = &subpass, .dependencyCount = 1, .pDependencies = &transfer
    };
    VK(vkCreateRenderPass(device, &pc, NULL, &pass));
    VkFramebufferCreateInfo fc = {
        .sType = VK_STRUCTURE_TYPE_FRAMEBUFFER_CREATE_INFO, .renderPass = pass,
        .attachmentCount = 1, .pAttachments = &target.view, .width = WIDTH, .height = HEIGHT, .layers = 1
    };
    VK(vkCreateFramebuffer(device, &fc, NULL, &framebuffer));
}

static VkShaderModule shader(const char *path)
{
    FILE *file = fopen(path, "rb");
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
        .sType = VK_STRUCTURE_TYPE_PIPELINE_INPUT_ASSEMBLY_STATE_CREATE_INFO, .topology = VK_PRIMITIVE_TOPOLOGY_TRIANGLE_LIST
    };
    VkViewport vp = { 0, 0, WIDTH, HEIGHT, 0, 1 };
    VkRect2D scissor = { { LEFT, TOP }, { RIGHT - LEFT, BOTTOM - TOP } };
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
    VkGraphicsPipelineCreateInfo gp = {
        .sType = VK_STRUCTURE_TYPE_GRAPHICS_PIPELINE_CREATE_INFO, .stageCount = 2, .pStages = stages,
        .pVertexInputState = &vi, .pInputAssemblyState = &ia, .pViewportState = &viewport,
        .pRasterizationState = &raster, .pMultisampleState = &ms, .pColorBlendState = &blend,
        .layout = pipelineLayout, .renderPass = pass
    };
    VK(vkCreateGraphicsPipelines(device, VK_NULL_HANDLE, 1, &gp, NULL, &pipeline));
    for (int i = 0; i < 2; ++i) vkDestroyShaderModule(device, stages[i].module, NULL);
}

static void draw(void)
{
    VkCommandBufferBeginInfo begin = { .sType = VK_STRUCTURE_TYPE_COMMAND_BUFFER_BEGIN_INFO };
    VK(vkBeginCommandBuffer(cmd, &begin));
    VkImageMemoryBarrier barrier = {
        .sType = VK_STRUCTURE_TYPE_IMAGE_MEMORY_BARRIER, .image = texture.handle, .subresourceRange = color,
        .srcQueueFamilyIndex = VK_QUEUE_FAMILY_IGNORED, .dstQueueFamilyIndex = VK_QUEUE_FAMILY_IGNORED,
        .oldLayout = VK_IMAGE_LAYOUT_UNDEFINED, .newLayout = VK_IMAGE_LAYOUT_TRANSFER_DST_OPTIMAL,
        .dstAccessMask = VK_ACCESS_TRANSFER_WRITE_BIT
    };
    vkCmdPipelineBarrier(cmd, VK_PIPELINE_STAGE_TOP_OF_PIPE_BIT, VK_PIPELINE_STAGE_TRANSFER_BIT,
        0, 0, NULL, 0, NULL, 1, &barrier);
    VkBufferImageCopy copy = {
        .imageSubresource = { VK_IMAGE_ASPECT_COLOR_BIT, 0, 0, 1 }, .imageExtent = { 2, 2, 1 }
    };
    vkCmdCopyBufferToImage(cmd, upload.handle, texture.handle, barrier.newLayout, 1, &copy);
    barrier.oldLayout = barrier.newLayout;
    barrier.newLayout = VK_IMAGE_LAYOUT_SHADER_READ_ONLY_OPTIMAL;
    barrier.srcAccessMask = VK_ACCESS_TRANSFER_WRITE_BIT;
    barrier.dstAccessMask = VK_ACCESS_SHADER_READ_BIT;
    vkCmdPipelineBarrier(cmd, VK_PIPELINE_STAGE_TRANSFER_BIT, VK_PIPELINE_STAGE_FRAGMENT_SHADER_BIT,
        0, 0, NULL, 0, NULL, 1, &barrier);

    VkClearValue clear = {0};
    VkRenderPassBeginInfo render = {
        .sType = VK_STRUCTURE_TYPE_RENDER_PASS_BEGIN_INFO, .renderPass = pass, .framebuffer = framebuffer,
        .renderArea = { {0, 0}, {WIDTH, HEIGHT} }, .clearValueCount = 1, .pClearValues = &clear
    };
    vkCmdBeginRenderPass(cmd, &render, VK_SUBPASS_CONTENTS_INLINE);
    vkCmdBindPipeline(cmd, VK_PIPELINE_BIND_POINT_GRAPHICS, pipeline);
    vkCmdBindDescriptorSets(cmd, VK_PIPELINE_BIND_POINT_GRAPHICS, pipelineLayout, 0, 3, sets, 0, NULL);
    vkCmdDraw(cmd, 3, 1, 0, 0);
    vkCmdEndRenderPass(cmd);

    copy.imageExtent.width = WIDTH;
    copy.imageExtent.height = HEIGHT;
    vkCmdCopyImageToBuffer(cmd, target.handle, VK_IMAGE_LAYOUT_TRANSFER_SRC_OPTIMAL, readback.handle, 1, &copy);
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

static bool matches(const char *name)
{
    const unsigned char clear[4] = {0};
    void *mapped;
    VK(vkMapMemory(device, readback.memory, 0, readback.size, 0, &mapped));
    unsigned errors = 0;
    for (int y = 0; y < HEIGHT; ++y) {
        for (int x = 0; x < WIDTH; ++x) {
            const unsigned char *actual = (const unsigned char *)mapped + 4 * (y * WIDTH + x);
            int cell = (x >= WIDTH / 2) + 2 * (y >= HEIGHT / 2);
            bool inside = x >= LEFT && x < RIGHT && y >= TOP && y < BOTTOM;
            const unsigned char *expected = inside && cell != 3 ? texels[cell] : clear;
            if (!memcmp(expected, actual, 4)) continue;
            if (errors++ == 0) {
                fprintf(stderr, "%s (%d,%d): expected %d %d %d %d, got %d %d %d %d\n",
                    name, x, y, expected[0], expected[1], expected[2], expected[3],
                    actual[0], actual[1], actual[2], actual[3]);
            }
        }
    }
    vkUnmapMemory(device, readback.memory);
    printf("%s %s: %u/%u RGBA pixels matched\n", errors ? "FAIL" : "PASS", name, WIDTH * HEIGHT - errors, (unsigned)(WIDTH * HEIGHT));
    return errors == 0;
}

static void cleanup(void)
{
    vkDestroyCommandPool(device, pool, NULL);
    vkDestroyPipeline(device, pipeline, NULL);
    vkDestroyPipelineLayout(device, pipelineLayout, NULL);
    vkDestroyDescriptorPool(device, descriptors, NULL);
    for (int i = 0; i < 3; ++i) vkDestroyDescriptorSetLayout(device, layouts[i], NULL);
    vkDestroySampler(device, sampler, NULL);
    vkDestroyFramebuffer(device, framebuffer, NULL);
    vkDestroyRenderPass(device, pass, NULL);
    Image images[] = { texture, target };
    for (size_t i = 0; i < sizeof(images) / sizeof(*images); ++i) {
        vkDestroyImageView(device, images[i].view, NULL);
        vkDestroyImage(device, images[i].handle, NULL);
        vkFreeMemory(device, images[i].memory, NULL);
    }
    Buffer buffers[] = { vertices, vsParams, psParams, upload, readback };
    for (size_t i = 0; i < sizeof(buffers) / sizeof(*buffers); ++i) {
        vkDestroyBuffer(device, buffers[i].handle, NULL);
        vkFreeMemory(device, buffers[i].memory, NULL);
    }
    vkDestroyDevice(device, NULL);
    vkDestroyInstance(instance, NULL);
}

int main(int argc, char **argv)
{
    if (argc != 2 || (strcmp(argv[1], "pica") && strcmp(argv[1], "gx2"))) fail("Expected pica or gx2");
    bool pica = !strcmp(argv[1], "pica");
    init();
    inputs(pica);
    bindings(pica);
    renderTarget();
    buildPipeline();
    draw();
    bool passed = matches(argv[1]);
    cleanup();
    return passed ? EXIT_SUCCESS : EXIT_FAILURE;
}
