using static BitHelper;
using Boom.Graphics;

namespace Boom.Ctr.Gpu;

public static unsafe partial class Pica
{
    private readonly record struct Position(long FrameNumber, long DrawNumber, Surfaces.Surface Target);

    private sealed class PendingDraw(Position position, PicaRaster state, byte[] seed, byte[] pixels, int changes, byte[] data)
    {
        private readonly string _vertex = VS_SOURCES[_lastVsKey], _fragment = PicaFragment.Generate(REGS);
        public readonly PicaRaster State = state;
        public readonly byte[] Initial = seed, Output = pixels;
        public readonly int Changes = changes;

        public bool Precedes(Position next) => next.Target == position.Target && next.FrameNumber == position.FrameNumber &&
            next.DrawNumber == position.DrawNumber + 1;

        public void Save(string directory)
        {
            Directory.CreateDirectory(directory);
            File.WriteAllText(Path.Combine(directory, REPLAY_VERTEX), _vertex);
            File.WriteAllText(Path.Combine(directory, REPLAY_FRAGMENT), _fragment);
            File.WriteAllBytes(Path.Combine(directory, DRAW_FILE), data);
        }
    }

    private const string PAIR_MODE = "pair", DRAW_FILE = "draw.bin";
    private const string PAIR_LOG = "[replay] pair {0}x{1}, changed {2} and {3} pixels";
    private const int MIN_CHANGE = 16;
    private const uint NO_CHANNELS = 0;
    private static RasterBox _viewport, _scissor;
    private static PendingDraw? _previous;

    static partial void _ReplayViewport(int x, int y, int width, int height) => _viewport = new(x, y, width, height);
    static partial void _ReplayScissor(int x, int y, int width, int height) => _scissor = new(x, y, width, height);

    private static PicaRaster _Raster(int width, int height)
    {
        var clip = Mask(REGS[SCISSOR_MODE], PAIR_MASK) == INCLUSIVE_CLIP ? _scissor : new RasterBox(ORIGIN, ORIGIN, width, height);
        var channels = REGS[COLOR_WRITE] == 0 ? NO_CHANNELS : Extract(REGS[DEPTH_TEST], BYTE_BITS, NIBBLE);
        return new(_viewport, clip, channels, HasAny(REGS[COLOR_OPERATION], BLEND_ENABLE), REGS[BLEND], REGS[BLEND_COLOR]);
    }

    static partial void _ReplayPair(int[]? indices, int min, int count, uint topology, uint target, int width, int height)
    {
        if (MODE != PAIR_MODE || !_CanReplay(count, width, height) || Surfaces.Current is not { Scale: NATIVE_SCALE } surface) return;

        var state = _Raster(width, height);
        if (state.WriteMask == NO_CHANNELS || state.Viewport.Width <= 0 || state.Viewport.Height <= 0) return;

        var position = new Position(Frame, Draws, surface);
        _attemptsLeft--;
        var previous = _previous;
        _previous = null;
        if (previous != null && !previous.Precedes(position)) previous = null;

        var seed = previous?.Output ?? _Pixels(surface.Tex, width, height);
        var pixels = _Reference(indices, min, count, topology, target, width, height, seed);
        var changes = Enumerable.Range(FIRST, width * height).Count(i => BitConverter.ToUInt32(seed, i * RGBA_BYTES) != BitConverter.ToUInt32(pixels, i * RGBA_BYTES));
        if (changes < MIN_CHANGE) return;

        var (texture, w, h) = _replayTexture;
        var draw = new PicaReplay(width, height, w, h, topology, count, _Filters());
        using var stream = new MemoryStream();
        draw.Write(stream, _vertexData, indices, min, VS_DATA, FS_DATA, _Pixels(texture, w, h), pixels);
        var current = new PendingDraw(position, state, seed, pixels, changes, stream.ToArray());
        if (previous == null) { _previous = current; return; }

        _attemptsLeft = DONE;
        previous.Save(REPLAY_DIRECTORY);
        current.Save(Path.Combine(REPLAY_DIRECTORY, PicaRaster.SECOND));
        previous.State.SavePair(REPLAY_DIRECTORY, current.State, previous.Initial);
        Runtime.Log(string.Format(PAIR_LOG, width, height, previous.Changes, changes));
    }
}
