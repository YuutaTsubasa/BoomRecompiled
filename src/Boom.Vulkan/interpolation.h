// The GPU thread owns these resources. Keep both source images independent
// of the guest framebuffer so a timer tick cannot overwrite work in progress.
typedef struct {
    Image previous, current, flow, result;
    bool ready, estimated;
} History;

static VkPipeline estimate, warp;
static VkPipelineLayout frameLayout;
static VkDescriptorSetLayout frameSet;
static VkSampler frameSampler;

static void closeHistory(History *h)
{
    destroy(&h->previous);
    destroy(&h->current);
    destroy(&h->flow);
    destroy(&h->result);
    *h = (History){0};
}

static void closeInterpolation(void)
{
    vkDestroyPipeline(device,estimate,NULL);
    vkDestroyPipeline(device,warp,NULL);
    vkDestroySampler(device,frameSampler,NULL);
    vkDestroyPipelineLayout(device,frameLayout,NULL);
    vkDestroyDescriptorSetLayout(device,frameSet,NULL);
}

static const char frameVertex[] =
    "#version 450\n"
    "void main(){ vec2 p = vec2((gl_VertexIndex<<1)&2,gl_VertexIndex&2);"
    " gl_Position = vec4(p*2.-1.,0.,1.); }\n";

#define FRAME_INPUTS \
    "#version 450\n" \
    "layout(binding=0) uniform sampler2D a;\n" \
    "layout(binding=1) uniform sampler2D b;\n" \
    "layout(location=0) out vec4 color;\n" \
    "float distanceRGB(vec3 d){return dot(abs(d),vec3(.299,.587,.114));}\n"

// Search for a translation about the midpoint of each eight-pixel block.
// Reserve the first texel's alpha channel for a coarse scene-cut test.
static const char estimateFragment[] = FRAME_INPUTS
    "float cost(vec2 uv, vec2 stepUV, vec2 v){\n"
    "  float e = 0.;\n"
    "  for(int y=-1;y<=1;y++) for(int x=-1;x<=1;x++){\n"
    "    vec2 p = uv + vec2(x,y)*3.*stepUV;\n"
    "    vec2 d = v*.5*stepUV;\n"
    "    e += distanceRGB(textureLod(a,p-d,0.).rgb-textureLod(b,p+d,0.).rgb);\n"
    "  }\n"
    "  return e/9. + length(v)*.00045;\n"
    "}\n"
    "void main(){\n"
    "  vec2 size = vec2(textureSize(a,0));\n"
    "  vec2 uv = gl_FragCoord.xy/ceil(size/8.);\n"
    "  vec2 v = vec2(0.);\n"
    "  float best = cost(uv,1./size,v);\n"
    "  if(best>.008){\n"
    "    for(int s=8;s>0;s/=2){\n"
    "      vec2 base = v;\n"
    "      for(int j=-1;j<=1;j++) for(int i=-1;i<=1;i++){\n"
    "        if(i==0 && j==0) continue;\n"
    "        vec2 candidate = base + vec2(i*s,j*s);\n"
    "        float e = cost(uv,1./size,candidate);\n"
    "        if(e<best){v=candidate;best=e;}\n"
    "      }\n"
    "    }\n"
    "  }\n"
    "  float cut = 0.;\n"
    "  if(all(lessThan(gl_FragCoord.xy,vec2(1.)))){\n"
    "    for(int j=0;j<8;j++) for(int i=0;i<16;i++){\n"
    "      vec2 p=(vec2(i,j)+.5)/vec2(16,8);\n"
    "      cut += distanceRGB(textureLod(a,p,0.).rgb-textureLod(b,p,0.).rgb);\n"
    "    }\n"
    "    cut = step(.25,cut/128.);\n"
    "  }\n"
    "  color=vec4((v+16.)/32.,best,cut);\n"
    "}\n";

