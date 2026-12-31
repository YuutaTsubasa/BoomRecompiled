#if defined(_WIN32) && defined(GX2) && defined(VK_EXT_swapchain_maintenance1)
#define GX2_PRESENT_MODES
enum { EXTRA_EXTENSIONS = 2, MAX_INSTANCE_NAMES = 32, MAX_MODES = 16 };
static PFN_vkGetPhysicalDeviceSurfaceCapabilities2KHR querySurface;
static bool switchModes;

static bool hasExtension(const VkExtensionProperties *list, U n, const char *name)
{
    for (U i = 0; i < n; ++i)
        if (!strcmp(list[i].extensionName,name)) return true;
    return false;
}

static void requestSurfaceModes(VkInstanceCreateInfo *info, const char **names)
{
    querySurface = NULL;
    U count = info->enabledExtensionCount;
    if (!count || count > MAX_INSTANCE_NAMES - EXTRA_EXTENSIONS) return;
    U n = 0;
    if (vkEnumerateInstanceExtensionProperties(NULL,&n,NULL) || !n) return;
    VkExtensionProperties *list = calloc(n,sizeof(*list));
    if (!list) return;
    bool available = !vkEnumerateInstanceExtensionProperties(NULL,&n,list) &&
        hasExtension(list,n,VK_KHR_GET_SURFACE_CAPABILITIES_2_EXTENSION_NAME) &&
        hasExtension(list,n,VK_EXT_SURFACE_MAINTENANCE_1_EXTENSION_NAME);
    free(list);
    if (!available) return;

    for (U i = 0; i < count; ++i) names[i] = info->ppEnabledExtensionNames[i];
    const char *required[] = {VK_KHR_GET_SURFACE_CAPABILITIES_2_EXTENSION_NAME, VK_EXT_SURFACE_MAINTENANCE_1_EXTENSION_NAME};
    for (U i = 0; i < EXTRA_EXTENSIONS; ++i) {
        U j = 0;
        while (j < count && strcmp(names[j],required[i])) ++j;
        if (j == count) names[count++] = required[i];
    }
    info->enabledExtensionCount = count;
    info->ppEnabledExtensionNames = names;
}

static bool supportsPresentModes(VkPhysicalDeviceSwapchainMaintenance1FeaturesEXT *maintenance)
{
    if (!surface || !querySurface) return false;
    U n = 0;
    if (vkEnumerateDeviceExtensionProperties(gpu,NULL,&n,NULL) || !n) return false;
    VkExtensionProperties *list = calloc(n,sizeof(*list));
    if (!list) return false;
    bool available = !vkEnumerateDeviceExtensionProperties(gpu,NULL,&n,list) &&
        hasExtension(list,n,VK_EXT_SWAPCHAIN_MAINTENANCE_1_EXTENSION_NAME);
    free(list);
    if (!available) return false;

    VkPhysicalDeviceFeatures2 features = { .sType = VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_FEATURES_2, .pNext = maintenance };
    vkGetPhysicalDeviceFeatures2(gpu,&features);
    return maintenance->swapchainMaintenance1 != VK_FALSE;
}

static bool compatibleModes(VkSurfaceKHR window, VkPresentModeKHR initial, U imagesNeeded)
{
    if (!switchModes) return false;
    VkSurfacePresentModeEXT mode = { .sType = VK_STRUCTURE_TYPE_SURFACE_PRESENT_MODE_EXT, .presentMode = initial };
    VkPhysicalDeviceSurfaceInfo2KHR surfaceInfo = { .sType = VK_STRUCTURE_TYPE_PHYSICAL_DEVICE_SURFACE_INFO_2_KHR,
        .pNext = &mode, .surface = window };
    VkPresentModeKHR supported[MAX_MODES];
    VkSurfacePresentModeCompatibilityEXT choices = { .sType = VK_STRUCTURE_TYPE_SURFACE_PRESENT_MODE_COMPATIBILITY_EXT,
        .presentModeCount = MAX_MODES, .pPresentModes = supported };
    VkSurfaceCapabilities2KHR caps = { .sType = VK_STRUCTURE_TYPE_SURFACE_CAPABILITIES_2_KHR, .pNext = &choices };
    if (querySurface(gpu,&surfaceInfo,&caps) != VK_SUCCESS) return false;
    if (imagesNeeded < caps.surfaceCapabilities.minImageCount ||
        (caps.surfaceCapabilities.maxImageCount && imagesNeeded > caps.surfaceCapabilities.maxImageCount)) return false;

    bool fifo = false, mailbox = false;
    for (U i = 0; i < choices.presentModeCount; ++i) {
        fifo |= supported[i] == VK_PRESENT_MODE_FIFO_KHR;
        mailbox |= supported[i] == VK_PRESENT_MODE_MAILBOX_KHR;
    }
    return fifo && mailbox;
}
#endif
