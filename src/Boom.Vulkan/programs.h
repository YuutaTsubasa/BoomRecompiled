enum { MAX_PROGRAMS = 8192, MAX_MODULES = MAX_PROGRAMS * 2 };
typedef struct { char *source; size_t length; U stage; VkShaderModule module; } Module;
typedef struct { VkShaderModule vs, fs; } Program;
#if defined(GX2) && !defined(__APPLE__)
enum { MAX_VARIANTS = 64 };
#else
enum { MAX_VARIANTS = 0 };
#endif
static Module modules[MAX_MODULES + MAX_VARIANTS];
static Program programs[MAX_PROGRAMS];
static U moduleCount, programCount;
#ifndef GX2
static U lcdProgram;
static VkDescriptorSetLayout sets[3];
static VkPipelineLayout layouts[2];
#endif

// Gl.Compile is synchronous. A temporary shader references a cached module,
// whose lifetime covers every pipeline using the same stage and source.
static VkShaderModule pending[2];
#ifdef __APPLE__
#include "mac_shader.h"
#endif
API U boomCreateShader(U stage)
{
    return stage == 0x8B31 ? 1 : 2;
}
typedef struct { U *words; U size, capacity, written; } StageBuffer;

#ifndef __APPLE__
static shaderc_compilation_result_t compileStage(U id,const char *text,size_t length)
{
    return shaderc_compile_into_spv(compiler,text,length,
        id == 1 ? shaderc_vertex_shader : shaderc_fragment_shader,"ctr","main",NULL);
}
#endif

#if defined(GX2) && !defined(__APPLE__)
API U boomPrepareStage(U id,const char *text,int length,U *words,U capacity)
{
    if (!compiler || (id != 1 && id != 2) || !text || length <= 0 || !words || !capacity) return 0;
    shaderc_compilation_result_t result = compileStage(id,text,(size_t)length);
    if (!result) return 0;
    U written = 0;
    if (shaderc_result_get_compilation_status(result) == shaderc_compilation_status_success) {
        size_t size = shaderc_result_get_length(result);
        if (size && size <= capacity) {
            memcpy(words,shaderc_result_get_bytes(result),size);
            written = (U)size;
        }
    }
    shaderc_result_release(result);
    return written;
}

static bool restoreStage(Module *m, StageBuffer *cache)
{
    enum { headerWords = 5, magic = 0x07230203, spirv10 = 0x00010000, maxBound = 0x400000 };
    if (!cache || !cache->words || cache->size > cache->capacity ||
        cache->size <= headerWords*sizeof(U) || cache->size % sizeof(U)) return false;
    const U *words = cache->words;
    if (words[0] != magic || words[1] != spirv10 || !words[3] || words[3] > maxBound || words[4]) return false;

    VkShaderModuleCreateInfo info = { .sType = VK_STRUCTURE_TYPE_SHADER_MODULE_CREATE_INFO,
        .codeSize = cache->size, .pCode = words };
    return vkCreateShaderModule(device,&info,NULL,&m->module) == VK_SUCCESS;
}
#endif

static void shaderSource(U id,int count,const char **source,int *length,StageBuffer *cache)
{
    (void)cache;
    REQUIRE(count == 1 && *length > 0 && (id == 1 || id == 2));
    U pendingStage = id;
    size_t n = *length;
    for (U i = 0; i < moduleCount; ++i) {
        Module *m = modules+i;
        if (m->stage == pendingStage && m->length == n && !memcmp(m->source,*source,n)) {
            pending[id-1] = m->module;
            return;
        }
    }
    REQUIRE(moduleCount < sizeof modules / sizeof *modules);
    Module *m = modules+moduleCount++;
    m->stage = pendingStage;
    m->length = n;
    m->source = malloc(n+1);
    REQUIRE(m->source);
    memcpy(m->source,*source,n);
    m->source[n] = 0;
#ifdef __APPLE__
    compileMacShader(m,id);
#else
#ifdef GX2
    if (restoreStage(m,cache)) {
        pending[id-1] = m->module;
        return;
    }
#endif
    shaderc_compilation_result_t result = compileStage(id,*source,n);
    REQUIRE(result);
    if (shaderc_result_get_compilation_status(result) == shaderc_compilation_status_success) {
        VkShaderModuleCreateInfo info = { .sType = VK_STRUCTURE_TYPE_SHADER_MODULE_CREATE_INFO,
            .codeSize = shaderc_result_get_length(result), .pCode = (const U*)shaderc_result_get_bytes(result) };
        VkResult status = vkCreateShaderModule(device,&info,NULL,&m->module);
        if (status) fault("vkCreateShaderModule",status);
#ifdef GX2
        else if (cache && cache->words && info.codeSize <= cache->capacity) {
            memcpy(cache->words,info.pCode,info.codeSize);
            cache->written = (U)info.codeSize;
        }
#endif
    } else fault(shaderc_result_get_error_message(result),id);
    shaderc_result_release(result);
#endif
    if (!error[0]) pending[id-1] = m->module;
}
API void boomShaderSource(U id,int count,const char **source,int *length)
{
    shaderSource(id,count,source,length,NULL);
}

