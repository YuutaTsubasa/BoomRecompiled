// Optional D24S8 attachment for the headless PICA pair runner.
typedef struct {
    uint32_t test, stencil, operations, cull;
} DepthState;

static bool withDepth;
static DepthState zStates[2];
static Image zImage;
static Buffer zInitial, zReadback;
static VkBufferImageCopy zRegions[2];
static uint32_t *zReference[2];
static uint32_t *zPrevious;
static const VkPipelineStageFlags depthStages =
    VK_PIPELINE_STAGE_EARLY_FRAGMENT_TESTS_BIT | VK_PIPELINE_STAGE_LATE_FRAGMENT_TESTS_BIT;

static void readDepth(void)
{
    _Static_assert(sizeof(DepthState) == 16, "Unexpected depth state layout");
    FILE *file = fopen("depth.bin", "rb");
    char magic[4];
    if (!file || fread(magic, 1, 4, file) != 4 || memcmp(magic, "PDS1", 4) ||
        fread(zStates, sizeof(DepthState), 2, file) != 2) fail("Expected two PDS1 depth states");
    if (zStates[0].cull > 3 || zStates[1].cull > 3) fail("Invalid face configuration");

    size_t count = (size_t)targetWidth * targetHeight;
    uint32_t *packed = readBytes(file, count * 4);
    for (int i = 0; i < 2; ++i) zReference[i] = readBytes(file, count * 4);
    if (fgetc(file) != EOF || ferror(file)) fail("Unexpected data after depth references");
    fclose(file);

    // GL packs depth above stencil. Vulkan transfers X8_D24 and S8 as separate aspects.
    uint32_t *planes = malloc(count * 5);
    if (!planes) fail("Depth upload allocation failed");
    unsigned char *stencil = (unsigned char *)(planes + count);
    for (size_t i = 0; i < count; ++i) {
        planes[i] = packed[i] >> 8;
        stencil[i] = (unsigned char)packed[i];
    }
    zPrevious = packed;
    zInitial = buffer(VK_BUFFER_USAGE_TRANSFER_SRC_BIT, count * 5, planes);
    free(planes);
    zReadback = buffer(VK_BUFFER_USAGE_TRANSFER_DST_BIT, count * 5, NULL);
    zRegions[0] = (VkBufferImageCopy){
        .imageSubresource = { VK_IMAGE_ASPECT_DEPTH_BIT, 0, 0, 1 }, .imageExtent = {targetWidth, targetHeight, 1}
    };
    zRegions[1] = zRegions[0];
    zRegions[1].bufferOffset = count * 4;
    zRegions[1].imageSubresource.aspectMask = VK_IMAGE_ASPECT_STENCIL_BIT;

    VkImageUsageFlags usage = VK_IMAGE_USAGE_DEPTH_STENCIL_ATTACHMENT_BIT |
        VK_IMAGE_USAGE_TRANSFER_DST_BIT | VK_IMAGE_USAGE_TRANSFER_SRC_BIT;
    VkImageFormatProperties support;
    if (vkGetPhysicalDeviceImageFormatProperties(gpu, VK_FORMAT_D24_UNORM_S8_UINT, VK_IMAGE_TYPE_2D,
        VK_IMAGE_TILING_OPTIMAL, usage, 0, &support) != VK_SUCCESS) fail("D24S8 transfer support required");
    zImage = image(targetWidth, targetHeight, usage);
}

