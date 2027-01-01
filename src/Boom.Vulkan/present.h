#include "interpolation.h"

typedef struct {
    History history;
    VkSurfaceKHR surface;
    VkSwapchainKHR chain;
    VkSemaphore acquired, finished[16];
    VkImage targets[16];
    VkExtent2D extent;
    bool recreate;
#ifdef GX2_PRESENT_MODES
    bool dynamicMode, presented, resetHistory;
#endif
} Output;

static Output primary, *active = &primary;

static Output secondary;
static Image inactiveImage;

// Called on the SDL thread before the second window is published to the GPU thread.
API U boomAttachWindow(VkSurfaceKHR window)
{
    VkBool32 supported = VK_FALSE;
    if (secondary.surface || !window ||
        vkGetPhysicalDeviceSurfaceSupportKHR(gpu,family,window,&supported) != VK_SUCCESS || !supported)
        return 0;
    secondary.surface = window;
    return 1;
}

// Both draw interfaces address the default framebuffer as image zero.
// Keep both back buffers alive across frames and only exchange their metadata.
API void boomSelectWindow(U second)
{
    Output *next = second ? &secondary : &primary;
    if (active == next) return;
#ifdef GX2
    endRendering();
#endif
    Image previous = images[0];
    images[0] = inactiveImage;
    inactiveImage = previous;
    active = next;
}

static void closeWindow(Output *out)
{
    closeHistory(&out->history);
    vkDestroySemaphore(device,out->acquired,NULL);
    out->acquired = VK_NULL_HANDLE;
    for (U i = 0; i < 16; ++i) {
        vkDestroySemaphore(device,out->finished[i],NULL);
        out->finished[i] = VK_NULL_HANDLE;
    }
    if (out->chain) vkDestroySwapchainKHR(device,out->chain,NULL);
    out->chain = VK_NULL_HANDLE;
#ifdef GX2_PRESENT_MODES
    out->dynamicMode = out->presented = out->resetHistory = false;
#endif
}

static bool interpolateOutput;
#ifdef GX2_PRESENT_MODES
static VkPresentModeKHR nextMode(const Output *out)
{
    return out->presented && interpolateOutput ? VK_PRESENT_MODE_MAILBOX_KHR : VK_PRESENT_MODE_FIFO_KHR;
}
#endif

static void changeOutputMode(Output *out)
{
#ifdef GX2_PRESENT_MODES
    if (out->dynamicMode) {
        out->resetHistory = true;
        return;
    }
#endif
    out->recreate = true;
}

API void boomEnableInterpolation(void) { interpolateOutput = true; }
API void boomSetInterpolation(U enabled)
{
    if (interpolateOutput == (enabled != 0)) return;
    interpolateOutput = enabled != 0;
    changeOutputMode(&primary);
    changeOutputMode(&secondary);
}

// In FIFO mode a slower compositor can leave the entire queue full even on a
// high-refresh monitor. Mailbox retires superseded samples without tearing.
static VkPresentModeKHR presentMode(VkSurfaceKHR window)
{
    if (interpolateOutput) {
        VkPresentModeKHR modes[16];
        U n = 16;
        VkResult result = vkGetPhysicalDeviceSurfacePresentModesKHR(gpu,window,&n,modes);
        if (result == VK_SUCCESS || result == VK_INCOMPLETE) {
            for (U i = 0; i < n; ++i)
                if (modes[i] == VK_PRESENT_MODE_MAILBOX_KHR) return modes[i];
        }
    }
    return VK_PRESENT_MODE_FIFO_KHR;
}

