namespace Boom.Wiiu;

/// <summary>Reads the title movie through the Wii U game's Bink API on its guest thread.</summary>
public sealed class TitleVideo : IDisposable
{
    private const string MOVIE = "/vol/content/Sonic_Crytek/Movies/UI/start_press_a_view_bg.bk2";
    private const uint INVALID_HANDLE = 0;
    // The Wii U BINK handle points to BINKFRAMEBUFFERS. Each frame holds four
    // plane descriptors (allocate flag, guest address, pitch), including unused alpha.
    private const uint BUFFERS = 0xE0, CURRENT = 20, FRAMES = 24, PLANE_BYTES = 12, FRAME_BYTES = 4 * PLANE_BYTES;
    private readonly Cpu _cpu;
    private readonly uint _doFrame, _nextFrame, _close, _buffers;
    private uint _handle;

    public int Width { get; }
    public int Height { get; }
    public int Rate { get; }
    public int Divisor { get; }
    public int FrameCount { get; }

    private readonly IReadOnlyDictionary<string, uint> _symbols;

    public short[] DecodeMusic(ReadOnlyMemory<byte> cue) => TitleAudio.Decode(_cpu, _symbols, cue.Span);

    internal TitleVideo(Cpu cpu, IReadOnlyDictionary<string, uint> symbols)
    {
        _cpu = cpu;
        _symbols = symbols;
        _doFrame = symbols["BinkDoFrame"];
        _nextFrame = symbols["BinkNextFrame"];
        _close = symbols["BinkClose"];

        var path = SystemHeap.Alloc((uint)MOVIE.Length + 1);
        M.WriteCString(path, MOVIE);
        _handle = Guest.Call(cpu, symbols["BinkOpen"], path, 0);
        if (_handle == INVALID_HANDLE) throw new InvalidDataException("Bink could not open the title movie.");

        _CheckRange(_handle, BUFFERS + sizeof(uint));
        try
        {
            Width = (int)M.R32(_handle);
            Height = (int)M.R32(_handle + 4);
            FrameCount = (int)M.R32(_handle + 8);
            Rate = (int)M.R32(_handle + 20);
            Divisor = (int)M.R32(_handle + 24);
            if (Width is <= 0 or > 4096 || Height is <= 0 or > 4096 || (Width | Height) % 2 != 0 ||
                FrameCount <= 0 || Rate <= 0 || Divisor <= 0)
                throw new InvalidDataException("Invalid Bink title movie header.");

            _buffers = M.R32(_handle + BUFFERS);
            _CheckRange(_buffers, FRAMES + 2 * FRAME_BYTES);
            if (M.R32(_buffers) != 2)
                throw new InvalidDataException("Expected double-buffered Bink video.");
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    public void ReadFrame(Span<byte> destination)
    {
        ObjectDisposedException.ThrowIf(_handle == INVALID_HANDLE, this);
        int luma = Width * Height, chroma = luma / 4;
        if (destination.Length != luma + 2 * chroma)
            throw new ArgumentException("Invalid IYUV frame size.", nameof(destination));
        if (Guest.Call(_cpu, _doFrame, _handle) != 0)
            throw new InvalidDataException("Bink could not decode a title frame.");

        var index = M.R32(_buffers + CURRENT);
        if (index >= 2) throw new InvalidDataException("Invalid Bink frame index.");

        // Bink exposes Y, Cr, Cb. SDL IYUV expects Y, Cb, Cr.
        var frame = _buffers + FRAMES + index * FRAME_BYTES;
        _CopyPlane(frame, Width, destination[..luma]);
        _CopyPlane(frame + 2 * PLANE_BYTES, Width / 2, destination.Slice(luma, chroma));
        _CopyPlane(frame + PLANE_BYTES, Width / 2, destination[(luma + chroma)..]);
        Guest.Call(_cpu, _nextFrame, _handle); // Wraps to frame one after the last frame.
    }

    private static void _CopyPlane(uint plane, int width, Span<byte> pixels)
    {
        var address = M.R32(plane + 4);
        if (M.R32(plane + 8) != width)
            throw new InvalidDataException("Unexpected title movie plane pitch.");

        _CheckRange(address, (uint)pixels.Length);
        M.Span(address, pixels.Length).CopyTo(pixels);
    }

    private static void _CheckRange(uint address, uint length)
    {
        if (address < Runtime.DEFAULT_HEAP_START || (ulong)address + length > Runtime.TITLE_HEAP_END)
            throw new InvalidDataException("Bink buffer outside title heap.");
    }

    public void Dispose()
    {
        if (_handle == INVALID_HANDLE) return;

        try { Guest.Call(_cpu, _close, _handle); }
        finally
        {
            _handle = INVALID_HANDLE;
            Fs.CloseContent();
        }
    }
}
