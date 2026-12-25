#include "state.h"
#include "programs.h"

typedef struct { Key state; VkPipeline pipeline; } Entry;
static Entry cache[16384];
static U pipelines;

static void closePipelines(void)
{
    for (U i = 0; i < pipelines; ++i) vkDestroyPipeline(device,cache[i].pipeline,NULL);
    for (U i = 0; i < moduleCount; ++i) {
        vkDestroyShaderModule(device,modules[i].module,NULL);
        free(modules[i].source);
    }
    for (U i = 0; i < 2; ++i) vkDestroyPipelineLayout(device,layouts[i],NULL);
    for (U i = 0; i < 3; ++i) vkDestroyDescriptorSetLayout(device,sets[i],NULL);
    for (U i = 1; i <= countBuffers; ++i) free(buffers[i].data);
}

static void pipeline(VkPipelineLayout layout)
{
    // State left over from disabled Pica features must not multiply LCD pipelines.
    Key active = key;
    if (!active.stencil) memset(&active.ops,0,sizeof active.ops);
    if (!active.test) { active.compare = VK_COMPARE_OP_ALWAYS; active.write = 0; }
    if (!active.cull) active.front = VK_FRONT_FACE_CLOCKWISE;
    if (!active.blend.blendEnable)
        active.blend = (VkPipelineColorBlendAttachmentState){ .colorWriteMask = key.blend.colorWriteMask };
    for (U i = 0; i < pipelines; ++i) if (!memcmp(&cache[i].state,&active,sizeof active)) {
        vkCmdBindPipeline(cmd,VK_PIPELINE_BIND_POINT_GRAPHICS,cache[i].pipeline);
        return;
    }
    REQUIRE(pipelines < sizeof cache / sizeof *cache);
    Program p = programs[key.program];
    VkPipelineShaderStageCreateInfo stages[] = {
        { .sType = VK_STRUCTURE_TYPE_PIPELINE_SHADER_STAGE_CREATE_INFO, .pName = "main",
          .stage = VK_SHADER_STAGE_VERTEX_BIT, .module = p.vs },
        { .sType = VK_STRUCTURE_TYPE_PIPELINE_SHADER_STAGE_CREATE_INFO, .pName = "main",
          .stage = VK_SHADER_STAGE_FRAGMENT_BIT, .module = p.fs }
    };
    VkPipelineVertexInputStateCreateInfo input = { .sType = VK_STRUCTURE_TYPE_PIPELINE_VERTEX_INPUT_STATE_CREATE_INFO };
    VkPipelineInputAssemblyStateCreateInfo assembly = { .sType = VK_STRUCTURE_TYPE_PIPELINE_INPUT_ASSEMBLY_STATE_CREATE_INFO,
        .topology = key.topology };
    VkPipelineViewportStateCreateInfo view = { .sType = VK_STRUCTURE_TYPE_PIPELINE_VIEWPORT_STATE_CREATE_INFO,
        .viewportCount = 1, .scissorCount = 1 };
    VkPipelineRasterizationStateCreateInfo raster = { .sType = VK_STRUCTURE_TYPE_PIPELINE_RASTERIZATION_STATE_CREATE_INFO,
        .lineWidth = 1, .frontFace = key.front, .cullMode = key.cull ? VK_CULL_MODE_BACK_BIT : VK_CULL_MODE_NONE };
    VkPipelineMultisampleStateCreateInfo samples = { .sType = VK_STRUCTURE_TYPE_PIPELINE_MULTISAMPLE_STATE_CREATE_INFO,
        .rasterizationSamples = VK_SAMPLE_COUNT_1_BIT };
    VkPipelineDepthStencilStateCreateInfo depth = { .sType = VK_STRUCTURE_TYPE_PIPELINE_DEPTH_STENCIL_STATE_CREATE_INFO,
        .depthTestEnable = key.test, .depthWriteEnable = key.test && key.write, .depthCompareOp = key.compare,
        .stencilTestEnable = key.stencil, .front = key.ops, .back = key.ops };
    VkPipelineColorBlendStateCreateInfo color = { .sType = VK_STRUCTURE_TYPE_PIPELINE_COLOR_BLEND_STATE_CREATE_INFO,
        .attachmentCount = key.color, .pAttachments = &key.blend };
    VkDynamicState states[] = { VK_DYNAMIC_STATE_VIEWPORT,VK_DYNAMIC_STATE_SCISSOR,VK_DYNAMIC_STATE_BLEND_CONSTANTS };
    VkPipelineDynamicStateCreateInfo dyn = { .sType = VK_STRUCTURE_TYPE_PIPELINE_DYNAMIC_STATE_CREATE_INFO,
        .dynamicStateCount = 3, .pDynamicStates = states };
    VkFormat rgba = VK_FORMAT_R8G8B8A8_UNORM, ds = key.depth ? VK_FORMAT_D24_UNORM_S8_UINT : VK_FORMAT_UNDEFINED;
    VkPipelineRenderingCreateInfo render = { .sType = VK_STRUCTURE_TYPE_PIPELINE_RENDERING_CREATE_INFO,
        .colorAttachmentCount = key.color, .pColorAttachmentFormats = &rgba, .depthAttachmentFormat = ds, .stencilAttachmentFormat = ds };
    VkGraphicsPipelineCreateInfo info = { .sType = VK_STRUCTURE_TYPE_GRAPHICS_PIPELINE_CREATE_INFO,
        .pNext = &render, .stageCount = 2, .pStages = stages, .layout = layout,
        .pVertexInputState = &input, .pInputAssemblyState = &assembly, .pViewportState = &view,
        .pRasterizationState = &raster, .pMultisampleState = &samples, .pDepthStencilState = &depth,
        .pColorBlendState = &color, .pDynamicState = &dyn };
    Entry *entry = cache+pipelines;
    VK(vkCreateGraphicsPipelines(device,VK_NULL_HANDLE,1,&info,NULL,&entry->pipeline));
    entry->state = active;
    ++pipelines;
    vkCmdBindPipeline(cmd,VK_PIPELINE_BIND_POINT_GRAPHICS,entry->pipeline);
}

