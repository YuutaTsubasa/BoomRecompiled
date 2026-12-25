// Exercise the transfer-only path even on drivers that support native depth blits.
static void checkDepthCopy(U source,const U *values)
{
    U texture = 0, target = 0, read[16] = {0};
    U clear[16];
    for (U i = 0; i < 16; ++i) clear[i] = 0x33445500u+i;
    boomCreateTextures(0x0DE1,1,&texture);
    boomTextureStorage2D(texture,1,0x88F0,4,4);
    boomTextureSubImage2D(texture,0,0,0,4,4,0x84F9,0x84FA,clear);
    boomCreateFramebuffers(1,&target);
    boomNamedFramebufferTexture(target,0x821A,texture,0);
#ifdef GX2
    const U mask = 0x100, keep = 0xff;
#else
    const U mask = 0x500, keep = 0;
#endif
    bool original = packedBlit;
    packedBlit = false;
    boomBlitNamedFramebuffer(source,target,0,0,2,2,1,1,3,3,mask,0x2600);
    boomGetTextureImage(texture,0,0x84F9,0x84FA,sizeof read,read);
    for (U i = 0; i < 16; ++i) {
        U x = i%4, y = i/4;
        U expected = x && x < 3 && y && y < 3 ? values[(y-1)*2+x-1] : clear[i];
        U wanted = (expected & ~keep) | (clear[i] & keep);
        if (read[i] != wanted) fprintf(stderr,"Depth/stencil pixel %u: expected %08x, got %08x\n",i,wanted,read[i]);
        REQUIRE(read[i] == wanted);
    }
    boomBlitNamedFramebuffer(source,target,0,0,2,2,0,4,4,0,mask,0x2600);
    boomGetTextureImage(texture,0,0x84F9,0x84FA,sizeof read,read);
    packedBlit = original;
    for (U i = 0; i < 16; ++i) {
        U expected = values[(1-i/8)*2+(i%4)/2];
        U wanted = (expected & ~keep) | (clear[i] & keep);
        if (read[i] != wanted) fprintf(stderr,"Depth/stencil pixel %u: expected %08x, got %08x\n",i,wanted,read[i]);
        REQUIRE(read[i] == wanted);
    }
}
