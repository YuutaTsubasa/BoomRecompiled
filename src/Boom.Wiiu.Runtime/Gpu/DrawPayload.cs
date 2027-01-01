namespace Boom.Wiiu.Gpu;

internal sealed class DrawPayload
{
    internal const int CAPACITY = 512 * 1024;
    public readonly byte[] Bytes = new byte[CAPACITY];
    public int Length { get; private set; }

    public bool Begin(int indexBytes)
    {
        if ((uint)indexBytes > CAPACITY) return false;

        Length = indexBytes;
        return true;
    }

    public bool Reserve(int size)
    {
        if ((uint)size > CAPACITY - Length) return false;

        Length += size;
        return true;
    }

    public bool Append(ReadOnlySpan<byte> data)
    {
        var offset = Length;
        if (!Reserve(data.Length)) return false;

        data.CopyTo(Bytes.AsSpan(offset));
        return true;
    }
}
