// The translator knows which banks and texture types each stage actually uses.
// Layouts contain only those bindings. Stale slots from previous draws are ignored.
typedef struct {
    U slot;
    int kind;
    VkShaderStageFlags stage;
} Binding;
typedef struct {
    VkDescriptorSetLayout sets[3];
    VkPipelineLayout layout;
    Binding bindings[SLOTS*2];
    U count;
} Resources;
static Resources resources[MAX_PROGRAMS];

API void boomBinding(U p,int stage,int slot,int kind)
{
    REQUIRE(p && p <= programCount && (U)stage < 2 && (U)slot < SLOTS && kind >= -1 && kind <= 6);
    Resources *r = &resources[p];
    REQUIRE(!r->layout && r->count < SLOTS*2);
    r->bindings[r->count++] = (Binding){slot,kind,stage ? VK_SHADER_STAGE_FRAGMENT_BIT : VK_SHADER_STAGE_VERTEX_BIT};
}

static void initLayouts(void)
{
    VkDescriptorPoolSize sizes[] = {
        {VK_DESCRIPTOR_TYPE_STORAGE_BUFFER,DRAW_LIMIT*(SLOTS+1)},
        {VK_DESCRIPTOR_TYPE_UNIFORM_BUFFER,DRAW_LIMIT},
        {VK_DESCRIPTOR_TYPE_COMBINED_IMAGE_SAMPLER,DRAW_LIMIT*(SLOTS+1)}
    };
    VkDescriptorPoolCreateInfo info = { .sType = VK_STRUCTURE_TYPE_DESCRIPTOR_POOL_CREATE_INFO,
        .poolSizeCount = 3, .pPoolSizes = sizes, .maxSets = DRAW_LIMIT*3 };
    VK(vkCreateDescriptorPool(device,&info,NULL,&descriptors));
}

static void destroyLayout(Resources *r)
{
    vkDestroyPipelineLayout(device,r->layout,NULL);
    for (U i = 0; i < 3; ++i) vkDestroyDescriptorSetLayout(device,r->sets[i],NULL);
}

static VkResult createLayout(Resources *r)
{
    VkDescriptorSetLayoutBinding slots[3][SLOTS];
    U counts[3] = {0,0,2};
    for (U i = 0; i < r->count; ++i) {
        Binding b = r->bindings[i];
        U set = b.kind >= 0;
        if (counts[set] >= SLOTS) return VK_ERROR_INITIALIZATION_FAILED;
        slots[set][counts[set]++] = (VkDescriptorSetLayoutBinding){ .binding = b.slot,
            .descriptorType = set ? VK_DESCRIPTOR_TYPE_COMBINED_IMAGE_SAMPLER : VK_DESCRIPTOR_TYPE_STORAGE_BUFFER,
            .descriptorCount = 1, .stageFlags = b.stage };
    }
    slots[2][0] = (VkDescriptorSetLayoutBinding){0,VK_DESCRIPTOR_TYPE_STORAGE_BUFFER,1,VK_SHADER_STAGE_VERTEX_BIT,NULL};
    slots[2][1] = (VkDescriptorSetLayoutBinding){1,VK_DESCRIPTOR_TYPE_UNIFORM_BUFFER,1,VK_SHADER_STAGE_FRAGMENT_BIT,NULL};
    for (U i = 0; i < 3; ++i) {
        VkDescriptorSetLayoutCreateInfo set = { .sType = VK_STRUCTURE_TYPE_DESCRIPTOR_SET_LAYOUT_CREATE_INFO,
            .bindingCount = counts[i], .pBindings = slots[i] };
        VkDescriptorSetLayout handle;
        VkResult status = vkCreateDescriptorSetLayout(device,&set,NULL,&handle);
        if (status) return status;
        r->sets[i] = handle;
    }
    VkPipelineLayoutCreateInfo info = { .sType = VK_STRUCTURE_TYPE_PIPELINE_LAYOUT_CREATE_INFO,
        .setLayoutCount = 3, .pSetLayouts = r->sets };
    VkPipelineLayout handle;
    VkResult status = vkCreatePipelineLayout(device,&info,NULL,&handle);
    if (!status) r->layout = handle;
    return status;
}

static void buildLayout(Resources *r)
{
    if (!r->layout) VK(createLayout(r));
}

// Large vertex buffers use whole-buffer bindings. Shaders read them through
// readonly storage blocks, so draws can share a snapshot until a write or submit.
// Streamed subranges keep their individual uploads and descriptor bounds.
static bool hasStorageSnapshot(Range span)
{
    Buffer *b = &buffers[span.id];
    return span.length && !span.offset && span.length == b->size && b->batch == stagingBatch;
}

