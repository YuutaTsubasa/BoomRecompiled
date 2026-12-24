using static BitHelper;
using Boom.Graphics;

namespace Boom.Ctr.Gpu;

public static unsafe partial class Pica
{
    private readonly record struct Position(long FrameNumber, long DrawNumber, Surfaces.Surface Target, Surfaces.Surface? Depth);

    private sealed class DepthPass(PicaDepth state, uint[] seed)
    {
        public readonly PicaDepth State = state;
        public readonly uint[] Initial = seed, Output = new uint[seed.Length];
        public bool Changed => !Initial.AsSpan().SequenceEqual(Output);
    }

    private sealed class PendingDraw(Position position, PicaRaster state, byte[] seed, byte[] pixels, int changes, byte[] data, DepthPass? depth)
    {
        private readonly string _vertex = VS_SOURCES[_lastVsKey], _fragment = PicaFragment.Generate(REGS);
        public readonly PicaRaster State = state;
        public readonly DepthPass? Depth = depth;
        public readonly byte[] Initial = seed, Output = pixels;
        public readonly int Changes = changes;
        public readonly bool Lit = PicaLighting.Enabled(REGS);

        public bool Precedes(Position next)
        {
            if (next.Target != position.Target || next.Depth != position.Depth || next.DrawNumber != position.DrawNumber + 1) return false;

            if (MODE != TRANSITION_MODE) return next.FrameNumber == position.FrameNumber;

            if (next.Depth == null || Depth == null) return false;

            var color = _Pixels(next.Target.Tex, next.Target.Width, next.Target.Height);
            var depth = new uint[next.Depth.Width * next.Depth.Height];
            _ReadDepth(next.Depth.Tex, depth);
            return new ReplayTarget(Output, Depth.Output).Matches(color, depth);
        }

        public void SavePair(PendingDraw next)
        {
            Save(REPLAY_DIRECTORY);
            next.Save(Path.Combine(REPLAY_DIRECTORY, PicaRaster.SECOND));
            State.SavePair(REPLAY_DIRECTORY, next.State, Initial);
            if (Depth == null || next.Depth == null) return;

            Depth.State.SavePair(REPLAY_DIRECTORY, next.Depth.State, Depth.Initial, Depth.Output, next.Depth.Output);
        }

        public void Save(string directory)
        {
            Directory.CreateDirectory(directory);
            File.WriteAllText(Path.Combine(directory, REPLAY_VERTEX), _vertex);
            File.WriteAllText(Path.Combine(directory, REPLAY_FRAGMENT), _fragment);
            File.WriteAllBytes(Path.Combine(directory, DRAW_FILE), data);
        }
    }

    private const string PAIR_MODE = "pair", DEPTH_PAIR_MODE = "depth", DRAW_FILE = "draw.bin";
    private const string SEQUENCE_MODE = "sequence", SEQUENCE_LOG = "[replay] sequence of {0} draws";
    private const string PAIR_LOG = "[replay] pair {0}x{1}, changed {2} and {3} pixels";
    private const int MIN_CHANGE = 16, NO_CHANGE = 0;
    private const uint NO_CHANNELS = 0;
    private static RasterBox _viewport, _scissor;
    private static readonly List<PendingDraw> PENDING = [];
    private static long _replayDrawNumber;

    static partial void _ReplayBeginDraw() => _replayDrawNumber++;
    static partial void _ReplayViewport(int x, int y, int width, int height) => _viewport = new(x, y, width, height);
    static partial void _ReplayScissor(int x, int y, int width, int height) => _scissor = new(x, y, width, height);

    private static PicaRaster _Raster(int width, int height)
    {
        var clip = Mask(REGS[SCISSOR_MODE], PAIR_MASK) == INCLUSIVE_CLIP ? _scissor : new RasterBox(ORIGIN, ORIGIN, width, height);
        var channels = REGS[COLOR_WRITE] == 0 ? NO_CHANNELS : Extract(REGS[DEPTH_TEST], BYTE_BITS, NIBBLE);
        return new(_viewport, clip, channels, HasAny(REGS[COLOR_OPERATION], BLEND_ENABLE), REGS[BLEND], REGS[BLEND_COLOR]);
    }

    private static DepthPass _DepthPass(Surfaces.Surface surface, DepthPass? previous)
    {
        var test = REGS[DEPTH_TEST];
        var stencil = surface.Format == STENCIL_FORMAT ? REGS[STENCIL_TEST] : CLEAR;
        if (REGS[DEPTH_WRITE] == 0)
        {
            test = Without(test, Flag(DEPTH_WRITE_SHIFT));
            stencil = Without(stencil, ShiftLeft((uint)BYTE_MASK, BYTE_BITS));
        }

        var cull = NO_CULL ? NO_CULL_MODE : Mask(REGS[FACE_CONFIG], PAIR_MASK);
        var state = new PicaDepth(test, stencil, REGS[STENCIL_OPERATION], cull);
        if (previous != null) return new(state, previous.Output);

        var seed = new uint[surface.Width * surface.Height];
        _ReadDepth(surface.Tex, seed);
        return new(state, seed);
    }

    private static bool _NativeDepth(Surfaces.Surface? surface, int width, int height) =>
        surface is { Scale: NATIVE_SCALE } && surface.Width == width && surface.Height == height;

