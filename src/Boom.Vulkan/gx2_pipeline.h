#include "gx2_state.h"
#include "programs.h"
#include "gx2_resources.h"

typedef struct { DrawState key; VkPipeline pipeline; } Pipeline;
static Pipeline cache[16384];
static U pipelines;

static VkPipelineCache driverCache;

// The host verifies the file checksum and driver build before supplying a blob.
// Reject foreign hardware and invalid headers before passing any data to the driver.
API U boomPipelineCount(void) { return pipelines; }
API U boomDriverVersion(void) { return properties.driverVersion; }
API U boomOpenCache(const void *bytes,U size)
{
    if (driverCache) return 0;
    VkPipelineCacheCreateInfo info = { .sType = VK_STRUCTURE_TYPE_PIPELINE_CACHE_CREATE_INFO };
    if (bytes && size >= sizeof(VkPipelineCacheHeaderVersionOne)) {
        VkPipelineCacheHeaderVersionOne header;
        memcpy(&header,bytes,sizeof header);
        if (header.headerSize == sizeof header && header.headerVersion == VK_PIPELINE_CACHE_HEADER_VERSION_ONE &&
            header.vendorID == properties.vendorID && header.deviceID == properties.deviceID &&
            !memcmp(header.pipelineCacheUUID,properties.pipelineCacheUUID,VK_UUID_SIZE)) {
            info.initialDataSize = size;
            info.pInitialData = bytes;
            if (!vkCreatePipelineCache(device,&info,NULL,&driverCache)) return size;
            info.initialDataSize = 0;
            info.pInitialData = NULL;
        }
    }
    if (vkCreatePipelineCache(device,&info,NULL,&driverCache)) driverCache = VK_NULL_HANDLE;
    return 0;
}

API U boomReadCache(void *bytes,U capacity)
{
    size_t size = capacity;
    if (!driverCache || vkGetPipelineCacheData(device,driverCache,&size,bytes) || size > UINT32_MAX) return 0;
    return (U)size;
}

static VkResult createPipeline(DrawState key,VkPipelineLayout layout,Program p,VkPipeline *out)
{
    VkPipelineShaderStageCreateInfo stages[] = {
        { .sType = VK_STRUCTURE_TYPE_PIPELINE_SHADER_STAGE_CREATE_INFO, .pName = "main",
          .stage = VK_SHADER_STAGE_VERTEX_BIT, .module = p.vs },
        { .sType = VK_STRUCTURE_TYPE_PIPELINE_SHADER_STAGE_CREATE_INFO, .pName = "main",
          .stage = VK_SHADER_STAGE_FRAGMENT_BIT, .module = p.fs }
    };
    VkPipelineVertexInputStateCreateInfo input = { .sType = VK_STRUCTURE_TYPE_PIPELINE_VERTEX_INPUT_STATE_CREATE_INFO };
    VkPipelineInputAssemblyStateCreateInfo assembly = { .sType = VK_STRUCTURE_TYPE_PIPELINE_INPUT_ASSEMBLY_STATE_CREATE_INFO,
        .topology = key.topology, .primitiveRestartEnable = key.restart };
    VkPipelineViewportStateCreateInfo view = { .sType = VK_STRUCTURE_TYPE_PIPELINE_VIEWPORT_STATE_CREATE_INFO,
        .viewportCount = 1, .scissorCount = 1 };
    VkPipelineRasterizationStateCreateInfo raster = { .sType = VK_STRUCTURE_TYPE_PIPELINE_RASTERIZATION_STATE_CREATE_INFO,
        .lineWidth = 1, .frontFace = key.front, .cullMode = key.cull,
        .depthClampEnable = key.clamp, .depthBiasEnable = key.bias };
    VkPipelineMultisampleStateCreateInfo samples = { .sType = VK_STRUCTURE_TYPE_PIPELINE_MULTISAMPLE_STATE_CREATE_INFO,
        .rasterizationSamples = VK_SAMPLE_COUNT_1_BIT, .alphaToCoverageEnable = key.coverage };
    VkPipelineDepthStencilStateCreateInfo depth = { .sType = VK_STRUCTURE_TYPE_PIPELINE_DEPTH_STENCIL_STATE_CREATE_INFO,
        .depthTestEnable = key.depthTest, .depthWriteEnable = key.depthTest && key.write, .depthCompareOp = key.compare,
        .stencilTestEnable = key.stencil, .front = key.sides[0], .back = key.sides[1] };
    VkPipelineColorBlendStateCreateInfo color = { .sType = VK_STRUCTURE_TYPE_PIPELINE_COLOR_BLEND_STATE_CREATE_INFO,
        .attachmentCount = key.targets, .pAttachments = key.blend };
    VkDynamicState states[] = { VK_DYNAMIC_STATE_VIEWPORT,VK_DYNAMIC_STATE_SCISSOR,VK_DYNAMIC_STATE_BLEND_CONSTANTS,
        VK_DYNAMIC_STATE_DEPTH_BIAS,VK_DYNAMIC_STATE_CULL_MODE,VK_DYNAMIC_STATE_FRONT_FACE,
        VK_DYNAMIC_STATE_STENCIL_REFERENCE };
    VkPipelineDynamicStateCreateInfo dyn = { .sType = VK_STRUCTURE_TYPE_PIPELINE_DYNAMIC_STATE_CREATE_INFO,
        .dynamicStateCount = sizeof states / sizeof *states, .pDynamicStates = states };
    VkPipelineRenderingCreateInfo render = { .sType = VK_STRUCTURE_TYPE_PIPELINE_RENDERING_CREATE_INFO,
        .colorAttachmentCount = key.targets, .pColorAttachmentFormats = key.color,
        .depthAttachmentFormat = key.depth, .stencilAttachmentFormat = key.stencilFormat };
    VkGraphicsPipelineCreateInfo info = { .sType = VK_STRUCTURE_TYPE_GRAPHICS_PIPELINE_CREATE_INFO,
        .pNext = &render, .stageCount = 2, .pStages = stages, .layout = layout,
        .pVertexInputState = &input, .pInputAssemblyState = &assembly, .pViewportState = &view,
        .pRasterizationState = &raster, .pMultisampleState = &samples, .pDepthStencilState = &depth,
        .pColorBlendState = &color, .pDynamicState = &dyn };
    return vkCreateGraphicsPipelines(device,driverCache,1,&info,NULL,out);
}