static VkDescriptorBufferInfo storageInfo(Range span)
{
    static const U zero[4] = {0};
    if (!span.length) return upload(zero,sizeof zero);
    Buffer *b = &buffers[span.id];
    if (!span.offset && span.length == b->size) return uploadBuffer(b);
    return upload(b->data+span.offset,span.length);
}

static void bindResources(Resources *r,VkDeviceSize indexBytes)
{
    // Reserve the entire draw at once so recycling the arena cannot invalidate
    // a preceding descriptor or vertex range belonging to the same draw.
    VkDeviceSize reused = 0;
    VkDeviceSize bytes = aligned(sizeof fetch)+aligned(sizeof alpha)+aligned(indexBytes);
    for (U i = 0; i < r->count; ++i) {
        Binding b = r->bindings[i];
        if (b.kind >= 0) continue;
        Range span = ranges[b.slot];
        REQUIRE(span.offset+span.length <= buffers[span.id].size);
        bytes += aligned(span.length ? span.length : 16);
        if (hasStorageSnapshot(span)) reused += aligned(span.length);
    }
    // A reserve that flushes starts at offset zero with no cached snapshots.
    REQUIRE(bytes <= ARENA);
    reserve(bytes-reused);
    READY();
    ++draws;
    VkDescriptorSet bound[3];
    VkDescriptorSetAllocateInfo alloc = { .sType = VK_STRUCTURE_TYPE_DESCRIPTOR_SET_ALLOCATE_INFO,
        .descriptorPool = descriptors, .descriptorSetCount = 3, .pSetLayouts = r->sets };
    VK(vkAllocateDescriptorSets(device,&alloc,bound));
    VkWriteDescriptorSet writes[SLOTS*2+2];
    VkDescriptorBufferInfo data[SLOTS+2];
    VkDescriptorImageInfo sampled[SLOTS];
    // Keep this order in sync with TexKind in ShaderDecompiler.cs.
    static const VkImageViewType types[] = { VK_IMAGE_VIEW_TYPE_2D,VK_IMAGE_VIEW_TYPE_2D_ARRAY,
        VK_IMAGE_VIEW_TYPE_3D,VK_IMAGE_VIEW_TYPE_CUBE,VK_IMAGE_VIEW_TYPE_1D,
        VK_IMAGE_VIEW_TYPE_2D,VK_IMAGE_VIEW_TYPE_2D_ARRAY };
    for (U i = 0; i < r->count; ++i) {
        Binding b = r->bindings[i];
        VkWriteDescriptorSet write = { .sType = VK_STRUCTURE_TYPE_WRITE_DESCRIPTOR_SET,
            .dstBinding = b.slot, .descriptorCount = 1 };
        if (b.kind < 0) {
            Range span = ranges[b.slot];
            data[b.slot] = storageInfo(span);
            write.dstSet = bound[0];
            write.descriptorType = VK_DESCRIPTOR_TYPE_STORAGE_BUFFER;
            write.pBufferInfo = &data[b.slot];
        } else {
            sampleTexture(b.slot,types[b.kind],b.kind >= 5,&sampled[b.slot]);
            READY();
            write.dstSet = bound[1];
            write.descriptorType = VK_DESCRIPTOR_TYPE_COMBINED_IMAGE_SAMPLER;
            write.pImageInfo = &sampled[b.slot];
        }
        writes[i] = write;
    }
    data[SLOTS] = upload(fetch,sizeof fetch);
    data[SLOTS+1] = upload(&alpha,sizeof alpha);
    for (U i = 0; i < 2; ++i) {
        writes[r->count+i] = (VkWriteDescriptorSet){ .sType = VK_STRUCTURE_TYPE_WRITE_DESCRIPTOR_SET,
            .dstSet = bound[2], .dstBinding = i, .descriptorCount = 1, .pBufferInfo = &data[SLOTS+i],
            .descriptorType = i ? VK_DESCRIPTOR_TYPE_UNIFORM_BUFFER : VK_DESCRIPTOR_TYPE_STORAGE_BUFFER };
    }
    vkUpdateDescriptorSets(device,r->count+2,writes,0,NULL);
    vkCmdBindDescriptorSets(cmd,VK_PIPELINE_BIND_POINT_GRAPHICS,r->layout,0,3,bound,0,NULL);
}
