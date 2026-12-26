API void boomPixelStorei(U name,int alignmentBytes)
{
    REQUIRE((name == 0x0CF5 || name == 0x0D05) && alignmentBytes == 1);
}

static VkImageSubresourceLayers imageSlice(Image *t,U aspect,U layer)
{
    return (VkImageSubresourceLayers){aspect,0,t->target == 0x806F ? 0 : layer,1};
}
static int sliceZ(Image *t,U layer) { return t->target == 0x806F ? (int)layer : 0; }

static void transferBytes(Image *t,U n,B *staged,B *host,bool read,bool bgra)
{
    if (t->aspect & VK_IMAGE_ASPECT_STENCIL_BIT) {
        U *words = (U*)host, *depth = (U*)staged;
        B *stencil = staged+4*n;
        for (U i = 0; i < n; ++i) {
            if (t->internal == 0x88F0) {
                if (read) words[i] = (downloadDepth(depth[i])<<8) | stencil[i];
                else { depth[i] = uploadDepth(words[i]>>8); stencil[i] = (B)words[i]; }
            } else if (read) {
                words[2*i] = depth[i];
                words[2*i+1] = stencil[i];
            } else {
                depth[i] = words[2*i];
                stencil[i] = (B)words[2*i+1];
            }
        }
        return;
    }
    B *src = read ? staged : host, *dst = read ? host : staged;
    if (bgra) {
        for (U i = 0; i < n; ++i) {
            U v = ((U*)src)[i];
            ((U*)dst)[i] = (v & 0xff00ff00u) | ((v & 255)<<16) | ((v>>16)&255);
        }
    } else if (t->internal == 0x8057 || t->internal == 0x8056) {
        // The guest's REV packed formats put red in the least significant bits.
        for (U i = 0; i < n; ++i) {
            U v = ((uint16_t*)src)[i];
            if (t->internal == 0x8057) v = (v & 0x83e0) | ((v & 31)<<10) | ((v>>10)&31);
            else v = read ? (v>>4) | (v<<12) : (v<<4) | (v>>12);
            ((uint16_t*)dst)[i] = (uint16_t)v;
        }
    } else memcpy(dst,src,(size_t)n*t->bytes);
}

static void uploadBC(Image *t,U level,U layer,const B *blocks)
{
    size_t slice = bcSliceBytes(t,level);
    memcpy(t->blocks+bcLevelOffset(t,level)+layer*slice,blocks,slice);
    U width = t->width>>level, height = t->height>>level;
    U stride = width*bcChannels(t->format);
    U rows = (ARENA/stride)&~3u;
    REQUIRE(rows);
    for (U y = 0; y < height; y += rows) {
        U h = height-y < rows ? height-y : rows;
        VkDeviceSize size = aligned(h*stride);
        reserve(size);
        READY();
        bcDecode(t->format,t->internal,width,h,blocks,mapped+cursor);
        VkBufferImageCopy copy = {
            .bufferOffset = cursor, .imageSubresource = imageSlice(t,t->aspect,layer),
            .imageOffset = {0,(int)y,sliceZ(t,layer)}, .imageExtent = {width,h,1} };
        copy.imageSubresource.mipLevel = level;
        cursor += size;
        transition(t,VK_IMAGE_LAYOUT_TRANSFER_DST_OPTIMAL);
        vkCmdCopyBufferToImage(cmd,staging,t->image,t->layout,1,&copy);
        blocks += (size_t)((h+3)/4)*((width+3)/4)*t->bytes;
    }
}

// The runtime transfers complete, tightly packed mip slices only. Stage a
// slice at a time so large texture arrays need not fit in one command batch.
static void transferImage(U id,int level,int x,int y,int z,int w,int h,int layers,
                          bool compressed,bool bgra,bool read,size_t capacity,void *data)
{
    REQUIRE(id < nextImage && (U)level < images[id].levels && !x && !y && z >= 0 && layers > 0 && data);
    Image *t = images+id;
    REQUIRE(t->image && (t->width>>level) == (U)w && (t->height>>level) == (U)h && (U)z+layers <= t->layers);
    REQUIRE(compressed == (t->block == 4) && t->bytes && (!bgra || t->format == VK_FORMAT_R8G8B8A8_UNORM));
    if (t->blocks) {
        size_t slice = bcSliceBytes(t,level);
        REQUIRE(slice <= capacity/(U)layers);
        if (read) memcpy(data,t->blocks+bcLevelOffset(t,level)+z*slice,slice*layers);
        else for (int i = 0; i < layers; ++i) {
            uploadBC(t,level,z+i,(B*)data+i*slice);
            READY();
        }
        return;
    }
    VkDeviceSize n = compressed ? ((w+3)/4)*(VkDeviceSize)((h+3)/4) : (VkDeviceSize)w*h;
    bool separate = (t->aspect & VK_IMAGE_ASPECT_STENCIL_BIT) != 0;
    VkDeviceSize bytes = n * (separate ? 5 : t->bytes);
    REQUIRE(bytes <= ARENA && n*t->bytes <= capacity/(U)layers);
    U aspect = separate ? VK_IMAGE_ASPECT_DEPTH_BIT : t->aspect;
    for (int i = 0; i < layers; ++i) {
        reserve(aligned(bytes));
        READY();
        B *staged = mapped+cursor;
        B *host = (B*)data+i*n*t->bytes;
        VkBufferImageCopy copies[2] = {{
            .bufferOffset = cursor, .imageSubresource = imageSlice(t,aspect,z+i),
            .imageOffset = {0,0,sliceZ(t,z+i)}, .imageExtent = {(U)w,(U)h,1} }};
        copies[0].imageSubresource.mipLevel = level;
        copies[1] = copies[0];
        copies[1].imageSubresource.aspectMask = VK_IMAGE_ASPECT_STENCIL_BIT;
        copies[1].bufferOffset += n*4;
        cursor += aligned(bytes);
        if (!read) {
            transferBytes(t,(U)n,staged,host,false,bgra);
            transition(t,VK_IMAGE_LAYOUT_TRANSFER_DST_OPTIMAL);
            vkCmdCopyBufferToImage(cmd,staging,t->image,t->layout,separate ? 2 : 1,copies);
            continue;
        }
        transition(t,VK_IMAGE_LAYOUT_TRANSFER_SRC_OPTIMAL);
        vkCmdCopyImageToBuffer(cmd,t->image,t->layout,staging,separate ? 2 : 1,copies);
        VkMemoryBarrier barrier = { .sType = VK_STRUCTURE_TYPE_MEMORY_BARRIER,
            .srcAccessMask = VK_ACCESS_TRANSFER_WRITE_BIT, .dstAccessMask = VK_ACCESS_HOST_READ_BIT };
        vkCmdPipelineBarrier(cmd,VK_PIPELINE_STAGE_TRANSFER_BIT,VK_PIPELINE_STAGE_HOST_BIT,0,1,&barrier,0,NULL,0,NULL);
        flush();
        READY();
        transferBytes(t,(U)n,staged,host,true,bgra);
    }
}