#include "gx2_lookahead.h"

static void closePipelines(void)
{
    closeVariants();
    vkDestroyPipelineCache(device,driverCache,NULL);
    for (U i = 0; i < pipelines; ++i) vkDestroyPipeline(device,cache[i].pipeline,NULL);
    for (U i = 0; i < moduleCount; ++i) {
        vkDestroyShaderModule(device,modules[i].module,NULL);
        free(modules[i].source);
    }
    for (U p = 1; p <= programCount; ++p) destroyLayout(resources+p);
    for (U i = 1; i <= countBuffers; ++i) free(buffers[i].data);
}

static void pipeline(DrawState key,VkPipelineLayout layout)
{
    if (!key.stencilFormat) key.stencil = false;
    if (!key.stencil) memset(key.sides,0,sizeof key.sides);
    if (!key.depth) key.depthTest = false;
    if (!key.depthTest) { key.write = false; key.compare = VK_COMPARE_OP_ALWAYS; }
    key.cull = VK_CULL_MODE_NONE;
    key.front = VK_FRONT_FACE_COUNTER_CLOCKWISE;
    key.sides[0].reference = key.sides[1].reference = 0;
    for (U i = 0; i < COLORS; ++i) {
        if (!key.color[i]) memset(&key.blend[i],0,sizeof key.blend[i]);
        else if (!key.blend[i].blendEnable)
            key.blend[i] = (VkPipelineColorBlendAttachmentState){ .colorWriteMask = key.blend[i].colorWriteMask };
    }
    for (U i = 0; i < pipelines; ++i) if (!memcmp(&cache[i].key,&key,sizeof key)) {
        vkCmdBindPipeline(cmd,VK_PIPELINE_BIND_POINT_GRAPHICS,cache[i].pipeline);
        return;
    }
    REQUIRE(pipelines < sizeof cache / sizeof *cache);
    Program p = programs[key.program];
    Pipeline *entry = cache+pipelines;
    entry->pipeline = takeVariant(key,p);
    if (!entry->pipeline) VK(createPipeline(key,layout,p,&entry->pipeline));
    entry->key = key;
    ++pipelines;
    vkCmdBindPipeline(cmd,VK_PIPELINE_BIND_POINT_GRAPHICS,entry->pipeline);
}

static void attach(U id,U slice,VkExtent2D *size,VkRenderingAttachmentInfo *info)
{
    Image *t = images+id;
    REQUIRE(t->image);
    bool depth = t->aspect & VK_IMAGE_ASPECT_DEPTH_BIT;
    VkImageView view = attachmentView(t,slice);
    READY();
    transition(t,depth ? VK_IMAGE_LAYOUT_DEPTH_STENCIL_ATTACHMENT_OPTIMAL : VK_IMAGE_LAYOUT_COLOR_ATTACHMENT_OPTIMAL);
    *info = (VkRenderingAttachmentInfo){ .sType = VK_STRUCTURE_TYPE_RENDERING_ATTACHMENT_INFO,
        .imageView = view, .imageLayout = t->layout, .loadOp = VK_ATTACHMENT_LOAD_OP_LOAD,
        .storeOp = VK_ATTACHMENT_STORE_OP_STORE };
    if (size->width > t->width) size->width = t->width;
    if (size->height > t->height) size->height = t->height;
}

static VkRect2D drawArea;

