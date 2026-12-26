// A single worker consumes an immutable snapshot. Only the GPU thread inspects
// the program tables, publishes results or touches command buffers. A draw
// that races a prediction compiles normally and never waits for the worker.
#ifndef __APPLE__
enum { MAX_STATES = 4 };
typedef struct {
    Pipeline prepared[MAX_STATES];
    U count;
    Resources layout;
    Program shaders;
    Module pixel;
} Prediction;
static Prediction job;
static Pipeline variants[MAX_VARIANTS];
static Resources variantLayouts[MAX_VARIANTS];
static VkShaderModule fragments[MAX_VARIANTS];
static U variantCount, attempts, variantMatches;

static int sameBindings(const Resources *a,const Resources *b)
{
    return a->count == b->count && !memcmp(a->bindings,b->bindings,a->count*sizeof(Binding));
}

// The prediction reuses the original vertex module. A changed vertex
// interface can still warm the fragment module, but cannot form a pipeline.
static bool sameVertexBindings(const Resources *a,const Resources *b)
{
    U j = 0;
    for (U i = 0; i < a->count; ++i) {
        if (a->bindings[i].stage != VK_SHADER_STAGE_VERTEX_BIT) continue;
        while (j < b->count && b->bindings[j].stage != VK_SHADER_STAGE_VERTEX_BIT) ++j;
        if (j == b->count || memcmp(a->bindings+i,b->bindings+j,sizeof(Binding))) return false;
        ++j;
    }
    for (; j < b->count; ++j)
        if (b->bindings[j].stage == VK_SHADER_STAGE_VERTEX_BIT) return false;
    return true;
}

static void addState(DrawState key)
{
    if (job.count >= MAX_STATES || variantCount+job.count >= MAX_VARIANTS) return;
    for (U j = 0; j < job.count; ++j)
        if (!memcmp(&job.prepared[j].key,&key,sizeof key)) return;
    job.prepared[job.count++].key = key;
}

static void addStencilStates(DrawState key)
{
    addState(key);
    if (!key.stencil) return;
    key.stencil = false;
    memset(key.sides,0,sizeof key.sides);
    addState(key);
}

// Particle effects switch between alpha and additive blending and can stop
// using stencil. Compile separate pipelines; never override the draw state.
static void addEffectStates(DrawState key)
{
    addStencilStates(key);
    VkPipelineColorBlendAttachmentState *b = key.blend;
    if (b->blendEnable && b->srcColorBlendFactor == VK_BLEND_FACTOR_SRC_ALPHA &&
        b->dstColorBlendFactor == VK_BLEND_FACTOR_ONE_MINUS_SRC_ALPHA) {
        b->srcColorBlendFactor = b->srcAlphaBlendFactor = VK_BLEND_FACTOR_ONE;
        b->dstColorBlendFactor = b->dstAlphaBlendFactor = VK_BLEND_FACTOR_ONE;
        addStencilStates(key);
    }
}

static void selectStates(U source,bool direct)
{
    for (U i = pipelines; i && job.count < MAX_STATES && variantCount+job.count < MAX_VARIANTS; --i) {
        DrawState key = cache[i-1].key;
        if ((key.program == source) != direct || programs[key.program].vs != job.shaders.vs ||
            !sameBindings(resources+source,resources+key.program)) continue;
        key.program = source;
        addEffectStates(key);
    }
}

API U boomStageVariant(U source,const char *text,U size,const int *bindings,U words)
{
    if (!source || source > programCount || !text || !size || size > 1024*1024 ||
        words > SLOTS*2*3 || words%3 || (words && !bindings) ||
        attempts >= MAX_VARIANTS || job.pixel.source) return 0;
    for (U j = 0; j < moduleCount; ++j)
        if (modules[j].stage == 2 && modules[j].length == size && !memcmp(modules[j].source,text,size)) return 0;
    char *copy = malloc((size_t)size+1);
    if (!copy) return 0;
    memcpy(copy,text,size);
    copy[size] = 0;
    job = (Prediction){ .shaders.vs = programs[source].vs, .pixel = {copy,size,2,VK_NULL_HANDLE} };
    for (U j = 0; j < words; j += 3) {
        int stage = bindings[j], slot = bindings[j+1], kind = bindings[j+2];
        if ((U)stage >= 2 || (U)slot >= SLOTS || kind < -1 || kind > 6) break;
        job.layout.bindings[job.layout.count++] = (Binding){(U)slot,kind,
            stage ? VK_SHADER_STAGE_FRAGMENT_BIT : VK_SHADER_STAGE_VERTEX_BIT};
    }
    if (job.layout.count*3 == words && sameVertexBindings(resources+source,&job.layout)) {
        selectStates(source,true);
        selectStates(source,false);
    }
    ++attempts;
    return 1;
}

