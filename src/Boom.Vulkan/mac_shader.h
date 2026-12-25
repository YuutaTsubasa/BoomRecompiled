// Homebrew provides glslang directly. Match shaderc's Vulkan 1.0 SPIR-V target.
static void compileMacShader(Module *m, U id)
{
    glslang_input_t input = {
        .language = GLSLANG_SOURCE_GLSL,
        .stage = id == 1 ? GLSLANG_STAGE_VERTEX : GLSLANG_STAGE_FRAGMENT,
        .client = GLSLANG_CLIENT_VULKAN, .client_version = GLSLANG_TARGET_VULKAN_1_0,
        .target_language = GLSLANG_TARGET_SPV, .target_language_version = GLSLANG_TARGET_SPV_1_0,
        .code = m->source, .default_version = 450, .default_profile = GLSLANG_NO_PROFILE,
        .messages = GLSLANG_MSG_SPV_RULES_BIT | GLSLANG_MSG_VULKAN_RULES_BIT,
        .resource = glslang_default_resource()
    };
    glslang_shader_t *shader = glslang_shader_create(&input);
    REQUIRE(shader);
    glslang_program_t *program = NULL;
    if (!glslang_shader_preprocess(shader,&input)) {
        fault(glslang_shader_get_info_log(shader),id);
        goto done;
    }
    input.code = glslang_shader_get_preprocessed_code(shader);
    if (!glslang_shader_parse(shader,&input)) {
        fault(glslang_shader_get_info_log(shader),id);
        goto done;
    }
    program = glslang_program_create();
    if (!program) { fault("glslang_program_create",id); goto done; }
    glslang_program_add_shader(program,shader);
    if (!glslang_program_link(program,input.messages)) {
        fault(glslang_program_get_info_log(program),id);
        goto done;
    }
    glslang_program_SPIRV_generate(program,input.stage);
    size_t words = glslang_program_SPIRV_get_size(program);
    if (!words) { fault("No SPIR-V generated",id); goto done; }
    VkShaderModuleCreateInfo info = { .sType = VK_STRUCTURE_TYPE_SHADER_MODULE_CREATE_INFO,
        .codeSize = words*sizeof(U), .pCode = glslang_program_SPIRV_get_ptr(program) };
    VkResult status = vkCreateShaderModule(device,&info,NULL,&m->module);
    if (status) fault("vkCreateShaderModule",status);
done:
    if (program) glslang_program_delete(program);
    glslang_shader_delete(shader);
}