static void beginDrawPass(const Framebuffer *f,DrawState key)
{
    // GX2 can mutate the attachments of a bound FBO. Compare the image and
    // layer snapshot, not its handle, before continuing the current pass.
    static Framebuffer targets;
    if (drawPassOpen && !memcmp(f,&targets,sizeof targets)) return;
    endRendering();
    VkExtent2D size = {UINT32_MAX,UINT32_MAX};
    VkRenderingAttachmentInfo color[COLORS], depth;
    for (U i = 0; i < key.targets; ++i) {
        color[i] = (VkRenderingAttachmentInfo){ .sType = VK_STRUCTURE_TYPE_RENDERING_ATTACHMENT_INFO };
        if (f->color[i]) attach(f->color[i],f->slice[i],&size,&color[i]);
        READY();
    }
    if (key.depth) attach(f->depth,f->depthSlice,&size,&depth);
    READY();
    VkRenderingInfo info = { .sType = VK_STRUCTURE_TYPE_RENDERING_INFO, .layerCount = 1, .renderArea.extent = size,
        .colorAttachmentCount = key.targets, .pColorAttachments = color,
        .pDepthAttachment = key.depth ? &depth : NULL, .pStencilAttachment = key.stencilFormat ? &depth : NULL };
    vkCmdBeginRendering(cmd,&info);
    targets = *f;
    drawArea = info.renderArea;
    drawPassOpen = true;
}

static void setRasterState(const DrawState *key)
{
    vkCmdSetCullMode(cmd,culling ? key->cull : VK_CULL_MODE_NONE);
    vkCmdSetFrontFace(cmd,key->front);
    if (!key->stencil || !key->stencilFormat) return;
    U front = key->sides[0].reference, back = key->sides[1].reference;
    if (front == back) vkCmdSetStencilReference(cmd,VK_STENCIL_FACE_FRONT_AND_BACK,front);
    else {
        vkCmdSetStencilReference(cmd,VK_STENCIL_FACE_FRONT_BIT,front);
        vkCmdSetStencilReference(cmd,VK_STENCIL_FACE_BACK_BIT,back);
    }
}

static void draw(U mode,int count,int first,int instances,bool indexed)
{
    REQUIRE(state.program && framebuffer && framebuffer < MAX_FBO && mode <= 6);
    if (discard || count <= 0 || instances <= 0 || viewport.width <= 0 || viewport.height >= 0) return;
    static const VkPrimitiveTopology types[] = {
        VK_PRIMITIVE_TOPOLOGY_POINT_LIST, VK_PRIMITIVE_TOPOLOGY_LINE_LIST, VK_PRIMITIVE_TOPOLOGY_LINE_STRIP,
        VK_PRIMITIVE_TOPOLOGY_LINE_STRIP, VK_PRIMITIVE_TOPOLOGY_TRIANGLE_LIST, VK_PRIMITIVE_TOPOLOGY_TRIANGLE_STRIP,
        VK_PRIMITIVE_TOPOLOGY_TRIANGLE_FAN
    };
    Framebuffer *f = fb+framebuffer;
    DrawState key = state;
    key.topology = types[mode];
    key.restart = indexed && restarting;
    for (U i = 0; i < COLORS; ++i) if (f->color[i]) {
        key.targets = i+1;
        key.color[i] = images[f->color[i]].format;
    }
    if (f->depth) {
        key.depth = images[f->depth].format;
        if (images[f->depth].aspect & VK_IMAGE_ASPECT_STENCIL_BIT) key.stencilFormat = key.depth;
    }
    if (!key.targets && !key.depth) return;
    bool loop = mode == 2;
    size_t n = (size_t)count+loop;
    if (indexed) { REQUIRE(buffers[indices].size >= (size_t)count*sizeof(U)); }
    Resources *r = &resources[key.program];
    buildLayout(r);
    READY();
    bindResources(r,indexed || loop ? n*sizeof(U) : 0);
    READY();
    pipeline(key,r->layout);
    READY();
    if (indexed || loop) {
        U *dst = (U*)(mapped+cursor);
        if (indexed) memcpy(dst,buffers[indices].data,(size_t)count*sizeof(U));
        else {
            for (int i = 0; i < count; ++i) dst[i] = (U)first+i;
            first = 0;
        }
        if (loop) dst[count] = dst[0];
        if (key.restart) for (size_t i = 0; i < n; ++i) if (dst[i] == restartIndex) dst[i] = UINT32_MAX;
        vkCmdBindIndexBuffer(cmd,staging,cursor,VK_INDEX_TYPE_UINT32);
        cursor += aligned(n*sizeof(U));
    }
    beginDrawPass(f,key);
    READY();
    vkCmdSetViewport(cmd,0,1,&viewport);
    vkCmdSetScissor(cmd,0,1,clipped ? &clip : &drawArea);
    vkCmdSetBlendConstants(cmd,constants);
    vkCmdSetDepthBias(cmd,unitsBias,0,slope);
    setRasterState(&key);
    if (indexed || loop) vkCmdDrawIndexed(cmd,(U)n,instances,0,first,0);
    else vkCmdDraw(cmd,count,instances,first,0);
}

API void boomDrawArraysInstanced(U mode,int first,int count,int instances)
{
    draw(mode,count,first,instances,false);
}
API void boomDrawElementsInstancedBaseVertex(U mode,int count,U type,void *offset,int instances,int base)
{
    REQUIRE(type == 0x1405 && !offset);
    draw(mode,count,base,instances,true);
}
