// Some mobile drivers allow depth transfers but not depth blit destinations.
// Each region addresses one slice. GX2 copies only depth, CTR also copies stencil.
static VkBufferImageCopy depthRegion(VkImageSubresourceLayers slice, const VkOffset3D *ends)
{
    int x = ends[0].x, y = ends[0].y, x1 = ends[1].x, y1 = ends[1].y;
    return (VkBufferImageCopy){ .imageSubresource = slice,
        .imageOffset = {x < x1 ? x : x1,y < y1 ? y : y1,ends[0].z},
        .imageExtent = {(U)abs(x1-x),(U)abs(y1-y),1} };
}

static U nearestDepth(U i,U src,U dst,bool flip)
{
    U sample = flip ? dst-1-i : i;
    return (U)(((uint64_t)sample*2+1)*src/(2*dst));
}

static void copyDepth(Image *a,Image *b,VkImageBlit r)
{
    VkBufferImageCopy from = depthRegion(r.srcSubresource,r.srcOffsets);
    VkBufferImageCopy to = depthRegion(r.dstSubresource,r.dstOffsets);
    U w = from.imageExtent.width, h = from.imageExtent.height;
    U dw = to.imageExtent.width, dh = to.imageExtent.height;
    bool flipX = (r.srcOffsets[0].x > r.srcOffsets[1].x) != (r.dstOffsets[0].x > r.dstOffsets[1].x);
    bool flipY = (r.srcOffsets[0].y > r.srcOffsets[1].y) != (r.dstOffsets[0].y > r.dstOffsets[1].y);
    if (w == dw && h == dh && !flipX && !flipY) {
#if defined(GX2) && (defined(__APPLE__) || defined(BOOM_TEST_METAL_DEPTH))
        // MoltenVK copies both planes of a packed image even for a depth-only
        // vkCmdCopyImage. Route just the depth plane through GPU staging.
        if (a->aspect & VK_IMAGE_ASPECT_STENCIL_BIT) {
            const U stride = 4;
            U rows = ARENA / (w * stride);
            REQUIRE(rows);
            for (U y = 0; y < h; y += rows) {
                U count = h-y < rows ? h-y : rows;
                VkDeviceSize size = aligned((VkDeviceSize)w*count*stride);
                reserve(size);
                READY();
                from.bufferOffset = to.bufferOffset = cursor;
                from.imageExtent.height = to.imageExtent.height = count;
                cursor += size;
                vkCmdCopyImageToBuffer(cmd,a->image,a->layout,staging,1,&from);
                VkMemoryBarrier barrier = { .sType = VK_STRUCTURE_TYPE_MEMORY_BARRIER,
                    .srcAccessMask = VK_ACCESS_TRANSFER_WRITE_BIT, .dstAccessMask = VK_ACCESS_TRANSFER_READ_BIT };
                vkCmdPipelineBarrier(cmd,VK_PIPELINE_STAGE_TRANSFER_BIT,VK_PIPELINE_STAGE_TRANSFER_BIT,
                                     0,1,&barrier,0,NULL,0,NULL);
                vkCmdCopyBufferToImage(cmd,staging,b->image,b->layout,1,&to);
                from.imageOffset.y += (int)count;
                to.imageOffset.y += (int)count;
            }
            return;
        }
#endif
        VkImageCopy copy = {from.imageSubresource,from.imageOffset,to.imageSubresource,to.imageOffset,from.imageExtent};
        vkCmdCopyImage(cmd,a->image,a->layout,b->image,b->layout,1,&copy);
        return;
    }

    // Sample native depth bits directly, avoiding any floating-point round trip.
    for (U aspect = VK_IMAGE_ASPECT_DEPTH_BIT; aspect <= VK_IMAGE_ASPECT_STENCIL_BIT; aspect <<= 1) {
        if (!(aspect & r.srcSubresource.aspectMask)) continue;
        U stride = aspect == VK_IMAGE_ASPECT_STENCIL_BIT ? 1 : a->format == VK_FORMAT_D16_UNORM ? 2 : 4;
        VkDeviceSize input = (VkDeviceSize)w*h*stride, output = (VkDeviceSize)dw*dh*stride;
        reserve(aligned(input));
        READY();
        from.imageSubresource.aspectMask = to.imageSubresource.aspectMask = aspect;
        from.bufferOffset = cursor;
        vkCmdCopyImageToBuffer(cmd,a->image,a->layout,staging,1,&from);
        VkMemoryBarrier host = { .sType = VK_STRUCTURE_TYPE_MEMORY_BARRIER,
            .srcAccessMask = VK_ACCESS_TRANSFER_WRITE_BIT, .dstAccessMask = VK_ACCESS_HOST_READ_BIT };
        vkCmdPipelineBarrier(cmd,VK_PIPELINE_STAGE_TRANSFER_BIT,VK_PIPELINE_STAGE_HOST_BIT,0,1,&host,0,NULL,0,NULL);
        flush();
        READY();

        reserve(aligned(output));
        READY();
        B *pixels = malloc((size_t)input);
        REQUIRE(pixels);
        memcpy(pixels,mapped+from.bufferOffset,(size_t)input);
        to.bufferOffset = cursor;
        for (U y = 0; y < dh; ++y) {
            U sy = nearestDepth(y,h,dh,flipY);
            for (U x = 0; x < dw; ++x) {
                U sx = nearestDepth(x,w,dw,flipX);
                memcpy(mapped+cursor+(y*dw+x)*stride,pixels+(sy*w+sx)*stride,stride);
            }
        }
        free(pixels);
        cursor += aligned(output);
        vkCmdCopyBufferToImage(cmd,staging,b->image,b->layout,1,&to);
    }
}
