// Texture parameters are set just after binding. Track swizzles per slot so
// two units can reference the same surface through different immutable views.
static U lastUnit;
API void boomBindTextureUnit(U unit,U id)
{
    REQUIRE(unit < MAX_UNITS && id < nextImage);
    units[unit] = id;
    mappings[unit] = (VkComponentMapping){0};
    lastUnit = unit;
}
API void boomTextureParameteri(U id,U name,int value)
{
    REQUIRE(id && id < nextImage && name == 0x813D && (U)value == images[id].levels-1);
}
static VkComponentSwizzle swizzle(int c)
{
    if (c >= 0x1903 && c <= 0x1906) return (VkComponentSwizzle)(VK_COMPONENT_SWIZZLE_R+c-0x1903);
    return c ? VK_COMPONENT_SWIZZLE_ONE : VK_COMPONENT_SWIZZLE_ZERO;
}
API void boomTextureParameteriv(U id,U name,const int *v)
{
    REQUIRE(id == units[lastUnit] && name == 0x8E46 && v);
    mappings[lastUnit] = (VkComponentMapping){swizzle(v[0]),swizzle(v[1]),swizzle(v[2]),swizzle(v[3])};
}
API void boomCreateSamplers(int count,U *out)
{
    REQUIRE(count == 1 && samplerCount+1 < MAX_SAMPLERS);
    *out = ++samplerCount;
}
API void boomBindSampler(U unit,U id)
{
    REQUIRE(unit < MAX_UNITS && id <= samplerCount);
    filters[unit] = id;
}
API void boomSamplerParameteri(U id,U name,int value)
{
    REQUIRE(id && id <= samplerCount);
    Sampler *s = samplers+id;
    switch (name) {
    case 0x2800: s->mag = value; break;
    case 0x2801: s->min = value; break;
    case 0x2802: s->s = value; break;
    case 0x2803: s->t = value; break;
    case 0x8072: s->r = value; break;
    case 0x884C: REQUIRE(value == 0x884E); break;
    case 0x884D: REQUIRE(value >= 0x200 && value <= 0x207); s->compare = value-0x200; break;
    default: fault("Unexpected GX2 sampler parameter",name);
    }
}
API void boomSamplerParameterf(U id,U name,float value)
{
    REQUIRE(id && id <= samplerCount && name == 0x84FE);
    float limit = properties.limits.maxSamplerAnisotropy;
    samplers[id].aniso = value > limit ? limit : value;
}
static VkSamplerAddressMode wrap(U mode)
{
    switch (mode) {
    case 0x2901: return VK_SAMPLER_ADDRESS_MODE_REPEAT;
    case 0x8370: return VK_SAMPLER_ADDRESS_MODE_MIRRORED_REPEAT;
    case 0x812D: return VK_SAMPLER_ADDRESS_MODE_CLAMP_TO_BORDER;
    case 0x8743: return mirrorClamp ? VK_SAMPLER_ADDRESS_MODE_MIRROR_CLAMP_TO_EDGE :
                                      VK_SAMPLER_ADDRESS_MODE_CLAMP_TO_EDGE;
    default: return VK_SAMPLER_ADDRESS_MODE_CLAMP_TO_EDGE;
    }
}
static void textureSampler(U id,bool shadow,bool linear,VkSampler *out)
{
    Sampler *s = samplers+id;
    VkSampler *handle = &s->handle[shadow][linear];
    if (!*handle) {
        VkSamplerCreateInfo info = { .sType = VK_STRUCTURE_TYPE_SAMPLER_CREATE_INFO,
            .magFilter = linear && (s->mag & 1) ? VK_FILTER_LINEAR : VK_FILTER_NEAREST,
            .minFilter = linear && (s->min & 1) ? VK_FILTER_LINEAR : VK_FILTER_NEAREST,
            .mipmapMode = linear && s->min >= 0x2702 ? VK_SAMPLER_MIPMAP_MODE_LINEAR : VK_SAMPLER_MIPMAP_MODE_NEAREST,
            .maxLod = s->min >= 0x2700 ? VK_LOD_CLAMP_NONE : 0.0f,
            .addressModeU = wrap(s->s), .addressModeV = wrap(s->t), .addressModeW = wrap(s->r),
            .anisotropyEnable = linear && s->aniso > 1, .maxAnisotropy = s->aniso,
            .compareEnable = shadow, .compareOp = (VkCompareOp)s->compare };
        VK(vkCreateSampler(device,&info,NULL,handle));
    }
    *out = *handle;
}

// A GX2 draw can leave a sampler unbound. Vulkan still requires valid
// descriptors of the exact dimensionality declared by the shader.
static void initFallback(Image *t,VkImageViewType type,bool shadow)
{
    t->target = type == VK_IMAGE_VIEW_TYPE_CUBE ? 0x8513 : type == VK_IMAGE_VIEW_TYPE_3D ? 0x806F :
                type == VK_IMAGE_VIEW_TYPE_2D_ARRAY ? 0x8C1A : 0x0DE1;
    t->layers = type == VK_IMAGE_VIEW_TYPE_CUBE ? 6 : 1;
    createImage(t,shadow ? VK_FORMAT_D16_UNORM : VK_FORMAT_R8G8B8A8_UNORM,1,1);
    READY();
    transition(t,VK_IMAGE_LAYOUT_TRANSFER_DST_OPTIMAL);
    VkImageSubresourceRange range = {t->aspect,0,1,0,VK_REMAINING_ARRAY_LAYERS};
    if (shadow) {
        VkClearDepthStencilValue z = {1,0};
        vkCmdClearDepthStencilImage(cmd,t->image,t->layout,&z,1,&range);
    } else {
        VkClearColorValue black = { .float32 = {0,0,0,1} };
        vkCmdClearColorImage(cmd,t->image,t->layout,&black,1,&range);
    }
}
static void sampleTexture(U unit,VkImageViewType type,bool shadow,VkDescriptorImageInfo *out)
{
    REQUIRE(unit < MAX_UNITS && type >= VK_IMAGE_VIEW_TYPE_2D && type <= VK_IMAGE_VIEW_TYPE_2D_ARRAY &&
        type != VK_IMAGE_VIEW_TYPE_1D_ARRAY && framebuffer < MAX_FBO);
    U id = units[unit];
    Image *t = images+id;
    Framebuffer *f = fb+framebuffer;
    bool feedback = id == f->depth;
    for (U i = 0; i < 8; ++i) if (id == f->color[i]) feedback = true;
    bool compatible = type == imageType(t) || ((type == VK_IMAGE_VIEW_TYPE_2D || type == VK_IMAGE_VIEW_TYPE_2D_ARRAY)
        && t->target != 0x806F);
    if (!id || !compatible || feedback || (shadow && !(t->aspect & VK_IMAGE_ASPECT_DEPTH_BIT))) {
        t = &fallback[type][shadow];
        if (!t->image) initFallback(t,type,shadow);
        READY();
        out->imageView = t->view;
    } else out->imageView = imageView(t,type,0,false,mappings[unit]);
    READY();
    textureSampler(filters[unit],shadow,(t->features & VK_FORMAT_FEATURE_SAMPLED_IMAGE_FILTER_LINEAR_BIT) != 0,&out->sampler);
    READY();
    transition(t,VK_IMAGE_LAYOUT_SHADER_READ_ONLY_OPTIMAL);
    out->imageLayout = t->layout;
}
