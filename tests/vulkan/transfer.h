// XFR1 supplies the two render targets before the display engine crops,
// rotates and packs them. LCD1's screen bytes are reference data only.
typedef struct {
    Texture source;
    Buffer result;
    unsigned char *expected;
} ScreenTransfer;
static ScreenTransfer screens[2];
static uint32_t lcdFormat;
static VkPipeline computePipeline;
static VkPipelineLayout computeLayout;
static VkDescriptorSetLayout computeBindings;
static VkDescriptorPool computePool;
static VkDescriptorSet computeSets[2];

static void transferPipeline(void)
{
    VkDescriptorSetLayoutBinding bindings[] = {
        { 0, VK_DESCRIPTOR_TYPE_COMBINED_IMAGE_SAMPLER, 1, VK_SHADER_STAGE_COMPUTE_BIT, NULL },
        { 1, VK_DESCRIPTOR_TYPE_STORAGE_IMAGE, 1, VK_SHADER_STAGE_COMPUTE_BIT, NULL }
    };
    VkDescriptorSetLayoutCreateInfo info = {
        .sType = VK_STRUCTURE_TYPE_DESCRIPTOR_SET_LAYOUT_CREATE_INFO, .bindingCount = 2, .pBindings = bindings
    };
    VK(vkCreateDescriptorSetLayout(device, &info, NULL, &computeBindings));
    VkPushConstantRange range = { VK_SHADER_STAGE_COMPUTE_BIT, 0, sizeof(lcdFormat) };
    VkPipelineLayoutCreateInfo layout = {
        .sType = VK_STRUCTURE_TYPE_PIPELINE_LAYOUT_CREATE_INFO, .setLayoutCount = 1, .pSetLayouts = &computeBindings,
        .pushConstantRangeCount = 1, .pPushConstantRanges = &range
    };
    VK(vkCreatePipelineLayout(device, &layout, NULL, &computeLayout));
    VkComputePipelineCreateInfo compute = {
        .sType = VK_STRUCTURE_TYPE_COMPUTE_PIPELINE_CREATE_INFO, .layout = computeLayout,
        .stage = {
            .sType = VK_STRUCTURE_TYPE_PIPELINE_SHADER_STAGE_CREATE_INFO, .stage = VK_SHADER_STAGE_COMPUTE_BIT,
            .module = shader("comp.spv"), .pName = "main"
        }
    };
    VK(vkCreateComputePipelines(device, VK_NULL_HANDLE, 1, &compute, NULL, &computePipeline));
    vkDestroyShaderModule(device, compute.stage.module, NULL);

    VkDescriptorPoolSize sizes[] = {
        { VK_DESCRIPTOR_TYPE_COMBINED_IMAGE_SAMPLER, 2 }, { VK_DESCRIPTOR_TYPE_STORAGE_IMAGE, 2 }
    };
    VkDescriptorPoolCreateInfo poolInfo = {
        .sType = VK_STRUCTURE_TYPE_DESCRIPTOR_POOL_CREATE_INFO, .maxSets = 2, .poolSizeCount = 2, .pPoolSizes = sizes
    };
    VK(vkCreateDescriptorPool(device, &poolInfo, NULL, &computePool));
    VkDescriptorSetLayout pair[] = { computeBindings, computeBindings };
    VkDescriptorSetAllocateInfo alloc = {
        .sType = VK_STRUCTURE_TYPE_DESCRIPTOR_SET_ALLOCATE_INFO, .descriptorPool = computePool,
        .descriptorSetCount = 2, .pSetLayouts = pair
    };
    VK(vkAllocateDescriptorSets(device, &alloc, computeSets));
}

