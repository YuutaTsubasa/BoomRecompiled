using System.Buffers.Binary;
using SDL;
using static SDL.SDL3;

namespace Boom.Titles.Assets;

internal static unsafe class DdsAtlas
{
    [Flags] private enum HeaderFlags : uint { Pitch = 8 }
    private const int HEADER = 128, STRUCTURE = 124, FORMAT_SIZE = 32, PIXEL_BYTES = 4;
    private const int SIZE = 4, FLAGS = 8, HEIGHT = 12, WIDTH = 16, PITCH = 20, PIXEL_FORMAT = 76;
    private const int FORMAT_FLAGS = 80, FOUR_CC = 84, BITS = 88, RED = 92, GREEN = 96, BLUE = 100, ALPHA = 104;
    private const uint RGB_ALPHA = 0x41, RGB_BITS = 32, RED_MASK = 0x00ff0000, GREEN_MASK = 0x0000ff00;
    private const uint BLUE_MASK = 0x000000ff, ALPHA_MASK = 0xff000000;
    private static readonly byte[] MAGIC = "DDS "u8.ToArray();

    public static bool IsBgra(ReadOnlySpan<byte> data) => data.Length >= HEADER && data.StartsWith(MAGIC)
        && _Word(data, SIZE) == STRUCTURE && _Word(data, PIXEL_FORMAT) == FORMAT_SIZE
        && _Word(data, FORMAT_FLAGS) == RGB_ALPHA && _Word(data, FOUR_CC) == uint.MinValue && _Word(data, BITS) == RGB_BITS
        && _Word(data, RED) == RED_MASK && _Word(data, GREEN) == GREEN_MASK && _Word(data, BLUE) == BLUE_MASK && _Word(data, ALPHA) == ALPHA_MASK;

    public static SurfaceMap Decode(ReadOnlySpan<byte> data)
    {
        if (!IsBgra(data))
            throw new InvalidDataException("Expected a 32-bit BGRA DDS atlas.");

        var width = _Word(data, WIDTH);
        var height = _Word(data, HEIGHT);
        var row = (long)width * PIXEL_BYTES;
        var stride = ((HeaderFlags)_Word(data, FLAGS)).HasFlag(HeaderFlags.Pitch) ? _Word(data, PITCH) : row;
        if (width == uint.MinValue || height == uint.MinValue || stride < row || stride > data.Length - HEADER
            || height > (data.Length - HEADER) / stride)
            throw new InvalidDataException("Invalid DDS dimensions or row pitch.");

        var pixels = new byte[(int)(row * height)];
        var bgra = BitConverter.IsLittleEndian ? SDL_PixelFormat.SDL_PIXELFORMAT_ARGB8888 : SDL_PixelFormat.SDL_PIXELFORMAT_BGRA8888;
        var rgba = BitConverter.IsLittleEndian ? SDL_PixelFormat.SDL_PIXELFORMAT_ABGR8888 : SDL_PixelFormat.SDL_PIXELFORMAT_RGBA8888;
        fixed (byte* source = data[HEADER..])
        fixed (byte* destination = pixels)
        {
            if (!SDL_ConvertPixels((int)width, (int)height, bgra, (nint)source, (int)stride, rgba, (nint)destination, (int)row))
                throw new IOException(SDL_GetError());
        }

        return new((int)width, (int)height, pixels);
    }

    private static uint _Word(ReadOnlySpan<byte> data, int offset) => BinaryPrimitives.ReadUInt32LittleEndian(data[offset..]);
}