#if defined(GX2) && !defined(__APPLE__)
API U boomCachedStage(U id,const char *text,int length,U *words,U size,U capacity)
{
    StageBuffer cache = {words,size,capacity,0};
    shaderSource(id,1,&text,&length,&cache);
    return cache.written;
}
#endif

API void boomCompileShader(U id) { REQUIRE(id && id <= 2 && pending[id-1]); }
API void boomDeleteShader(U id) { (void)id; }
API U boomCreateProgram(void)
{
    if (programCount+1 == MAX_PROGRAMS) { fault("Program limit",programCount); return 0; }
    return ++programCount;
}
API void boomAttachShader(U p,U id)
{
    REQUIRE(p && p <= programCount && (id == 1 || id == 2));
    if (id == 1) programs[p].vs = pending[0];
    else programs[p].fs = pending[1];
}
API void boomLinkProgram(U p) { REQUIRE(p && p <= programCount && programs[p].vs && programs[p].fs); }
#ifdef GX2
API void boomUseProgram(U p) { REQUIRE(p && p <= programCount); state.program = p; }
#else
API void boomUseProgram(U p) { REQUIRE(p && p <= programCount); key.program = p; }
API void boomLcd(U p) { REQUIRE(p && p <= programCount); lcdProgram = p; }
#endif
API void boomGetShaderiv(U id,U name,int *out)
{
    (void)id;
    *out = name == 0x8B84 ? (int)strlen(error)+1 : !error[0];
}
API void boomGetProgramiv(U id,U name,int *out) { boomGetShaderiv(id,name,out); }
API void boomGetShaderInfoLog(U id,int n,int *len,char *out)
{
    (void)id;
    if (n > 0) snprintf(out,n,"%s",error);
    if (len) *len = n > 0 ? (int)strlen(out) : 0;
}
API void boomGetProgramInfoLog(U id,int n,int *len,char *out) { boomGetShaderInfoLog(id,n,len,out); }

#ifndef GX2
static void initLayouts(void)
{
    VkDescriptorPoolSize sizes[] = {
        {VK_DESCRIPTOR_TYPE_STORAGE_BUFFER,DRAW_LIMIT},
        {VK_DESCRIPTOR_TYPE_UNIFORM_BUFFER,DRAW_LIMIT*3},
        {VK_DESCRIPTOR_TYPE_COMBINED_IMAGE_SAMPLER,DRAW_LIMIT*5}
    };
    VkDescriptorPoolCreateInfo poolInfo = { .sType = VK_STRUCTURE_TYPE_DESCRIPTOR_POOL_CREATE_INFO,
        .poolSizeCount = 3, .pPoolSizes = sizes, .maxSets = DRAW_LIMIT*2 };
    VK(vkCreateDescriptorPool(device,&poolInfo,NULL,&descriptors));
    for (U i = 0; i < 3; ++i) {
        VkDescriptorSetLayoutBinding bindings[5];
        U count = i == 0 ? 4 : i == 1 ? 5 : 1;
        for (U j = 0; j < count; ++j)
            bindings[j] = (VkDescriptorSetLayoutBinding){ .binding = j, .descriptorCount = 1,
                .descriptorType = sizes[i ? 2 : j ? 1 : 0].type,
                .stageFlags = !i && j < 2 ? VK_SHADER_STAGE_VERTEX_BIT : VK_SHADER_STAGE_FRAGMENT_BIT };
        VkDescriptorSetLayoutCreateInfo info = { .sType = VK_STRUCTURE_TYPE_DESCRIPTOR_SET_LAYOUT_CREATE_INFO,
            .bindingCount = count, .pBindings = bindings };
        VK(vkCreateDescriptorSetLayout(device,&info,NULL,&sets[i]));
    }
    VkPushConstantRange range = {VK_SHADER_STAGE_FRAGMENT_BIT,0,sizeof push};
    for (U i = 0; i < 2; ++i) {
        VkPipelineLayoutCreateInfo info = { .sType = VK_STRUCTURE_TYPE_PIPELINE_LAYOUT_CREATE_INFO,
            .setLayoutCount = i ? 1 : 2, .pSetLayouts = sets+2*i, .pushConstantRangeCount = i, .pPushConstantRanges = &range };
        VK(vkCreatePipelineLayout(device,&info,NULL,&layouts[i]));
    }
}
#endif
