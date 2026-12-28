using System.Runtime.InteropServices;
using SDL;
using static SDL.SDL_Keymod;

namespace Boom;

internal static class GameScreenshot
{
    private const int IDLE = 0, PENDING = 1, WRITING = 2;
    private const int RESERVED = 0, HEADER_BYTES = 54, INFO_BYTES = 40, PLANE_COUNT = 1, PIXEL_BITS = 32;
    private const int UNCOMPRESSED = 0, PPM = 2835, PALETTE_SIZE = 0, IMPORTANT_COLORS = 0;
    private const ushort BMP_MARKER = 0x4D42;
    private const string APP = "BoomRecompiled", DIRECTORY = "Screenshots";
    private const string NAME = "{0:yyyy-MM-dd_HH-mm-ss-fff}_{1:X8}", LCD = "_3DS.bmp", TV = "_TV.bmp", PAD = "_GamePad.bmp";
    private const string SAVED = "[display] screenshot ", FAILED = "[display] screenshot failed: ";
    private const string NO_FRAME = "No frame available.", NO_FOLDER = "No local data folder.";
    private static int _state;

    internal static void Request(SDL_KeyboardEvent key, ControlId binding)
    {
        if (key.scancode != SDL_Scancode.SDL_SCANCODE_F12 || key.repeat || binding != ControlId.None ||
            BitHelper.HasAny((int)key.mod, (int)SDL_KMOD_ALT) || BitHelper.HasAny((int)key.mod, (int)SDL_KMOD_CTRL) ||
            BitHelper.HasAny((int)key.mod, (int)SDL_KMOD_GUI) || BitHelper.HasAny((int)key.mod, (int)SDL_KMOD_SHIFT)) return;

        Interlocked.CompareExchange(ref _state, PENDING, IDLE);
    }

    internal static bool Take() => Volatile.Read(ref _state) == PENDING &&
        Interlocked.CompareExchange(ref _state, WRITING, PENDING) == PENDING;

    internal static Task Save(bool television, (uint[] Pixels, int W, int H)? main,
        (uint[] Pixels, int W, int H)? pad, Action<string> log, string? root = null) => Task.Run(() =>
    {
        try
        {
            root ??= Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            if (string.IsNullOrEmpty(root)) throw new IOException(NO_FOLDER);

            if (main is not { } screen) throw new IOException(NO_FRAME);

            var directory = Directory.CreateDirectory(Path.Combine(root, APP, DIRECTORY));
            var name = Path.Combine(directory.FullName, string.Format(NAME, DateTime.Now, Random.Shared.Next()));
            void SaveScreen(string suffix, (uint[] Pixels, int W, int H) image)
            {
                WriteBmp(name + suffix, image.Pixels, image.W, image.H, true, FileMode.CreateNew);
                log(SAVED + name + suffix);
            }

            SaveScreen(television ? TV : LCD, screen);
            if (pad is { } gamePad) SaveScreen(PAD, gamePad);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            log(FAILED + ex.Message);
        }
        finally
        {
            Volatile.Write(ref _state, IDLE);
        }
    });

    internal static void WriteBmp(string path, uint[] pixels, int width, int height, bool topDown, FileMode mode = FileMode.Create)
    {
        using var file = new FileStream(path, mode, FileAccess.Write);
        using var w = new BinaryWriter(file);
        var bytes = MemoryMarshal.AsBytes(pixels.AsSpan());
        w.Write(BMP_MARKER); w.Write(HEADER_BYTES + bytes.Length); w.Write(RESERVED); w.Write(HEADER_BYTES);
        w.Write(INFO_BYTES); w.Write(width); w.Write(topDown ? -height : height); w.Write((ushort)PLANE_COUNT);
        w.Write((ushort)PIXEL_BITS); w.Write(UNCOMPRESSED); w.Write(bytes.Length);
        w.Write(PPM); w.Write(PPM); w.Write(PALETTE_SIZE); w.Write(IMPORTANT_COLORS);
        w.Write(bytes);
    }
}
