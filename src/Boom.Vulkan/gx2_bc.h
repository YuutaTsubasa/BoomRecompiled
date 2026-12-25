// Expand one tightly packed BC slice. Color interpolation is in the encoded
// domain, so sRGB textures still use an sRGB Vulkan image when sampled.
static VkFormat bcDecodedFormat(VkFormat format)
{
    switch (format) {
    case VK_FORMAT_BC1_RGBA_SRGB_BLOCK:
    case VK_FORMAT_BC2_SRGB_BLOCK:
    case VK_FORMAT_BC3_SRGB_BLOCK: return VK_FORMAT_R8G8B8A8_SRGB;
    case VK_FORMAT_BC4_UNORM_BLOCK: return VK_FORMAT_R8_UNORM;
    case VK_FORMAT_BC4_SNORM_BLOCK: return VK_FORMAT_R8_SNORM;
    case VK_FORMAT_BC5_UNORM_BLOCK: return VK_FORMAT_R8G8_UNORM;
    case VK_FORMAT_BC5_SNORM_BLOCK: return VK_FORMAT_R8G8_SNORM;
    default: return VK_FORMAT_R8G8B8A8_UNORM;
    }
}

static U bcChannels(VkFormat format)
{
    if (format == VK_FORMAT_R8_UNORM || format == VK_FORMAT_R8_SNORM) return 1;
    if (format == VK_FORMAT_R8G8_UNORM || format == VK_FORMAT_R8G8_SNORM) return 2;
    return 4;
}

static void bcChannel(const B *block,B *out,U stride,bool snorm)
{
    int table[8];
    for (U i = 0; i < 2; ++i) {
        int value = snorm ? (int8_t)block[i] : block[i];
        table[i] = value == -128 ? -127 : value;
    }
    int steps = table[0] > table[1] ? 7 : 5;
    table[6] = snorm ? -127 : 0;
    table[7] = snorm ? 127 : 255;
    for (int i = 1; i < steps; ++i) {
        int sum = (steps-i)*table[0]+i*table[1];
        table[i+1] = (sum+(sum < 0 ? -steps/2 : steps/2))/steps;
    }
    uint64_t indices = 0;
    for (U i = 0; i < 6; ++i) indices |= (uint64_t)block[i+2] << (8*i);
    for (U i = 0; i < 16; ++i,indices >>= 3) out[i*stride] = (B)table[indices & 7];
}

static void bcColor(const B *block,B *out,bool bc1)
{
    B palette[4][4] = {0};
    U endpoints[2];
    for (U i = 0; i < 2; ++i) {
        U v = endpoints[i] = block[2*i]+256u*block[2*i+1];
        U r = v>>11, g = (v>>5)&63, b = v&31;
        palette[i][0] = (B)((r<<3)|(r>>2));
        palette[i][1] = (B)((g<<2)|(g>>4));
        palette[i][2] = (B)((b<<3)|(b>>2));
        palette[i][3] = 255;
    }
    for (U i = 0; i < 4; ++i) {
        U a = palette[0][i], b = palette[1][i];
        if (bc1 && endpoints[0] <= endpoints[1]) palette[2][i] = (B)((a+b)/2);
        else {
            palette[2][i] = (B)((2*a+b)/3);
            palette[3][i] = (B)((a+2*b)/3);
        }
    }
    for (U i = 0; i < 16; ++i)
        memcpy(out+4*i,palette[(block[4+i/4]>>(2*(i%4)))&3],4);
}

static void bcDecode(VkFormat format,U internal,U w,U h,const B *src,B *dst)
{
    U channels = bcChannels(format);
    bool snorm = format == VK_FORMAT_R8_SNORM || format == VK_FORMAT_R8G8_SNORM;
    bool bc1 = internal == 0x83F1 || internal == 0x8C4D;
    bool bc2 = internal == 0x83F2 || internal == 0x8C4E;
    for (U y = 0; y < h; y += 4) for (U x = 0; x < w; x += 4) {
        B pixels[64];
        if (channels < 4) {
            for (U i = 0; i < channels; ++i) bcChannel(src+8*i,pixels+i,channels,snorm);
            src += 8*channels;
        } else {
            bcColor(src+(bc1 ? 0 : 8),pixels,bc1);
            if (bc2) {
                for (U i = 0; i < 16; ++i)
                    pixels[4*i+3] = (B)(17*((src[i/2]>>(4*(i%2)))&15));
            } else if (!bc1) bcChannel(src,pixels+3,4,false);
            src += bc1 ? 8 : 16;
        }
        U width = w-x < 4 ? w-x : 4;
        for (U row = 0; row < 4 && row < h-y; ++row)
            memcpy(dst+((size_t)(y+row)*w+x)*channels,pixels+4*row*channels,width*channels);
    }
}
