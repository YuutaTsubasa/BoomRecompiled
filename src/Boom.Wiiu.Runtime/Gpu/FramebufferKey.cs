using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Boom.Wiiu.Gpu;

[InlineArray(ATTACHMENT_COUNT)]
internal struct FramebufferKey : IEquatable<FramebufferKey>
{
    internal readonly record struct Attachment(uint Texture, uint Slice);

    private const char DELIMITER = ',', SLICE_SEPARATOR = ':';
    internal const int COLOR_COUNT = 8, DEPTH = COLOR_COUNT;
    private const int ATTACHMENT_COUNT = COLOR_COUNT + 1;
    private Attachment _first;

    public readonly bool Equals(FramebufferKey other) =>
        MemoryMarshal.AsBytes((ReadOnlySpan<Attachment>)this).SequenceEqual(MemoryMarshal.AsBytes((ReadOnlySpan<Attachment>)other));

    public override readonly bool Equals(object? obj) => obj is FramebufferKey other && Equals(other);

    public override readonly int GetHashCode()
    {
        var hash = new HashCode();
        hash.AddBytes(MemoryMarshal.AsBytes((ReadOnlySpan<Attachment>)this));
        return hash.ToHashCode();
    }

    public override readonly string ToString() => string.Join(DELIMITER, this[..].ToArray().Select(slot => $"{slot.Texture}{SLICE_SEPARATOR}{slot.Slice}"));
}
