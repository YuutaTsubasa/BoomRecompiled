namespace Boom.Wiiu;

public sealed class TitleVideo : IDisposable
{
    private const string MOVIE = "/vol/content/Sonic_Crytek/Movies/UI/start_press_a_view_bg.bk2";
    private const string DO_FRAME = "BinkDoFrame", NEXT_FRAME = "BinkNextFrame", CLOSE = "BinkClose", OPEN = "BinkOpen";
    private const uint INVALID_HANDLE = 0, OPEN_FLAGS = 0, TERMINATOR_BYTES = 1;
    private const int MAX_DIMENSION = 4096, CHROMA_SCALE = 2, CHROMA_PLANES = 2;
    private const uint HEIGHT_OFFSET = 4, FRAME_COUNT_OFFSET = 8, RATE_OFFSET = 20, DIVISOR_OFFSET = 24;
    private const uint POINTER_BYTES = sizeof(uint), BUFFER_COUNT = 2, PLANE_ADDRESS = 4, PLANE_PITCH = 8;
    private const uint CR_OFFSET = PLANE_BYTES, CB_OFFSET = 2 * PLANE_BYTES;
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
        _doFrame = symbols[DO_FRAME];
        _nextFrame = symbols[NEXT_FRAME];
        _close = symbols[CLOSE];

        var path = SystemHeap.Alloc((uint)MOVIE.Length + TERMINATOR_BYTES);
        M.WriteCString(path, MOVIE);
        _handle = Guest.Call(cpu, symbols[OPEN], path, OPEN_FLAGS);
        if (_handle == INVALID_HANDLE) throw new InvalidDataException("Bink could not open the title movie.");

        _CheckRange(_handle, BUFFERS + POINTER_BYTES);
        try
        {
            Width = (int)M.R32(_handle);
            Height = (int)M.R32(_handle + HEIGHT_OFFSET);
            FrameCount = (int)M.R32(_handle + FRAME_COUNT_OFFSET);
            Rate = (int)M.R32(_handle + RATE_OFFSET);
            Divisor = (int)M.R32(_handle + DIVISOR_OFFSET);
            if (Width is <= 0 or > MAX_DIMENSION || Height is <= 0 or > MAX_DIMENSION ||
                !int.IsEvenInteger(Width) || !int.IsEvenInteger(Height) ||
                FrameCount <= 0 || Rate <= 0 || Divisor <= 0)
                throw new InvalidDataException("Invalid Bink title movie header.");

            _buffers = M.R32(_handle + BUFFERS);
            _CheckRange(_buffers, FRAMES + BUFFER_COUNT * FRAME_BYTES);
            if (M.R32(_buffers) != BUFFER_COUNT)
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
        int luma = Width * Height, chroma = luma / (CHROMA_SCALE * CHROMA_SCALE);
        if (destination.Length != luma + CHROMA_PLANES * chroma)
            throw new ArgumentException("Invalid IYUV frame size.", nameof(destination));

        if (Guest.Call(_cpu, _doFrame, _handle) != 0)
            throw new InvalidDataException("Bink could not decode a title frame.");

        var index = M.R32(_buffers + CURRENT);
        if (index >= BUFFER_COUNT) throw new InvalidDataException("Invalid Bink frame index.");

        var frame = _buffers + FRAMES + index * FRAME_BYTES;
        _CopyPlane(frame, Width, destination[..luma]);
        _CopyPlane(frame + CB_OFFSET, Width / CHROMA_SCALE, destination.Slice(luma, chroma));
        _CopyPlane(frame + CR_OFFSET, Width / CHROMA_SCALE, destination[(luma + chroma)..]);
        Guest.Call(_cpu, _nextFrame, _handle);
    }

    private static void _CopyPlane(uint plane, int width, Span<byte> pixels)
    {
        var address = M.R32(plane + PLANE_ADDRESS);
        if (M.R32(plane + PLANE_PITCH) != width)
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