static const char warpFragment[] = FRAME_INPUTS
    "layout(binding=2) uniform sampler2D flow;\n"
    "layout(push_constant) uniform Phase { float t; };\n"
    "void main(){\n"
    "  vec2 size=vec2(textureSize(a,0));\n"
    "  vec2 uv=gl_FragCoord.xy/size;\n"
    "  vec4 current=textureLod(b,uv,0.);\n"
    "  vec4 old=textureLod(a,uv,0.);\n"
    "  color=current;\n"
    "  if(texelFetch(flow,ivec2(0),0).a>.5 || distanceRGB(old.rgb-current.rgb)<.004) return;\n"
    "  vec4 base=t<.5?old:current;\n"
    "  ivec2 extent=textureSize(flow,0)-1;\n"
    "  vec2 pos=uv*vec2(extent+1)-.5;\n"
    "  // Quadratic B-spline weights keep both motion and its variance\n"
    "  // continuous across block boundaries, including block centers.\n"
    "  ivec2 cell=ivec2(floor(pos+.5));\n"
    "  vec2 f=pos-vec2(cell);\n"
    "  vec2 w[3]=vec2[3](.5*(.5-f)*(.5-f),.75-f*f,.5*(.5+f)*(.5+f));\n"
    "  vec2 v=vec2(0.);\n"
    "  float square=0., error=0.;\n"
    "  for(int j=0;j<3;j++) for(int i=0;i<3;i++) {\n"
    "      ivec2 q=clamp(cell+ivec2(i,j)-1,ivec2(0),extent);\n"
    "      vec3 m=texelFetch(flow,q,0).rgb;\n"
    "      m.xy=round(m.xy*32.-16.);\n"
    "      float weight=w[i].x*w[j].y;\n"
    "      v+=weight*m.xy;\n"
    "      square+=weight*dot(m.xy,m.xy);\n"
    "      error+=weight*m.z;\n"
    "  }\n"
    "  float trust=(1.-smoothstep(1.,13.,square-dot(v,v)))*(1.-smoothstep(.035,.11,error));\n"
    "  if(trust<=0.){color=base;return;}\n"
    "  vec4 start=textureLod(a,uv-t*v/size,0.);\n"
    "  vec4 end=textureLod(b,uv+(1.-t)*v/size,0.);\n"
    "  float mismatch=distanceRGB(start.rgb-end.rgb);\n"
    "  trust*=1.-smoothstep(.05,.16,mismatch);\n"
    "  color=mix(base,mix(start,end,t),trust);\n"
    "}\n";
#undef FRAME_INPUTS

static void framePipeline(const char *fragment,VkPipeline *out)
{
    // Use the existing shader module cache without changing a guest shader link.
    VkShaderModule saved[] = {pending[0],pending[1]};
    const char *vertex = frameVertex;
    int n = (int)strlen(vertex);
    boomShaderSource(1,1,&vertex,&n);
    n = (int)strlen(fragment);
    boomShaderSource(2,1,&fragment,&n);
    VkPipelineShaderStageCreateInfo stages[] = {
        { .sType = VK_STRUCTURE_TYPE_PIPELINE_SHADER_STAGE_CREATE_INFO, .pName = "main",
          .stage = VK_SHADER_STAGE_VERTEX_BIT, .module = pending[0] },
        { .sType = VK_STRUCTURE_TYPE_PIPELINE_SHADER_STAGE_CREATE_INFO, .pName = "main",
          .stage = VK_SHADER_STAGE_FRAGMENT_BIT, .module = pending[1] }
    };
    memcpy(pending,saved,sizeof saved);
    READY();
    VkPipelineVertexInputStateCreateInfo input = { .sType = VK_STRUCTURE_TYPE_PIPELINE_VERTEX_INPUT_STATE_CREATE_INFO };
    VkPipelineInputAssemblyStateCreateInfo assembly = { .sType = VK_STRUCTURE_TYPE_PIPELINE_INPUT_ASSEMBLY_STATE_CREATE_INFO,
        .topology = VK_PRIMITIVE_TOPOLOGY_TRIANGLE_LIST };
    VkPipelineViewportStateCreateInfo frameViewport = { .sType = VK_STRUCTURE_TYPE_PIPELINE_VIEWPORT_STATE_CREATE_INFO,
        .viewportCount = 1, .scissorCount = 1 };
    VkPipelineRasterizationStateCreateInfo raster = { .sType = VK_STRUCTURE_TYPE_PIPELINE_RASTERIZATION_STATE_CREATE_INFO,
        .lineWidth = 1 };
    VkPipelineMultisampleStateCreateInfo samples = { .sType = VK_STRUCTURE_TYPE_PIPELINE_MULTISAMPLE_STATE_CREATE_INFO,
        .rasterizationSamples = VK_SAMPLE_COUNT_1_BIT };
    VkPipelineColorBlendAttachmentState frameColor = { .colorWriteMask = 15 };
    VkPipelineColorBlendStateCreateInfo blend = { .sType = VK_STRUCTURE_TYPE_PIPELINE_COLOR_BLEND_STATE_CREATE_INFO,
        .attachmentCount = 1, .pAttachments = &frameColor };
    VkDynamicState states[] = { VK_DYNAMIC_STATE_VIEWPORT,VK_DYNAMIC_STATE_SCISSOR };
    VkPipelineDynamicStateCreateInfo dynamic = { .sType = VK_STRUCTURE_TYPE_PIPELINE_DYNAMIC_STATE_CREATE_INFO,
        .dynamicStateCount = 2, .pDynamicStates = states };
    VkFormat format = VK_FORMAT_R8G8B8A8_UNORM;
    VkPipelineRenderingCreateInfo render = { .sType = VK_STRUCTURE_TYPE_PIPELINE_RENDERING_CREATE_INFO,
        .colorAttachmentCount = 1, .pColorAttachmentFormats = &format };
    VkGraphicsPipelineCreateInfo info = { .sType = VK_STRUCTURE_TYPE_GRAPHICS_PIPELINE_CREATE_INFO, .pNext = &render,
        .stageCount = 2, .pStages = stages, .pVertexInputState = &input, .pInputAssemblyState = &assembly,
        .pViewportState = &frameViewport, .pRasterizationState = &raster, .pMultisampleState = &samples,
        .pColorBlendState = &blend, .pDynamicState = &dynamic, .layout = frameLayout };
    VK(vkCreateGraphicsPipelines(device,VK_NULL_HANDLE,1,&info,NULL,out));
}

