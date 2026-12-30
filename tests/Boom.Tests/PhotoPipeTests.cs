using Boom.Launcher;
using static Boom.Tests.Check;

namespace Boom.Tests;

internal static class PhotoPipeTests
{
    private const string PREFIX = "Boom-Photo-", FORMAT = "N";
    private const int TIMEOUT_MS = 5000;
    private const int WIDTH = 315, HEIGHT = 209, MAX_WIDTH = 8192, MAX_HEIGHT = 4320, MAX_ROWS = 2048;
    private const int NONE = 0, SINGLE = 1, FIRST = 0;
    private const uint MAIN_MARKER = 0xFF19724A, PAD_MARKER = 0xFF940A63;

    internal static void Run()
    {
        Equal(true, PhotoFrame.Valid(MAX_WIDTH, MAX_ROWS));
        Equal(false, PhotoFrame.Valid(MAX_WIDTH, MAX_ROWS + SINGLE));
        Equal(false, PhotoFrame.Valid(MAX_WIDTH + SINGLE, SINGLE));
        Equal(false, PhotoFrame.Valid(SINGLE, MAX_HEIGHT + SINGLE));
        Equal(false, PhotoFrame.Valid(NONE, NONE));
        Equal(false, PhotoFrame.Valid(int.MaxValue, int.MaxValue));
        Throws<ArgumentException>(() => new PhotoFrame(NONE, NONE, [], null));
        Throws<ArgumentException>(() => new PhotoFrame(WIDTH, HEIGHT, [], null));
        Throws<ArgumentException>(() => new PhotoFrame(SINGLE, SINGLE, [MAIN_MARKER], []));

        var name = PREFIX + Guid.NewGuid().ToString(FORMAT);
        using var received = new AutoResetEvent(false);
        using var launcher = MenuPipe.Listen(name, notice =>
        {
            if (notice == MenuPipe.Notice.Single) received.Set();
        });
        using var moved = new AutoResetEvent(false);
        using var game = MenuPipe.Connect(name, notice =>
        {
            if (notice == MenuPipe.Camera(CameraMove.Fly)) moved.Set();
        });

        MenuPreview RoundTrip(MenuPreview outgoing)
        {
            outgoing.Main[FIRST] = MAIN_MARKER;
            outgoing.Pad[^SINGLE] = PAD_MARKER;
            Equal(true, game.Send(MenuPipe.Notice.Single, outgoing));
            Equal(true, received.WaitOne(TIMEOUT_MS));
            var incoming = launcher.TakePreview()!;
            Equal(null, launcher.TakePreview());
            Equal(outgoing.Format, incoming.Format);
            Equal(outgoing.OpenPhoto, incoming.OpenPhoto);
            Equal(outgoing.CanMove, incoming.CanMove);
            Equal(MAIN_MARKER, incoming.Main[FIRST]);
            Equal(PAD_MARKER, incoming.Pad[^SINGLE]);
            return incoming;
        }

        var pixels = Enumerable.Range(FIRST, WIDTH * HEIGHT).Select(i => MAIN_MARKER + (uint)i).ToArray();
        var clean = pixels.Reverse().ToArray();
        var preview = new MenuPreview(MenuPreview.TV) { Photo = new(WIDTH, HEIGHT, pixels, clean, MAX_WIDTH), OpenPhoto = true, CanMove = true };
        var both = RoundTrip(preview).Photo!;
        var flight = new CameraDelta(SINGLE, -SINGLE, SINGLE, -SINGLE, NONE, SINGLE);
        Equal(true, launcher.Send(MenuPipe.Camera(CameraMove.Fly), flight: flight));
        Equal(true, moved.WaitOne(TIMEOUT_MS));
        Equal(flight, game.Flight);

        Equal(WIDTH, both.Width);
        Equal(MAX_WIDTH, both.ViewWidth);
        Equal(HEIGHT, both.Height);
        Equal(true, pixels.SequenceEqual(both.Pixels));
        Equal(true, clean.SequenceEqual(both.Clean!));

        preview.OpenPhoto = false;
        Equal(true, clean.SequenceEqual(RoundTrip(preview).Photo!.Clean!));
        var basic = RoundTrip(new(MenuPreview.TV) { Photo = new(WIDTH, HEIGHT, pixels, null), OpenPhoto = true }).Photo!;
        Equal(true, pixels.SequenceEqual(basic.Pixels));
        Equal(null, basic.Clean);
        Equal(false, game.Send(MenuPipe.Notice.Single, new(MenuPreview.HANDHELD) { Photo = basic }));
        Equal(null, RoundTrip(new(MenuPreview.HANDHELD)).Photo);
        Equal(null, RoundTrip(new(MenuPreview.TV)).Photo);
    }
}
