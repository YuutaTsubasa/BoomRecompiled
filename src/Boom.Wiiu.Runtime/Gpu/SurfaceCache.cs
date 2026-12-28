namespace Boom.Wiiu.Gpu;

internal readonly record struct SurfaceKey(
    uint Address, uint Width, uint Height, uint Layers, uint Format, uint Target, bool Depth, int Levels, int Scale = RenderQuality.NATIVE);

internal sealed class SurfaceWriters<T> where T : class
{
    private readonly Dictionary<(uint, uint, uint), T> _latest = new();

    internal T? Find(uint address, uint width, uint height) =>
        _latest.GetValueOrDefault((address, width, height));

    internal T? Forget(uint address, uint width, uint height) =>
        _latest.Remove((address, width, height), out var previous) ? previous : null;

    internal T? Publish(SurfaceKey key, T value)
    {
        var location = (key.Address, key.Width, key.Height);
        var previous = _latest.GetValueOrDefault(location);
        _latest[location] = value;
        return previous == value ? null : previous;
    }
}