static void openWindow(Output *out,U w,U h)
{
    VkSurfaceCapabilitiesKHR caps;
    VK(vkGetPhysicalDeviceSurfaceCapabilitiesKHR(gpu,out->surface,&caps));
    REQUIRE(caps.supportedUsageFlags & VK_IMAGE_USAGE_TRANSFER_DST_BIT);
    VkCompositeAlphaFlagBitsKHR surfaceAlpha = VK_COMPOSITE_ALPHA_OPAQUE_BIT_KHR;
    if (!(caps.supportedCompositeAlpha & surfaceAlpha)) surfaceAlpha = VK_COMPOSITE_ALPHA_INHERIT_BIT_KHR;
    REQUIRE(caps.supportedCompositeAlpha & surfaceAlpha);
    out->extent = caps.currentExtent;
    if (out->extent.width == UINT32_MAX) {
        out->extent.width = w < caps.minImageExtent.width ? caps.minImageExtent.width : w;
        out->extent.height = h < caps.minImageExtent.height ? caps.minImageExtent.height : h;
        if (out->extent.width > caps.maxImageExtent.width) out->extent.width = caps.maxImageExtent.width;
        if (out->extent.height > caps.maxImageExtent.height) out->extent.height = caps.maxImageExtent.height;
    }
    if (!out->extent.width || !out->extent.height) return;
    VkSurfaceFormatKHR formats[128];
    U n = 128;
    VK(vkGetPhysicalDeviceSurfaceFormatsKHR(gpu,out->surface,&n,formats));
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
    VkSwapchainCreateInfoKHR info = { .sType = VK_STRUCTURE_TYPE_SWAPCHAIN_CREATE_INFO_KHR, .surface = out->surface,
        .minImageCount = count, .imageFormat = formats[i].format, .imageColorSpace = formats[i].colorSpace,
        .imageExtent = out->extent, .imageArrayLayers = 1, .imageUsage = VK_IMAGE_USAGE_TRANSFER_DST_BIT,
        .preTransform = caps.currentTransform, .compositeAlpha = surfaceAlpha,
        .presentMode = presentMode(out->surface), .clipped = VK_TRUE };
#ifdef __ANDROID__
    // The blit produces an unrotated landscape image. Let Android apply the panel rotation.
    if (caps.supportedTransforms & VK_SURFACE_TRANSFORM_IDENTITY_BIT_KHR)
        info.preTransform = VK_SURFACE_TRANSFORM_IDENTITY_BIT_KHR;
#endif
#ifdef GX2_PRESENT_MODES
    const VkPresentModeKHR modes[] = {VK_PRESENT_MODE_FIFO_KHR, VK_PRESENT_MODE_MAILBOX_KHR};
    VkSwapchainPresentModesCreateInfoEXT available = {
        .sType = VK_STRUCTURE_TYPE_SWAPCHAIN_PRESENT_MODES_CREATE_INFO_EXT,
        .presentModeCount = 2, .pPresentModes = modes };
    if (compatibleModes(out->surface,modes[0],count) && compatibleModes(out->surface,modes[1],count)) {
        info.pNext = &available;
        out->dynamicMode = true;
    }
#endif
    VK(vkCreateSwapchainKHR(device,&info,NULL,&out->chain));
    n = 16;
    VK(vkGetSwapchainImagesKHR(device,out->chain,&n,out->targets));
    VkSemaphoreCreateInfo create = { .sType = VK_STRUCTURE_TYPE_SEMAPHORE_CREATE_INFO };
    VK(vkCreateSemaphore(device,&create,NULL,&out->acquired));
    // Presentation can outlive queue submission. Reuse only after reacquiring that image.
    for (i = 0; i < n; ++i) VK(vkCreateSemaphore(device,&create,NULL,&out->finished[i]));
}

API void boomResize(U w,U h)
{
    Output *out = active;
    Image *t = images;
    if (t->width == w && t->height == h && !out->recreate && (out->chain || !out->surface)) return;
    flush();
    READY();
    VK(vkDeviceWaitIdle(device));
    closeWindow(out);
    out->recreate = false;
    destroy(t);
    t->layers = 1;
    createImage(t,VK_FORMAT_R8G8B8A8_UNORM,w,h);
    READY();
    if (out->surface) openWindow(out,w,h);
}

