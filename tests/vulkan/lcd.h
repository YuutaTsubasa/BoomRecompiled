// LCD1 stores the two uploaded RGBA images and the bottom-up OpenGL result.
enum { LCD_WIDTH = 1280, LCD_HEIGHT = 720, MAX_LAYERS = 32 };
typedef struct {
    uint32_t touch, style, sx, sy, sw, sh, x, y, w, h;
} Layer;
typedef struct {
    float sx, sy, sw, sh;
    int32_t style;
    float width, height;
    int32_t rotated;
} LayerParams;
_Static_assert(sizeof(Layer) == 40 && sizeof(LayerParams) == 32, "LCD layout");
static Layer layers[MAX_LAYERS];
static uint32_t layerCount, rotatedScale;

static bool fits(uint32_t start, uint32_t length, uint32_t limit)
{
    return length && length <= limit && start <= limit - length;
}

static void readLcd(void)
{
    uint32_t header[3];
    FILE *file = fopen("lcd.bin", "rb");
    if (!file || fread(header, sizeof(header), 1, file) != 1 || header[0] != 0x3144434c ||
        header[1] > 4 || !header[2] || header[2] > MAX_LAYERS) fail("Invalid LCD1 header");
    rotatedScale = header[1];
    layerCount = header[2];
    if (withTransfer && rotatedScale) fail("Transfer needs native LCD references");
    if (fread(layers, sizeof(Layer), layerCount, file) != layerCount) fail("Truncated LCD layers");
    for (uint32_t i = 0; i < layerCount; ++i) {
        const Layer *l = &layers[i];
        if (l->touch > 1 || l->style > 10 || l->style == 5 || (l->style >= 7 && !l->touch) ||
            !fits(l->sx, l->sw, l->touch ? 320 : 400) || !fits(l->sy, l->sh, 240) ||
            !fits(l->x, l->w, LCD_WIDTH) || !fits(l->y, l->h, LCD_HEIGHT)) fail("Invalid LCD layer");
    }
    targetWidth = LCD_WIDTH;
    targetHeight = LCD_HEIGHT;
    textureCount = 2;
    textures[0].width = rotatedScale ? 240 * rotatedScale : 400;
    textures[0].height = rotatedScale ? 400 * rotatedScale : 240;
    textures[1].width = 320;
    textures[1].height = 240;
    for (uint32_t i = 0; i < textureCount; ++i) {
        Texture *t = &textures[i];
        t->params = 6; // Linear min/mag, clamp to edge.
        size_t bytes = t->width * t->height * 4;
        if (withTransfer) screens[i].expected = readBytes(file, bytes);
        else t->upload = readBuffer(file, VK_BUFFER_USAGE_TRANSFER_SRC_BIT, bytes);
    }
    reference = readBytes(file, targetWidth * targetHeight * 4);
    bool varied = false;
    for (size_t i = 0; i < (size_t)targetWidth * targetHeight * 4; i += 4) {
        if (reference[i + 3] != 255) fail("Expected opaque LCD output");
        if (memcmp(reference, reference + i, 3)) varied = true;
    }
    if (!varied) fail("Empty or uniform LCD reference");
    if (fgetc(file) != EOF || ferror(file)) fail("Invalid LCD payload length");
    fclose(file);
}

static void bindLcd(void)
{
    const VkDescriptorType type = VK_DESCRIPTOR_TYPE_COMBINED_IMAGE_SAMPLER;
    VkDescriptorSetLayoutBinding sampler = { 0, type, 1, VK_SHADER_STAGE_FRAGMENT_BIT, NULL };
    VkDescriptorSetLayoutCreateInfo info = {
        .sType = VK_STRUCTURE_TYPE_DESCRIPTOR_SET_LAYOUT_CREATE_INFO, .bindingCount = 1, .pBindings = &sampler
    };
    VK(vkCreateDescriptorSetLayout(device, &info, NULL, &layouts[0]));
    VkPushConstantRange range = { VK_SHADER_STAGE_FRAGMENT_BIT, 0, sizeof(LayerParams) };
    VkPipelineLayoutCreateInfo layout = {
        .sType = VK_STRUCTURE_TYPE_PIPELINE_LAYOUT_CREATE_INFO, .setLayoutCount = 1, .pSetLayouts = layouts,
        .pushConstantRangeCount = 1, .pPushConstantRanges = &range
    };
    VK(vkCreatePipelineLayout(device, &layout, NULL, &pipelineLayout));
    VkDescriptorPoolSize size = { type, textureCount };
    VkDescriptorPoolCreateInfo dc = {
        .sType = VK_STRUCTURE_TYPE_DESCRIPTOR_POOL_CREATE_INFO, .maxSets = textureCount,
        .poolSizeCount = 1, .pPoolSizes = &size
    };
    VK(vkCreateDescriptorPool(device, &dc, NULL, &descriptors));
    VkDescriptorSetLayout lcdLayouts[] = { layouts[0], layouts[0] };
    VkDescriptorSetAllocateInfo ai = {
        .sType = VK_STRUCTURE_TYPE_DESCRIPTOR_SET_ALLOCATE_INFO, .descriptorPool = descriptors,
        .descriptorSetCount = textureCount, .pSetLayouts = lcdLayouts
    };
    VK(vkAllocateDescriptorSets(device, &ai, sets));
    for (uint32_t i = 0; i < textureCount; ++i) {
        VkDescriptorImageInfo imageInfo = {
            textures[i].sampler, textures[i].image.view, VK_IMAGE_LAYOUT_SHADER_READ_ONLY_OPTIMAL
        };
        VkWriteDescriptorSet write = {
            .sType = VK_STRUCTURE_TYPE_WRITE_DESCRIPTOR_SET, .dstSet = sets[i],
            .descriptorCount = 1, .descriptorType = type, .pImageInfo = &imageInfo
        };
        vkUpdateDescriptorSets(device, 1, &write, 0, NULL);
    }
}

static void drawLcd(void)
{
    for (uint32_t i = 0; i < layerCount; ++i) {
        const Layer *l = &layers[i];
        // Match the reference's bottom-up row order, including the letterbox.
        VkViewport vp = {
            (float)l->x, (float)(LCD_HEIGHT - l->y - l->h), (float)l->w, (float)l->h, 0, 1
        };
        LayerParams args = {
            (float)l->sx, (float)l->sy, (float)l->sw, (float)l->sh,
            (int32_t)l->style, (float)l->w, (float)l->h, !l->touch && rotatedScale
        };
        vkCmdSetViewport(cmd, 0, 1, &vp);
        vkCmdBindDescriptorSets(cmd, VK_PIPELINE_BIND_POINT_GRAPHICS, pipelineLayout, 0, 1, &sets[l->touch], 0, NULL);
        vkCmdPushConstants(cmd, pipelineLayout, VK_SHADER_STAGE_FRAGMENT_BIT, 0, sizeof(args), &args);
        vkCmdDraw(cmd, 3, 1, 0, 0);
    }
}