static void initInterpolation(void)
{
    VkDescriptorSetLayoutBinding bindings[3];
    for (U i = 0; i < 3; i++)
        bindings[i] = (VkDescriptorSetLayoutBinding){i,VK_DESCRIPTOR_TYPE_COMBINED_IMAGE_SAMPLER,1,VK_SHADER_STAGE_FRAGMENT_BIT,NULL};
    VkDescriptorSetLayoutCreateInfo set = { .sType = VK_STRUCTURE_TYPE_DESCRIPTOR_SET_LAYOUT_CREATE_INFO,
        .bindingCount = 3, .pBindings = bindings };
    VK(vkCreateDescriptorSetLayout(device,&set,NULL,&frameSet));
    VkPushConstantRange range = {VK_SHADER_STAGE_FRAGMENT_BIT,0,sizeof(float)};
    VkPipelineLayoutCreateInfo layout = { .sType = VK_STRUCTURE_TYPE_PIPELINE_LAYOUT_CREATE_INFO,
        .setLayoutCount = 1, .pSetLayouts = &frameSet, .pushConstantRangeCount = 1, .pPushConstantRanges = &range };
    VK(vkCreatePipelineLayout(device,&layout,NULL,&frameLayout));
    VkSamplerCreateInfo sample = { .sType = VK_STRUCTURE_TYPE_SAMPLER_CREATE_INFO,
        .minFilter = VK_FILTER_LINEAR, .magFilter = VK_FILTER_LINEAR,
        .addressModeU = VK_SAMPLER_ADDRESS_MODE_CLAMP_TO_EDGE, .addressModeV = VK_SAMPLER_ADDRESS_MODE_CLAMP_TO_EDGE };
    VK(vkCreateSampler(device,&sample,NULL,&frameSampler));
    framePipeline(estimateFragment,&estimate);
    READY();
    framePipeline(warpFragment,&warp);
}