API void boomCaptureFrame(void)
{
    captureFrame(&active->history,images);
#ifdef GX2_PRESENT_MODES
    if (active->resetHistory) {
        active->history.ready = false;
        active->resetHistory = false;
    }
#endif
}

// Read by the GPU thread immediately after either presentation entry point.
static U didPresent;
API U boomDidPresent(void) { return didPresent; }

static void presentFrame(Output *out, bool generated, float fraction)
{
    READY();
    if (!out->chain) { flush(); return; }
#ifdef GX2_PIPELINED_PRESENT
    // Retire the previous batch before reusing the acquire semaphore.
    finishPresent();
    READY();
#endif
    U index;
    // Do not let an occluded or slower secondary display stall the main window.
    uint64_t timeout = !generated && out == &primary ? UINT64_MAX : 0;
    VkResult status = vkAcquireNextImageKHR(device,out->chain,timeout,out->acquired,VK_NULL_HANDLE,&index);
    if (status == VK_NOT_READY || status == VK_TIMEOUT) { flush(); return; }
    if (status == VK_ERROR_OUT_OF_DATE_KHR) { out->recreate = true; flush(); return; }
    if (status == VK_SUBOPTIMAL_KHR) out->recreate = true;
    else VK(status);
    Image target = { .image = out->targets[index], .aspect = VK_IMAGE_ASPECT_COLOR_BIT, .layers = 1 };
#ifdef GX2
    target.levels = 1;
#endif
    History *history = &out->history;
    Image *t = generated ? &history->current : images;
    if (generated && fraction < 1.0f && history->ready) {
        interpolate(history,fraction);
        READY();
        t = &history->result;
    }
    begin();
    READY();
    transition(t,VK_IMAGE_LAYOUT_TRANSFER_SRC_OPTIMAL);
    transition(&target,VK_IMAGE_LAYOUT_TRANSFER_DST_OPTIMAL);
    VkImageBlit copy = { {t->aspect,0,0,1}, {{0,(int)t->height,0},{(int)t->width,0,1}},
        {t->aspect,0,0,1}, {{0,0,0},{(int)out->extent.width,(int)out->extent.height,1}} };
    vkCmdBlitImage(cmd,t->image,t->layout,target.image,target.layout,1,&copy,VK_FILTER_NEAREST);
    transition(&target,VK_IMAGE_LAYOUT_PRESENT_SRC_KHR);
    submit(out->acquired,out->finished[index]);
    READY();
    VkPresentInfoKHR info = { .sType = VK_STRUCTURE_TYPE_PRESENT_INFO_KHR, .waitSemaphoreCount = 1,
        .pWaitSemaphores = &out->finished[index], .swapchainCount = 1, .pSwapchains = &out->chain, .pImageIndices = &index };
#ifdef GX2_PRESENT_MODES
    VkPresentModeKHR mode = nextMode(out);
    VkSwapchainPresentModeInfoEXT selection = { .sType = VK_STRUCTURE_TYPE_SWAPCHAIN_PRESENT_MODE_INFO_EXT,
        .swapchainCount = 1, .pPresentModes = &mode };
    if (out->dynamicMode) info.pNext = &selection;
#endif
    status = vkQueuePresentKHR(queue,&info);
    didPresent = status == VK_SUCCESS || status == VK_SUBOPTIMAL_KHR;
#ifdef GX2_PRESENT_MODES
    if (didPresent) out->presented = true;
#endif
    if (status == VK_ERROR_OUT_OF_DATE_KHR || status == VK_SUBOPTIMAL_KHR) out->recreate = true;
    else VK(status);
}

API void boomPresent(void)
{
    didPresent = 0;
    presentFrame(active,false,1.0f);
}

API void boomInterpolate(U second,float fraction)
{
    didPresent = 0;
    Output *out = second ? &secondary : &primary;
#ifdef GX2_PRESENT_MODES
    if (out->resetHistory) return;
#endif
    if (out->history.current.image && !out->recreate) presentFrame(out,true,fraction);
}
