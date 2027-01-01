namespace Boom.Wiiu.Gpu;

internal readonly record struct SurfaceKey(
    uint Address, uint Width, uint Height, uint Layers, uint Format, uint Target, bool Depth, int Levels, int Scale = RenderQuality.NATIVE);

internal readonly record struct TextureView(uint Format, uint Target, uint Layers)
{
    private const uint MAX_COMPRESSED_DRAW_ELEMENTS = 2048;

    public bool CanRecordCompressed(TextureView requested, uint elements, bool gpuWritten, bool dirty, bool cachedIndices) =>
        (cachedIndices || elements <= MAX_COMPRESSED_DRAW_ELEMENTS) && gpuWritten && !dirty && this == requested;
}

internal sealed class SurfaceWriters<T> where T : class
{
    private readonly Dictionary<(uint, uint, uint), T> _latest = new();
    private readonly Dictionary<(uint, uint, uint), T> _aliases = new();

    internal void Alias(uint address, uint width, uint height, T value) =>
        _aliases[(address, width, height)] = value;

    internal T? FindAlias(uint address, uint width, uint height) =>
        _aliases.GetValueOrDefault((address, width, height));

    internal T? Find(uint address, uint width, uint height) =>
        _latest.GetValueOrDefault((address, width, height));

    internal T? Forget(uint address, uint width, uint height)
    {
        var location = (address, width, height);
        _aliases.Remove(location);
        return _latest.Remove(location, out var previous) ? previous : null;
    }

    internal T? Publish(SurfaceKey key, T value)
    {
        var location = (key.Address, key.Width, key.Height);
        var previous = _latest.GetValueOrDefault(location);
        _latest[location] = value;
        return previous == value ? null : previous;
    }
}