static void prepareTransfer(void)
{
    uint32_t h[4];
    FILE *file = fopen("transfer.bin", "rb");
    if (!file || fread(h, sizeof(h), 1, file) != 1 || memcmp(h, "XFR1", 4)) fail("Missing XFR1 header");
    if (!((h[1] == 240 && h[2] == 400 && h[3] == 1) ||
          (h[1] == 256 && h[2] == 512 && h[3] == 2))) fail("Unsupported display transfer");
    lcdFormat = h[3];
    transferPipeline();
    for (unsigned i = 0; i < 2; ++i) {
        Texture *src = &screens[i].source, *dst = &textures[i];
        src->width = h[1];
        src->height = h[2];
        src->upload = readBuffer(file, VK_BUFFER_USAGE_TRANSFER_SRC_BIT, src->width * src->height * 4);
        src->image = image(src->width, src->height, VK_FORMAT_R8G8B8A8_UNORM,
                           VK_IMAGE_USAGE_TRANSFER_DST_BIT | VK_IMAGE_USAGE_SAMPLED_BIT);
        screens[i].result = buffer(VK_BUFFER_USAGE_TRANSFER_DST_BIT, dst->width * dst->height * 4, NULL);
        VkDescriptorImageInfo input = { dst->sampler, src->image.view, VK_IMAGE_LAYOUT_SHADER_READ_ONLY_OPTIMAL };
        VkDescriptorImageInfo output = { VK_NULL_HANDLE, dst->image.view, VK_IMAGE_LAYOUT_GENERAL };
        VkWriteDescriptorSet writes[] = {
            { .sType = VK_STRUCTURE_TYPE_WRITE_DESCRIPTOR_SET, .dstSet = computeSets[i], .dstBinding = 0,
              .descriptorCount = 1, .descriptorType = VK_DESCRIPTOR_TYPE_COMBINED_IMAGE_SAMPLER, .pImageInfo = &input },
            { .sType = VK_STRUCTURE_TYPE_WRITE_DESCRIPTOR_SET, .dstSet = computeSets[i], .dstBinding = 1,
              .descriptorCount = 1, .descriptorType = VK_DESCRIPTOR_TYPE_STORAGE_IMAGE, .pImageInfo = &output }
        };
        vkUpdateDescriptorSets(device, 2, writes, 0, NULL);
    }
    if (fgetc(file) != EOF || ferror(file)) fail("Unexpected transfer payload length");
    fclose(file);
}