static void captureFrame(History *h, Image *source)
{
    READY();
    if (!frameLayout) initInterpolation();
    READY();
    U w = source->width, height = source->height;
    if (!h->current.image) {
        h->current.layers = h->previous.layers = h->flow.layers = h->result.layers = 1;
        createImage(&h->previous,source->format,w,height);
        createImage(&h->current,source->format,w,height);
        createImage(&h->result,source->format,w,height);
        createImage(&h->flow,source->format,(w+7)/8,(height+7)/8);
        READY();
    } else {
        Image tmp = h->previous;
        h->previous = h->current;
        h->current = tmp;
        h->ready = true;
    }
    h->estimated = false;
    begin();
    READY();
    transition(source,VK_IMAGE_LAYOUT_TRANSFER_SRC_OPTIMAL);
    transition(&h->current,VK_IMAGE_LAYOUT_TRANSFER_DST_OPTIMAL);
    VkImageCopy copy = { .srcSubresource = {source->aspect,0,0,1}, .dstSubresource = {source->aspect,0,0,1},
        .extent = {w,height,1} };
    vkCmdCopyImage(cmd,source->image,source->layout,h->current.image,h->current.layout,1,&copy);
}

static void framePass(History *h, Image *output,VkPipeline pass,float fraction)
{
    // A tick may interrupt a batch of guest draws. End the draw pass and
    // reserve space before allocating a descriptor set from its transient pool.
    reserve(0);
    READY();
    ++draws;
    Image *inputs[] = { &h->previous,&h->current,pass == warp ? &h->flow : &h->current };
    VkDescriptorSetAllocateInfo allocateSet = { .sType = VK_STRUCTURE_TYPE_DESCRIPTOR_SET_ALLOCATE_INFO,
        .descriptorPool = descriptors, .descriptorSetCount = 1, .pSetLayouts = &frameSet };
    VkDescriptorSet set;
    VK(vkAllocateDescriptorSets(device,&allocateSet,&set));
    VkDescriptorImageInfo textures[3];
    VkWriteDescriptorSet writes[3];
    for (U i = 0; i < 3; ++i) {
        transition(inputs[i],VK_IMAGE_LAYOUT_SHADER_READ_ONLY_OPTIMAL);
        textures[i] = (VkDescriptorImageInfo){frameSampler,inputs[i]->view,inputs[i]->layout};
        writes[i] = (VkWriteDescriptorSet){ .sType = VK_STRUCTURE_TYPE_WRITE_DESCRIPTOR_SET, .dstSet = set,
            .dstBinding = i, .descriptorCount = 1, .descriptorType = VK_DESCRIPTOR_TYPE_COMBINED_IMAGE_SAMPLER,
            .pImageInfo = textures+i };
    }
    vkUpdateDescriptorSets(device,3,writes,0,NULL);
    transition(output,VK_IMAGE_LAYOUT_COLOR_ATTACHMENT_OPTIMAL);
    VkRenderingAttachmentInfo color = { .sType = VK_STRUCTURE_TYPE_RENDERING_ATTACHMENT_INFO,
        .imageView = output->view, .imageLayout = output->layout, .loadOp = VK_ATTACHMENT_LOAD_OP_DONT_CARE,
        .storeOp = VK_ATTACHMENT_STORE_OP_STORE };
    VkRenderingInfo render = { .sType = VK_STRUCTURE_TYPE_RENDERING_INFO,
        .renderArea = {{0,0},{output->width,output->height}}, .layerCount = 1,
        .colorAttachmentCount = 1, .pColorAttachments = &color };
    VkViewport frameViewport = {0,0,(float)output->width,(float)output->height,0,1};
    vkCmdBeginRendering(cmd,&render);
    vkCmdBindPipeline(cmd,VK_PIPELINE_BIND_POINT_GRAPHICS,pass);
    vkCmdBindDescriptorSets(cmd,VK_PIPELINE_BIND_POINT_GRAPHICS,frameLayout,0,1,&set,0,NULL);
    vkCmdPushConstants(cmd,frameLayout,VK_SHADER_STAGE_FRAGMENT_BIT,0,sizeof fraction,&fraction);
    vkCmdSetViewport(cmd,0,1,&frameViewport);
    vkCmdSetScissor(cmd,0,1,&render.renderArea);
    vkCmdDraw(cmd,3,1,0,0);
    vkCmdEndRendering(cmd);
}

static void interpolate(History *h,float fraction)
{
    if (!h->estimated) {
        framePass(h,&h->flow,estimate,fraction);
        READY();
        h->estimated = true;
    }
    framePass(h,&h->result,warp,fraction);
}