static VkDescriptorBufferInfo upload(Buffer b)
{
    VkDescriptorBufferInfo info = {staging,cursor,b.size};
    memcpy(mapped+cursor,b.data,b.size);
    cursor += aligned(b.size);
    return info;
}

static void bind(bool lcd,Image *color,Image *depth)
{
    VkDescriptorSet bound[2];
    VkDescriptorSetAllocateInfo alloc = { .sType = VK_STRUCTURE_TYPE_DESCRIPTOR_SET_ALLOCATE_INFO,
        .descriptorPool = descriptors, .descriptorSetCount = lcd ? 1 : 2, .pSetLayouts = sets+(lcd ? 2 : 0) };
    VK(vkAllocateDescriptorSets(device,&alloc,bound));
    VkWriteDescriptorSet writes[9];
    VkDescriptorBufferInfo data[4];
    VkDescriptorImageInfo textures[5];
    U n = 0;
    if (!lcd) for (U i = 0; i < 4; ++i) {
        if (!slots[i]) { REQUIRE(i == 3); continue; }
        data[i] = upload(buffers[slots[i]]);
        writes[n++] = (VkWriteDescriptorSet){ .sType = VK_STRUCTURE_TYPE_WRITE_DESCRIPTOR_SET, .dstSet = bound[0],
            .dstBinding = i, .descriptorCount = 1, .pBufferInfo = data+i,
            .descriptorType = i ? VK_DESCRIPTOR_TYPE_UNIFORM_BUFFER : VK_DESCRIPTOR_TYPE_STORAGE_BUFFER };
    }
    for (U i = 0; i < (lcd ? 1u : 5u); ++i) {
        if (!units[i]) { REQUIRE(i == 4); continue; }
        REQUIRE(units[i] < MAX_IMAGES);
        Image *t = images+units[i];
        REQUIRE(t->view && t != color && t != depth);
        sampler(filters[i]);
        READY();
        transition(t,VK_IMAGE_LAYOUT_SHADER_READ_ONLY_OPTIMAL);
        textures[i] = (VkDescriptorImageInfo){samplers[filters[i]].sampler,t->view,t->layout};
        writes[n++] = (VkWriteDescriptorSet){ .sType = VK_STRUCTURE_TYPE_WRITE_DESCRIPTOR_SET,
            .dstSet = bound[lcd ? 0 : 1], .dstBinding = i, .descriptorCount = 1, .pImageInfo = textures+i,
            .descriptorType = VK_DESCRIPTOR_TYPE_COMBINED_IMAGE_SAMPLER };
    }
    vkUpdateDescriptorSets(device,n,writes,0,NULL);
    vkCmdBindDescriptorSets(cmd,VK_PIPELINE_BIND_POINT_GRAPHICS,layouts[lcd],0,alloc.descriptorSetCount,bound,0,NULL);
    if (lcd) vkCmdPushConstants(cmd,layouts[lcd],VK_SHADER_STAGE_FRAGMENT_BIT,0,sizeof push,push);
}