API void boomTextureSubImage3D(U id,int level,int x,int y,int z,int w,int h,int layers,U format,U type,void *data)
{
    (void)type;
    transferImage(id,level,x,y,z,w,h,layers,false,format == 0x80E1,false,SIZE_MAX,data);
}
API void boomTextureSubImage2D(U id,int level,int x,int y,int w,int h,U format,U type,void *data)
{
    boomTextureSubImage3D(id,level,x,y,0,w,h,1,format,type,data);
}
API void boomCompressedTextureSubImage3D(U id,int level,int x,int y,int z,int w,int h,int layers,U format,int size,void *data)
{
    REQUIRE(id < nextImage && format == images[id].internal && size >= 0);
    transferImage(id,level,x,y,z,w,h,layers,true,false,false,size,data);
}
API void boomCompressedTextureSubImage2D(U id,int level,int x,int y,int w,int h,U format,int size,void *data)
{
    boomCompressedTextureSubImage3D(id,level,x,y,0,w,h,1,format,size,data);
}
API void boomGetTextureSubImage(U id,int level,int x,int y,int z,int w,int h,int d,U format,U type,int size,void *data)
{
    (void)type;
    REQUIRE(size >= 0);
    transferImage(id,level,x,y,z,w,h,d,false,format == 0x80E1,true,size,data);
}
API void boomGetCompressedTextureSubImage(U id,int level,int x,int y,int z,int w,int h,int d,int size,void *data)
{
    REQUIRE(size >= 0);
    transferImage(id,level,x,y,z,w,h,d,true,false,true,size,data);
}
API void boomGetTextureImage(U id,int level,U format,U type,int size,void *data)
{
    REQUIRE(id < nextImage);
    Image *t = images+id;
    // Debug dumps request RGBA8 even for non-color attachments. Skip those
    // without touching the managed array or interpreting depth bits as color.
    if (format == 0x80E1 && (t->block == 4 || t->format != VK_FORMAT_R8G8B8A8_UNORM)) return;
    boomGetTextureSubImage(id,level,0,0,0,t->width,t->height,1,format,type,size,data);
}

API void boomCopyImageSubData(U src,U srcType,int level,int x,int y,int z,
                              U dst,U dstType,int mip,int dx,int dy,int dz,int w,int h,int d)
{
    (void)srcType; (void)dstType;
    REQUIRE(src && dst && src < nextImage && dst < nextImage && !level && !mip && d == 1);
    Image *a = images+src, *b = images+dst;
    REQUIRE(a->image && b->image && a->aspect == b->aspect && a->bytes == b->bytes && a->block == b->block);
    REQUIRE((U)z < a->layers && (U)dz < b->layers && !x && !y && !dx && !dy);
    REQUIRE((U)w == a->width && (U)w == b->width && (U)h == a->height && (U)h == b->height);
    if (a == b && z == dz) return;
    if (a->blocks) {
        REQUIRE(b->blocks);
        uploadBC(b,0,dz,a->blocks+z*bcSliceBytes(a,0));
        return;
    }
    begin();
    READY();
    if (a == b) transition(a,VK_IMAGE_LAYOUT_GENERAL);
    else {
        transition(a,VK_IMAGE_LAYOUT_TRANSFER_SRC_OPTIMAL);
        transition(b,VK_IMAGE_LAYOUT_TRANSFER_DST_OPTIMAL);
    }
    VkImageCopy copy = { imageSlice(a,a->aspect,z), {0,0,sliceZ(a,z)},
        imageSlice(b,b->aspect,dz), {0,0,sliceZ(b,dz)}, {(U)w,(U)h,1} };
    vkCmdCopyImage(cmd,a->image,a->layout,b->image,b->layout,1,&copy);
}
