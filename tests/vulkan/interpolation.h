// Synthetic animation with a static HUD, a moving textured stripe and a cut.
// Both modules exercise the exact history buffers and graphics pipelines used
// by the swapchain path without needing a physical display.
enum { TEST_W = 96, TEST_H = 64, TEST_BYTES = TEST_W*TEST_H*4 };
static void testFrame(U shift, bool cut)
{
    reserve(TEST_BYTES);
    READY();
    U *pixels = (U*)(mapped+cursor);
    for (U y = 0; y < TEST_H; y++) {
        for (U x = 0; x < TEST_W; x++) {
            U oldX = x - shift;
            U shade = oldX >= 24 && oldX < 72 ? 45 + (oldX*37 + y*19)%125 : 0;
            pixels[y*TEST_W+x] = cut ? 0xffffffff : y < 8 ? 0xff00ff00 : 0xff000000 | shade*0x10101;
        }
    }
    VkBufferImageCopy copy = { .bufferOffset = cursor, .imageSubresource = {VK_IMAGE_ASPECT_COLOR_BIT,0,0,1},
        .imageExtent = {TEST_W,TEST_H,1} };
    cursor += aligned(TEST_BYTES);
    transition(images,VK_IMAGE_LAYOUT_TRANSFER_DST_OPTIMAL);
    vkCmdCopyBufferToImage(cmd,staging,images->image,images->layout,1,&copy);
    boomCaptureFrame();
}

static void checkPhase(float fraction,U shift, bool cut)
{
    History *h = &primary.history;
    interpolate(h,fraction);
    READY();
    reserve(TEST_BYTES);
    READY();
    VkBufferImageCopy copy = { .bufferOffset = cursor, .imageSubresource = {VK_IMAGE_ASPECT_COLOR_BIT,0,0,1},
        .imageExtent = {TEST_W,TEST_H,1} };
    transition(&h->result,VK_IMAGE_LAYOUT_TRANSFER_SRC_OPTIMAL);
    vkCmdCopyImageToBuffer(cmd,h->result.image,h->result.layout,staging,1,&copy);
    flush();
    READY();
    const U *pixels = (U*)(mapped+copy.bufferOffset);
    if (cut) {
        for (U i=0;i<TEST_W*TEST_H;i++) REQUIRE(pixels[i] == 0xffffffff);
        return;
    }
    for (U i=0;i<TEST_W*8;i++) REQUIRE(pixels[i] == 0xff00ff00);
    U matches = 0;
    for (U y=16;y<48;y++) {
        for (U x=36;x<60;x++) {
            U expected = 45 + ((x-shift)*37 + y*19)%125;
            if ((pixels[y*TEST_W+x]&255) == expected) ++matches;
        }
    }
    REQUIRE(matches > 32*24*9/10);
}

// Conflicting local matches must not pull a straight edge in opposite
// directions. Inject a checkerboard of equally "good" +/-8 pixel matches.
static void conflictingMotion(void)
{
    Image *flow = &primary.history.flow;
    U count = flow->width * flow->height;
    reserve(count*sizeof(U));
    READY();
    U *pixels = (U*)(mapped+cursor);
    for (U i = 0; i < count; ++i)
        pixels[i] = 0x8000 | (((i % flow->width + i / flow->width) & 1) ? 191 : 64);
    VkBufferImageCopy copy = { .bufferOffset = cursor, .imageSubresource = {VK_IMAGE_ASPECT_COLOR_BIT,0,0,1},
        .imageExtent = {flow->width,flow->height,1} };
    cursor += aligned(count*sizeof(U));
    transition(flow,VK_IMAGE_LAYOUT_TRANSFER_DST_OPTIMAL);
    vkCmdCopyBufferToImage(cmd,staging,flow->image,flow->layout,1,&copy);
    checkPhase(.25f,0,false);
    checkPhase(.75f,8,false);
}

static void checkInterpolation(void)
{
    boomResize(TEST_W,TEST_H);
    testFrame(0,false);
    REQUIRE(!primary.history.ready);
    testFrame(8,false);
    REQUIRE(primary.history.ready);
    checkPhase(.25f,2,false);
    checkPhase(.5f,4,false);
    checkPhase(.75f,6,false);
    conflictingMotion();
    testFrame(0,true);
    checkPhase(.5f,0,true);
#ifdef GX2_PRESENT_MODES
    primary.dynamicMode = true;
    boomSetInterpolation(1);
    REQUIRE(!primary.recreate && primary.resetHistory && secondary.recreate);
    REQUIRE(nextMode(&primary) == VK_PRESENT_MODE_FIFO_KHR);
    primary.presented = true;
    REQUIRE(nextMode(&primary) == VK_PRESENT_MODE_MAILBOX_KHR);
    testFrame(0,false);
    REQUIRE(!primary.resetHistory && !primary.history.ready);
    testFrame(8,false);
    REQUIRE(primary.history.ready);
    boomSetInterpolation(0);
    REQUIRE(nextMode(&primary) == VK_PRESENT_MODE_FIFO_KHR);
    REQUIRE(!primary.recreate && primary.resetHistory);
    primary.recreate = true;
    boomSetInterpolation(1);
    REQUIRE(primary.recreate);
    boomSetInterpolation(0);
#endif
    boomResize(TEST_H,TEST_W);
    REQUIRE(!primary.history.ready && !primary.history.current.image);
    puts("PASS interpolated motion, static HUD, cut and resize");
}