// shaderc supports concurrent compilation. VkPipelineCache uses Vulkan's
// default internal synchronization. No worker error may poison the renderer.
API void boomCompileVariant(void)
{
    if (!job.pixel.source) return;
    shaderc_compilation_result_t result = shaderc_compile_into_spv(compiler,job.pixel.source,
        job.pixel.length,shaderc_fragment_shader,"ctr","main",NULL);
    if (!result) return;
    if (shaderc_result_get_compilation_status(result) == shaderc_compilation_status_success) {
        VkShaderModuleCreateInfo info = { .sType = VK_STRUCTURE_TYPE_SHADER_MODULE_CREATE_INFO,
            .codeSize = shaderc_result_get_length(result), .pCode = (const U*)shaderc_result_get_bytes(result) };
        VkShaderModule module;
        if (!vkCreateShaderModule(device,&info,NULL,&module)) {
            job.shaders.fs = job.pixel.module = module;
            if (job.count && createLayout(&job.layout)) job.count = 0;
            for (U i = 0; i < job.count; ++i) {
                Pipeline *entry = job.prepared+i;
                if (createPipeline(entry->key,job.layout.layout,job.shaders,&entry->pipeline))
                    entry->pipeline = VK_NULL_HANDLE;
            }
            destroyLayout(&job.layout);
        }
    }
    shaderc_result_release(result);
}

static void discardVariant(void)
{
    for (U i = 0; i < job.count; ++i) vkDestroyPipeline(device,job.prepared[i].pipeline,NULL);
    vkDestroyShaderModule(device,job.pixel.module,NULL);
    free(job.pixel.source);
    job = (Prediction){0};
}

API void boomPublishVariant(void)
{
    Module m = job.pixel;
    if (!m.module || moduleCount >= sizeof modules / sizeof *modules) { discardVariant(); return; }
    for (U i = 0; i < moduleCount; ++i) {
        if (modules[i].stage == 2 && modules[i].length == m.length && !memcmp(modules[i].source,m.source,m.length)) {
            discardVariant();
            return;
        }
    }
    modules[moduleCount++] = m;
    for (U i = 0; i < job.count; ++i) if (job.prepared[i].pipeline) {
        Resources *layout = variantLayouts+variantCount;
        layout->count = job.layout.count;
        memcpy(layout->bindings,job.layout.bindings,layout->count*sizeof(Binding));
        fragments[variantCount] = m.module;
        variants[variantCount++] = job.prepared[i];
    }
    job = (Prediction){0};
}

API U boomVariantHits(void) { return variantMatches; }

static VkPipeline takeVariant(DrawState key,Program p)
{
    const Resources *r = resources+key.program;
    for (U i = 0; i < variantCount; ++i) {
        if (fragments[i] != p.fs || !variants[i].pipeline) continue;
        key.program = variants[i].key.program;
        const Resources *source = variantLayouts+i;
        if (programs[key.program].vs != p.vs || memcmp(&key,&variants[i].key,sizeof key) ||
            !sameBindings(r,source)) continue;
        VkPipeline ready = variants[i].pipeline;
        variants[i].pipeline = VK_NULL_HANDLE;
        ++variantMatches;
        return ready;
    }
    return VK_NULL_HANDLE;
}

static void closeVariants(void)
{
    discardVariant();
    for (U i = 0; i < variantCount; ++i) vkDestroyPipeline(device,variants[i].pipeline,NULL);
}
#else
static void closeVariants(void) {}
static VkPipeline takeVariant(DrawState key,Program p) { (void)key; (void)p; return VK_NULL_HANDLE; }
#endif
