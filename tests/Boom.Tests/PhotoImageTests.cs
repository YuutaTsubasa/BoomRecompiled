using Boom.Launcher;
using SDL;
using static SDL.SDL3;
using static Boom.Tests.Check;

namespace Boom.Tests;

internal static class PhotoImageTests
{
    private const int SIDE = 2, PIXEL = 1, NONE = 0, WIDE = 9, STRIP = 3;
    private const uint RED = 0xFFFF0000, GREEN = 0xFF00FF00, BLUE = 0xFF0000FF, WHITE = 0xFFFFFFFF;
    private const uint AVERAGE = 0xFF808080, OPAQUE = 0xFF000000, MONO_RED = 0xFF363636;
    private const float ZOOM = 2, EDGE = 1;
    private const string APP = "BoomRecompiled", DIRECTORY = "Screenshots", PNG = ".png";
    private static readonly PhotoEdits ORIGINAL = new(PhotoEdits.MIN_ZOOM);

    internal static void Run()
    {
        uint[] source = [RED, GREEN, BLUE, WHITE];
        var actual = PhotoImage.Render(source, SIDE, SIDE, ORIGINAL, SIDE, SIDE);
        Equal(true, actual.SequenceEqual(source));
        Equal(AVERAGE, PhotoImage.Render(source, SIDE, SIDE, ORIGINAL, PIXEL, PIXEL)[0]);
        _Framing(source);
        _Color();
        Throws<ArgumentOutOfRangeException>(() => PhotoImage.Render(source, PIXEL, SIDE, ORIGINAL, SIDE, SIDE));
        Throws<ArgumentOutOfRangeException>(() => PhotoImage.Render(source, SIDE, SIDE, ORIGINAL, NONE, SIDE));
        Throws<ArgumentOutOfRangeException>(() => PhotoImage.Save(source, SIDE, PIXEL));
        Throws<IOException>(() => PhotoImage.Save(source, SIDE, SIDE, string.Empty));
        if (!OperatingSystem.IsWindows()) return;

        _RoundTrip(actual);
    }

    private static void _Framing(uint[] source)
    {
        uint Pan(float x, float y) => PhotoImage.Render(source, SIDE, SIDE, new(ZOOM, x, y), PIXEL, PIXEL)[0];
        Equal(RED, Pan(-EDGE, -EDGE));
        Equal(GREEN, Pan(EDGE, -EDGE));
        Equal(BLUE, Pan(-EDGE, EDGE));
        Equal(WHITE, Pan(EDGE, EDGE));

        var frame = Enumerable.Repeat(WHITE, WIDE * SIDE).ToArray();
        var tilt = new PhotoEdits(Roll: PhotoEdits.MAX_ROLL);
        Equal(true, PhotoImage.Render(frame, WIDE, SIDE, tilt, WIDE, SIDE).All(pixel => pixel == WHITE));
        var turned = PhotoImage.Render(source, SIDE, SIDE, tilt, SIDE, SIDE);
        Equal(true, (byte)turned[0] > 0);
        Equal(true, (byte)turned[^1] < byte.MaxValue);
        Equal(GREEN, PhotoImage.Render([RED, GREEN, BLUE], STRIP, PIXEL, ORIGINAL, PIXEL, PIXEL)[0]);
    }

    private static void _Color()
    {
        uint Grade(uint pixel, PhotoEdits edits) => PhotoImage.Render([pixel], PIXEL, PIXEL, edits, PIXEL, PIXEL)[0];
        Equal(OPAQUE, Grade(NONE, ORIGINAL));
        Equal(MONO_RED, Grade(RED, new(Filter: PhotoEdits.MONO)));
        Equal(true, Grade(AVERAGE, new(Filter: PhotoEdits.WARM)) > AVERAGE);
        Equal(true, Grade(AVERAGE, new(Filter: PhotoEdits.COOL)) < AVERAGE);
        Equal(true, Grade(AVERAGE, new(Exposure: PhotoEdits.MAX_EXPOSURE)) > AVERAGE);
        Equal(true, Grade(AVERAGE, new(Exposure: -PhotoEdits.MAX_EXPOSURE)) < AVERAGE);
        Equal(WHITE, Grade(WHITE, new(Exposure: PhotoEdits.MAX_EXPOSURE)));
    }

    private static unsafe void _RoundTrip(uint[] source)
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            var path = PhotoImage.Save(source, SIDE, SIDE, root.FullName);
            Equal(Path.Combine(root.FullName, APP, DIRECTORY), Path.GetDirectoryName(path));
            Equal(PNG, Path.GetExtension(path));
            var image = SDL_LoadPNG(path);
            Equal(true, image != null, SDL_GetError());
            try
            {
                Equal(SIDE, image->w);
                Equal(SIDE, image->h);
                var rgb = SDL_ConvertSurface(image, SDL_PixelFormat.SDL_PIXELFORMAT_ARGB8888);
                Equal(true, rgb != null, SDL_GetError());
                try { Equal(true, source.AsSpan().SequenceEqual(new ReadOnlySpan<uint>((void*)rgb->pixels, source.Length))); }
                finally { SDL_DestroySurface(rgb); }
            }
            finally { SDL_DestroySurface(image); }
        }
        finally { root.Delete(true); }
    }
}