static VkRenderingAttachmentInfo attachment(Image *t,VkImageLayout layout)
{
    if (t) transition(t,layout);
    return (VkRenderingAttachmentInfo){ .sType = VK_STRUCTURE_TYPE_RENDERING_ATTACHMENT_INFO,
        .imageView = t ? t->view : VK_NULL_HANDLE, .imageLayout = layout,
        .loadOp = VK_ATTACHMENT_LOAD_OP_LOAD, .storeOp = VK_ATTACHMENT_STORE_OP_STORE };
}

static void draw(U mode,int count,int first,bool indexed)
{
    REQUIRE(key.program && framebuffer < MAX_FBO && mode >= 4 && mode <= 6);
    if (count <= 0 || viewport.width <= 0 || viewport.height <= 0) return;
    Framebuffer f = fb[framebuffer];
    Image *color = !framebuffer || f.color ? images+f.color : NULL;
    Image *depth = f.depth ? images+f.depth : NULL;
    REQUIRE((color || depth) && (!color || color->view) && (!depth || depth->view));
    bool lcd = key.program == lcdProgram;
    key.color = color != NULL;
    key.depth = depth != NULL;
    key.topology = (VkPrimitiveTopology)(VK_PRIMITIVE_TOPOLOGY_TRIANGLE_LIST + mode-4);
    VkDeviceSize bytes = 0;
    if (!lcd) for (U i = 0; i < 4; ++i) bytes += aligned(buffers[slots[i]].size);
    if (indexed) {
        REQUIRE(buffers[indices].size == (size_t)count*4);
        bytes += aligned(buffers[indices].size);
    }
    reserve(bytes);
    READY();
    ++draws;
    pipeline(layouts[lcd]);
    READY();
    bind(lcd,color,depth);
    READY();
    if (indexed) vkCmdBindIndexBuffer(cmd,staging,upload(buffers[indices]).offset,VK_INDEX_TYPE_UINT32);
    VkRenderingAttachmentInfo rgba = attachment(color,VK_IMAGE_LAYOUT_COLOR_ATTACHMENT_OPTIMAL);
    VkRenderingAttachmentInfo ds = attachment(depth,VK_IMAGE_LAYOUT_DEPTH_STENCIL_ATTACHMENT_OPTIMAL);
    VkExtent2D size = { color ? color->width : depth->width, color ? color->height : depth->height };
    if (depth && depth->width < size.width) size.width = depth->width;
    if (depth && depth->height < size.height) size.height = depth->height;
    VkRenderingInfo info = { .sType = VK_STRUCTURE_TYPE_RENDERING_INFO, .layerCount = 1, .renderArea.extent = size,
        .colorAttachmentCount = key.color, .pColorAttachments = &rgba,
        .pDepthAttachment = depth ? &ds : NULL, .pStencilAttachment = depth ? &ds : NULL };
    vkCmdSetViewport(cmd,0,1,&viewport);
    vkCmdSetScissor(cmd,0,1,clipped ? &clip : &info.renderArea);
    vkCmdSetBlendConstants(cmd,constants);
    if (measuring) vkCmdResetQueryPool(cmd,query,0,1);
    vkCmdBeginRendering(cmd,&info);
    if (measuring) vkCmdBeginQuery(cmd,query,0,0);
    if (indexed) vkCmdDrawIndexed(cmd,count,1,0,first,0);
    else vkCmdDraw(cmd,count,1,first,0);
    if (measuring) { vkCmdEndQuery(cmd,query,0); measured = true; }
    vkCmdEndRendering(cmd);
}
API void boomDrawArraysInstanced(U mode,int first,int count,int instances)
{
    REQUIRE(instances == 1);
    draw(mode,count,first,false);
}
API void boomDrawElementsInstancedBaseVertex(U mode,int count,U type,void *offset,int instances,int base)
{
    REQUIRE(type == 0x1405 && !offset && instances == 1);
    draw(mode,count,base,true);
}
