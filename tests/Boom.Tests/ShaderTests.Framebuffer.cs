using Boom.Wiiu.Gpu;

namespace Boom.Tests;

internal static partial class ShaderTests
{
    internal static void Gx2Framebuffers()
    {
        const uint texture = 0x80000001, layer = 3, nextLayer = 4, otherTexture = 1;
        var cache = new Dictionary<FramebufferKey, int>();
        Enumerable.Range(0, FramebufferKey.COLOR_COUNT).Append(FramebufferKey.DEPTH).ToList().ForEach(slot =>
        {
            var key = new FramebufferKey();
            key[slot] = new(texture, layer);
            cache.Add(key, slot);
            key[slot] = new(texture, nextLayer);
            Check.Equal(false, cache.ContainsKey(key));
            key[slot] = new(otherTexture, layer);
            Check.Equal(false, cache.ContainsKey(key));
            key[slot] = new(texture, layer);
            Check.Equal(slot, cache[key]);
        });

        var combined = new FramebufferKey();
        combined[0] = new(texture, layer);
        combined[FramebufferKey.DEPTH] = new(texture, layer);
        Check.Equal(false, cache.ContainsKey(combined));
        combined[0] = default;
        Check.Equal(FramebufferKey.DEPTH, cache[combined]);
    }
}
