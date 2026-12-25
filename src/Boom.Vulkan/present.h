static VkSwapchainKHR chain;
static VkSemaphore acquired, finished[16];
static VkImage targets[16];
static VkExtent2D extent;
static bool recreate;

static void closeWindow(void)
{
    vkDestroySemaphore(device,acquired,NULL);
    acquired = VK_NULL_HANDLE;
    for (U i = 0; i < 16; ++i) {
        vkDestroySemaphore(device,finished[i],NULL);
        finished[i] = VK_NULL_HANDLE;
    }
    if (chain) vkDestroySwapchainKHR(device,chain,NULL);
    chain = VK_NULL_HANDLE;
}

static void openWindow(U w,U h)
{
    VkSurfaceCapabilitiesKHR caps;
    VK(vkGetPhysicalDeviceSurfaceCapabilitiesKHR(gpu,surface,&caps));
    REQUIRE(caps.supportedUsageFlags & VK_IMAGE_USAGE_TRANSFER_DST_BIT);
    VkCompositeAlphaFlagBitsKHR surfaceAlpha = VK_COMPOSITE_ALPHA_OPAQUE_BIT_KHR;
    if (!(caps.supportedCompositeAlpha & surfaceAlpha)) surfaceAlpha = VK_COMPOSITE_ALPHA_INHERIT_BIT_KHR;
    REQUIRE(caps.supportedCompositeAlpha & surfaceAlpha);
    extent = caps.currentExtent;
    if (extent.width == UINT32_MAX) {
        extent.width = w < caps.minImageExtent.width ? caps.minImageExtent.width : w;
        extent.height = h < caps.minImageExtent.height ? caps.minImageExtent.height : h;
        if (extent.width > caps.maxImageExtent.width) extent.width = caps.maxImageExtent.width;
        if (extent.height > caps.maxImageExtent.height) extent.height = caps.maxImageExtent.height;
    }
    if (!extent.width || !extent.height) return;
    VkSurfaceFormatKHR formats[128];
    U n = 128;
    VK(vkGetPhysicalDeviceSurfaceFormatsKHR(gpu,surface,&n,formats));
    U i;
    for (i = 0; i < n; ++i) {
        VkFormat f = formats[i].format;
        if ((f == VK_FORMAT_B8G8R8A8_UNORM || f == VK_FORMAT_R8G8B8A8_UNORM) &&
            formats[i].colorSpace == VK_COLOR_SPACE_SRGB_NONLINEAR_KHR) break;
    }
    REQUIRE(i < n);
    VkFormatProperties features;
    vkGetPhysicalDeviceFormatProperties(gpu,formats[i].format,&features);
    REQUIRE(features.optimalTilingFeatures & VK_FORMAT_FEATURE_BLIT_DST_BIT);
    U count = caps.minImageCount+1;
    if (caps.maxImageCount && count > caps.maxImageCount) count = caps.maxImageCount;
    VkSwapchainCreateInfoKHR info = { .sType = VK_STRUCTURE_TYPE_SWAPCHAIN_CREATE_INFO_KHR, .surface = surface,
        .minImageCount = count, .imageFormat = formats[i].format, .imageColorSpace = formats[i].colorSpace,
        .imageExtent = extent, .imageArrayLayers = 1, .imageUsage = VK_IMAGE_USAGE_TRANSFER_DST_BIT,
        .preTransform = caps.currentTransform, .compositeAlpha = surfaceAlpha,
        .presentMode = VK_PRESENT_MODE_FIFO_KHR, .clipped = VK_TRUE };
    VK(vkCreateSwapchainKHR(device,&info,NULL,&chain));
    n = 16;
    VK(vkGetSwapchainImagesKHR(device,chain,&n,targets));
    VkSemaphoreCreateInfo create = { .sType = VK_STRUCTURE_TYPE_SEMAPHORE_CREATE_INFO };
    VK(vkCreateSemaphore(device,&create,NULL,&acquired));
    // Presentation can outlive queue submission. Reuse only after reacquiring that image.
    for (i = 0; i < n; ++i) VK(vkCreateSemaphore(device,&create,NULL,&finished[i]));
}

API void boomResize(U w,U h)
{
    Image *t = images;
    if (t->width == w && t->height == h && !recreate && (chain || !surface)) return;
    flush();
    READY();
    VK(vkDeviceWaitIdle(device));
    closeWindow();
    recreate = false;
    destroy(t);
    t->layers = 1;
    createImage(t,VK_FORMAT_R8G8B8A8_UNORM,w,h);
    READY();
    if (surface) openWindow(w,h);
}

API void boomPresent(void)
{
    READY();
    if (!chain) { flush(); return; }
    U index;
    VkResult status = vkAcquireNextImageKHR(device,chain,UINT64_MAX,acquired,VK_NULL_HANDLE,&index);
    if (status == VK_ERROR_OUT_OF_DATE_KHR) { recreate = true; flush(); return; }
    if (status == VK_SUBOPTIMAL_KHR) recreate = true;
    else VK(status);
    Image target = { .image = targets[index], .aspect = VK_IMAGE_ASPECT_COLOR_BIT, .layers = 1 };
    Image *t = images;
    begin();
    READY();
    transition(t,VK_IMAGE_LAYOUT_TRANSFER_SRC_OPTIMAL);
    transition(&target,VK_IMAGE_LAYOUT_TRANSFER_DST_OPTIMAL);
    VkImageBlit copy = { {t->aspect,0,0,1}, {{0,(int)t->height,0},{(int)t->width,0,1}},
        {t->aspect,0,0,1}, {{0,0,0},{(int)extent.width,(int)extent.height,1}} };
    vkCmdBlitImage(cmd,t->image,t->layout,target.image,target.layout,1,&copy,VK_FILTER_NEAREST);
    transition(&target,VK_IMAGE_LAYOUT_PRESENT_SRC_KHR);
    submit(acquired,finished[index]);
    READY();
    VkPresentInfoKHR info = { .sType = VK_STRUCTURE_TYPE_PRESENT_INFO_KHR, .waitSemaphoreCount = 1,
        .pWaitSemaphores = &finished[index], .swapchainCount = 1, .pSwapchains = &chain, .pImageIndices = &index };
    status = vkQueuePresentKHR(queue,&info);
    if (status == VK_ERROR_OUT_OF_DATE_KHR || status == VK_SUBOPTIMAL_KHR) recreate = true;
    else VK(status);
}
