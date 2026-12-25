static VkStencilOp stencilOp(U op)
{
    static const U table[] = {0x1E00,0,0x1E01,0x1E02,0x1E03,0x150A,0x8507,0x8508};
    for (U i = 0; i < 8; ++i) if (table[i] == op) return (VkStencilOp)i;
    fault("Stencil op",op);
    return VK_STENCIL_OP_KEEP;
}
static VkBlendFactor factor(U f)
{
    static const U table[] = {0,1,0x300,0x301,0x306,0x307,0x302,0x303,0x304,0x305,0x8001,0x8002,0x8003,0x8004,0x308};
    for (U i = 0; i < 15; ++i) if (table[i] == f) return (VkBlendFactor)i;
    fault("Blend factor",f);
    return VK_BLEND_FACTOR_ZERO;
}
static VkBlendOp equation(U op)
{
    static const U table[] = {0x8006,0x800A,0x800B,0x8007,0x8008};
    for (U i = 0; i < 5; ++i) if (table[i] == op) return (VkBlendOp)i;
    fault("Blend equation",op);
    return VK_BLEND_OP_ADD;
}