    private static bool _WritableDepth(Surfaces.Surface surface)
    {
        if (REGS[DEPTH_WRITE] == 0) return false;

        var depth = REGS[DEPTH_TEST];
        var stencil = REGS[STENCIL_TEST];
        return HasAny(depth, FLAG) && HasAny(depth, Flag(DEPTH_WRITE_SHIFT)) ||
            surface.Format == STENCIL_FORMAT && HasAny(stencil, FLAG) && Extract(stencil, BYTE_BITS, BYTE_MASK) != 0;
    }

    private static bool _CompleteRun() => MODE switch
    {
        TRANSITION_MODE => PENDING.Any(item => !item.Lit && item.Changes >= MIN_CHANGE),
        LIGHT_SEQUENCE => PENDING.Count >= PicaStep.MIN_LIT,
        _ => PENDING.Count >= PicaStep.MIN_COUNT
    };

    private static void _EndRun()
    {
        if (_CompleteRun())
        {
            _attemptsLeft = DONE;
            var steps = PENDING.Select((item, index) =>
            {
                item.Save(Path.Combine(REPLAY_DIRECTORY, PicaStep.Folder(index)));
                var depth = item.Depth!;
                return new PicaStep(item.State, depth.State, depth.Output);
            }).ToArray();
            var first = PENDING.First();
            PicaStep.Save(REPLAY_DIRECTORY, first.Initial, first.Depth!.Initial, steps, LIGHT_RUN);
            Runtime.Log(string.Format(SEQUENCE_LOG, steps.Length));
        }

        PENDING.Clear();
    }

    private static (Position, PicaRaster)? _Candidate(int count, int width, int height)
    {
        if (!_CanReplay(count, width, height) || Surfaces.Current is not { Scale: NATIVE_SCALE } surface) return null;

        var attachment = MODE == PAIR_MODE ? null : Surfaces.CurrentDepth;
        if (MODE != PAIR_MODE && !_NativeDepth(attachment, width, height)) return null;

        var state = _Raster(width, height);
        if (state.WriteMask == NO_CHANNELS || state.Viewport.Width <= 0 || state.Viewport.Height <= 0) return null;

        return (new Position(Frame, _replayDrawNumber, surface, attachment), state);
    }

    private static long _nextLightFrame;

    private static bool _CanStart(Position position)
    {
        const int sampleInterval = 8;
        if (position.Depth != null && !_WritableDepth(position.Depth)) return false;

        if (!LIGHT_RUN) return true;

        if (position.FrameNumber < _nextLightFrame || !PicaLighting.Enabled(REGS)) return false;

        _nextLightFrame = position.FrameNumber + sampleInterval;
        return true;
    }

    static partial void _ReplayPair(int[]? indices, int min, int count, uint topology, uint target, int width, int height)
    {
        if (_attemptsLeft == DONE || !LIGHT_RUN && MODE is not (PAIR_MODE or DEPTH_PAIR_MODE or SEQUENCE_MODE or SAMPLER_MODE)) return;

        if (_Candidate(count, width, height) is not { } candidate) { _EndRun(); return; }

        var (position, state) = candidate;
        if (PENDING.LastOrDefault()?.Precedes(position) == false) _EndRun();
        if (_attemptsLeft == DONE) return;

        var previous = PENDING.LastOrDefault();
        if (previous == null && !_CanStart(position)) return;

        var attachment = position.Depth;
        _attemptsLeft--;
        var seed = previous?.Output ?? _Pixels(position.Target.Tex, width, height);
        var depth = attachment == null ? null : _DepthPass(attachment, previous?.Depth);
        var pixels = _Reference(indices, min, count, topology, target, width, height, seed, depth);
        if (previous == null && depth is { Changed: false }) return;

        var changes = Enumerable.Range(FIRST, width * height).Count(i => BitConverter.ToUInt32(seed, i * RGBA_BYTES) != BitConverter.ToUInt32(pixels, i * RGBA_BYTES));
        if (changes < _MinimumChanges(previous)) { _EndRun(); return; }

        var (_, w, h) = REPLAY_TEXTURES[UNIT_A];
        var draw = new PicaReplay(width, height, w, h, topology, count, _Filters());
        using var stream = new MemoryStream();
        _WriteDraw(stream, draw, indices, min, pixels);
        _AppendDraw(new(position, state, seed, pixels, changes, stream.ToArray(), depth), previous, width, height);
    }

    private static int _MinimumChanges(PendingDraw? previous)
    {
        if (previous == null && LIGHT_RUN) return MIN_COVERAGE;

        return MODE == TRANSITION_MODE ? NO_CHANGE : MIN_CHANGE;
    }

    private static void _AppendDraw(PendingDraw current, PendingDraw? previous, int width, int height)
    {
        if (LIGHT_RUN || MODE is SEQUENCE_MODE or SAMPLER_MODE || previous == null)
        {
            PENDING.Add(current);
            if (PENDING.Count == PicaStep.MAX_COUNT || _attemptsLeft == DONE) _EndRun();
            return;
        }

        _attemptsLeft = DONE;
        previous.SavePair(current);
        PENDING.Clear();
        Runtime.Log(string.Format(PAIR_LOG, width, height, previous.Changes, current.Changes));
    }
}
