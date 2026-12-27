namespace Boom.Formats.Ctr;

public sealed class SubStream(Stream inner, long start, long length) : Stream
{
    private long _position;
    public override bool CanRead => true;
    public override bool CanSeek => true;
    public override bool CanWrite => false;
    public override long Length => length;
    public override long Position { get => _position; set => _position = value; }

    public override int Read(byte[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));

    public override int Read(Span<byte> buffer)
    {
        var remaining = length - _position;
        const int eof = 0;
        if (remaining <= 0) return eof;

        if (buffer.Length > remaining) buffer = buffer[..(int)remaining];
        lock (inner)
        {
            inner.Position = start + _position;
            var n = inner is RomFsOverlay ? inner.ReadAtLeast(buffer, buffer.Length, throwOnEndOfStream: false) : inner.Read(buffer);
            _position += n;
            return n;
        }
    }

    public override long Seek(long offset, SeekOrigin origin) => _position = origin switch
    {
        SeekOrigin.Begin => offset,
        SeekOrigin.Current => _position + offset,
        _ => length + offset,
    };

    public SubStream Slice(long offset, long size) => new(inner, start + offset, size);
    public override void Flush() { }
    public override void SetLength(long value) => throw new NotSupportedException();
    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
}