static VkPipelineDepthStencilStateCreateInfo depthPipeline(VkPipelineRasterizationStateCreateInfo *raster)
{
    static const VkCompareOp compare[] = {
        VK_COMPARE_OP_NEVER, VK_COMPARE_OP_ALWAYS, VK_COMPARE_OP_EQUAL, VK_COMPARE_OP_NOT_EQUAL,
        VK_COMPARE_OP_LESS, VK_COMPARE_OP_LESS_OR_EQUAL, VK_COMPARE_OP_GREATER, VK_COMPARE_OP_GREATER_OR_EQUAL
    };
    static const VkStencilOp op[] = {
        VK_STENCIL_OP_KEEP, VK_STENCIL_OP_ZERO, VK_STENCIL_OP_REPLACE, VK_STENCIL_OP_INCREMENT_AND_CLAMP,
        VK_STENCIL_OP_DECREMENT_AND_CLAMP, VK_STENCIL_OP_INVERT, VK_STENCIL_OP_INCREMENT_AND_WRAP, VK_STENCIL_OP_DECREMENT_AND_WRAP
    };
    DepthState s = zStates[second() ? 1 : 0];
    if (s.cull == 1 || s.cull == 2) {
        raster->cullMode = VK_CULL_MODE_BACK_BIT;
        // A positive-height viewport reverses GL's window-space winding in Vulkan.
        raster->frontFace = s.cull == 1 ? VK_FRONT_FACE_COUNTER_CLOCKWISE : VK_FRONT_FACE_CLOCKWISE;
    }
    VkStencilOpState face = {
        .failOp = op[s.operations & 7], .depthFailOp = op[(s.operations >> 4) & 7],
        .passOp = op[(s.operations >> 8) & 7], .compareOp = compare[(s.stencil >> 4) & 7],
        .compareMask = s.stencil >> 24, .writeMask = (s.stencil >> 8) & 255, .reference = (s.stencil >> 16) & 255
    };
    return (VkPipelineDepthStencilStateCreateInfo){
        .sType = VK_STRUCTURE_TYPE_PIPELINE_DEPTH_STENCIL_STATE_CREATE_INFO,
        .depthTestEnable = s.test & 1, .depthWriteEnable = (s.test >> 12) & 1,
        .depthCompareOp = compare[(s.test >> 4) & 7],
        .stencilTestEnable = s.stencil & 1, .front = face, .back = face
    };
}

static bool matchesDepth(const char *name)
{
    void *mapped;
    VK(vkMapMemory(device, zReadback.memory, 0, zReadback.size, 0, &mapped));
    const uint32_t *depth = mapped, *expected = zReference[second() ? 1 : 0];
    uint32_t count = targetWidth * targetHeight;
    const unsigned char *stencil = (const unsigned char *)(depth + count);
    unsigned depthErrors = 0, stencilErrors = 0, maxDelta = 0, rounded = 0, changed = 0, mismatched = 0;
    for (uint32_t i = 0; i < count; ++i) {
        uint32_t actual = depth[i] & 0xffffff;
        uint32_t prior = second() ? zReference[0][i] >> 8 : zPrevious[i] >> 8;
        bool updated = (expected[i] >> 8) != prior;
        if (updated) ++changed;
        if (updated != (actual != (zPrevious[i] >> 8))) ++mismatched;
        zPrevious[i] = actual << 8;
        unsigned delta = (unsigned)abs((int)actual - (int)(expected[i] >> 8));
        if (delta > maxDelta) maxDelta = delta;
        if (delta > 1) ++depthErrors;
        if (delta == 1) ++rounded;
        if (stencil[i] != (unsigned char)expected[i]) ++stencilErrors;
    }
    vkUnmapMemory(device, zReadback.memory);
    bool passDepth = !depthErrors && !stencilErrors && !mismatched;
    printf("%s %s D24S8: %u changed, %u change mismatches, max delta %u, one-step %u, depth errors %u, stencil errors %u\n",
        passDepth ? "PASS" : "FAIL", name, changed, mismatched, maxDelta, rounded, depthErrors, stencilErrors);
    return passDepth;
}

static void destroyDepth(void)
{
    vkDestroyImageView(device, zImage.view, NULL);
    vkDestroyImage(device, zImage.handle, NULL);
    vkFreeMemory(device, zImage.memory, NULL);
    vkDestroyBuffer(device, zInitial.handle, NULL);
    vkFreeMemory(device, zInitial.memory, NULL);
    vkDestroyBuffer(device, zReadback.handle, NULL);
    vkFreeMemory(device, zReadback.memory, NULL);
    free(zReference[0]);
    free(zReference[1]);
    free(zPrevious);
}