static void transferScreens(void)
{
    vkCmdBindPipeline(cmd, VK_PIPELINE_BIND_POINT_COMPUTE, computePipeline);
    vkCmdPushConstants(cmd, computeLayout, VK_SHADER_STAGE_COMPUTE_BIT, 0, sizeof(lcdFormat), &lcdFormat);
    for (unsigned i = 0; i < 2; ++i) {
        uploadTexture(&screens[i].source, VK_PIPELINE_STAGE_COMPUTE_SHADER_BIT);
        const Texture *dst = &textures[i];
        VkImageMemoryBarrier barrier = {
            .sType = VK_STRUCTURE_TYPE_IMAGE_MEMORY_BARRIER, .image = dst->image.handle, .subresourceRange = color,
            .srcQueueFamilyIndex = VK_QUEUE_FAMILY_IGNORED, .dstQueueFamilyIndex = VK_QUEUE_FAMILY_IGNORED,
            .oldLayout = VK_IMAGE_LAYOUT_UNDEFINED, .newLayout = VK_IMAGE_LAYOUT_GENERAL,
            .dstAccessMask = VK_ACCESS_SHADER_WRITE_BIT
        };
        vkCmdPipelineBarrier(cmd, VK_PIPELINE_STAGE_TOP_OF_PIPE_BIT, VK_PIPELINE_STAGE_COMPUTE_SHADER_BIT,
            0, 0, NULL, 0, NULL, 1, &barrier);
        vkCmdBindDescriptorSets(cmd, VK_PIPELINE_BIND_POINT_COMPUTE, computeLayout, 0, 1, &computeSets[i], 0, NULL);
        vkCmdDispatch(cmd, (dst->width + 7) / 8, (dst->height + 7) / 8, 1);

        barrier.oldLayout = VK_IMAGE_LAYOUT_GENERAL;
        barrier.newLayout = VK_IMAGE_LAYOUT_TRANSFER_SRC_OPTIMAL;
        barrier.srcAccessMask = VK_ACCESS_SHADER_WRITE_BIT;
        barrier.dstAccessMask = VK_ACCESS_TRANSFER_READ_BIT;
        vkCmdPipelineBarrier(cmd, VK_PIPELINE_STAGE_COMPUTE_SHADER_BIT, VK_PIPELINE_STAGE_TRANSFER_BIT,
            0, 0, NULL, 0, NULL, 1, &barrier);
        VkBufferImageCopy copy = {
            .imageSubresource = { VK_IMAGE_ASPECT_COLOR_BIT, 0, 0, 1 },
            .imageExtent = { dst->width, dst->height, 1 }
        };
        vkCmdCopyImageToBuffer(cmd, dst->image.handle, barrier.newLayout, screens[i].result.handle, 1, &copy);

        barrier.oldLayout = VK_IMAGE_LAYOUT_TRANSFER_SRC_OPTIMAL;
        barrier.newLayout = VK_IMAGE_LAYOUT_SHADER_READ_ONLY_OPTIMAL;
        barrier.srcAccessMask = VK_ACCESS_TRANSFER_READ_BIT | VK_ACCESS_SHADER_WRITE_BIT;
        barrier.dstAccessMask = VK_ACCESS_SHADER_READ_BIT;
        vkCmdPipelineBarrier(cmd, VK_PIPELINE_STAGE_TRANSFER_BIT | VK_PIPELINE_STAGE_COMPUTE_SHADER_BIT,
            VK_PIPELINE_STAGE_FRAGMENT_SHADER_BIT, 0, 0, NULL, 0, NULL, 1, &barrier);
    }
}

static bool checkTransfers(void)
{
    bool passed = true;
    for (unsigned i = 0; i < 2; ++i) {
        const ScreenTransfer *s = &screens[i];
        void *mapped;
        VK(vkMapMemory(device, s->result.memory, 0, s->result.size, 0, &mapped));
        const char *name = i ? "bottom" : "top";
        unsigned pixels = textures[i].width * textures[i].height;
        unsigned errors = 0;
        for (unsigned p = 0; p < pixels; ++p) {
            if (!memcmp((unsigned char *)mapped + 4 * p, s->expected + 4 * p, 4)) continue;
            if (!errors++) fprintf(stderr, "%s first mismatch at (%u,%u)\n", name,
                                   p % textures[i].width, p / textures[i].width);
        }
        vkUnmapMemory(device, s->result.memory);
        if (errors) passed = false;
        printf("%s %s: %u/%u exact RGBA pixels\n", errors ? "FAIL" : "PASS", name, pixels - errors, pixels);
    }
    return passed;
}

static void destroyTransfer(void)
{
    vkDestroyPipeline(device, computePipeline, NULL);
    vkDestroyPipelineLayout(device, computeLayout, NULL);
    vkDestroyDescriptorPool(device, computePool, NULL);
    vkDestroyDescriptorSetLayout(device, computeBindings, NULL);
    for (unsigned i = 0; i < 2; ++i) {
        const ScreenTransfer *s = &screens[i];
        vkDestroyImageView(device, s->source.image.view, NULL);
        vkDestroyImage(device, s->source.image.handle, NULL);
        vkFreeMemory(device, s->source.image.memory, NULL);
        vkDestroyBuffer(device, s->source.upload.handle, NULL);
        vkFreeMemory(device, s->source.upload.memory, NULL);
        vkDestroyBuffer(device, s->result.handle, NULL);
        vkFreeMemory(device, s->result.memory, NULL);
        free(s->expected);
    }
}
