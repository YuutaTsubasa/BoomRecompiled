using Boom.Launcher;
using Boom.Wiiu;
using System.Diagnostics;
using static Boom.Tests.Check;

namespace Boom.Tests;

internal static class VideoTests
{
    internal static void Preferences()
    {
        const string prefix = "Boom-Video-", interpolation = "--interpolate", unsupported = "240";
        var work = Directory.CreateTempSubdirectory(prefix);
        try
        {
            var library = new Library(work.FullName);
            var game = Game.All.First();
            VideoOptions original = default;
            Equal(original, library.Video(game));
            var wide = new VideoOptions(true, VideoOptions.STANDARD);
            library.SaveVideo(game, wide);
            var reopened = new Library(work.FullName);
            Equal(wide, reopened.Video(game));
            Equal(original, reopened.Video(Game.All.Last()));
            const int next = 1, back = -1;
            Equal(VideoOptions.HIGH, original.ChangeRate(back).Rate);
            Equal(original, original.ChangeRate(next).ChangeRate(next).ChangeRate(next));
            Equal(original, VideoOptions.Parse([interpolation, unsupported]));
            Equal(original, VideoOptions.Parse([interpolation]));
            library.SaveVideo(game, original);
            Equal(original, reopened.Video(game));
        }
        finally { work.Delete(true); }
    }

    internal static void Geometry()
    {
        const int width = 1680, height = 720, margin = 200, standard = 1280;
        const float start = 0, unit = 1;
        Equal(new WideView(margin, start, unit, standard, height), WideView.Fit(width, height, false));
        Equal(new WideView(start, start, unit, width, height), WideView.Fit(width, height, true));
    }

    internal static void LyricShadowProjection()
    {
        const int standard = 1280, wide = 1920, square = 720, doubled = 2560;
        const int left = 0, center = 640, width = 800, height = 830;
        const int cropStart = 293, cropEnd = 987, scaledStart = 586, scaledEnd = 1974;
        const float unit = 1, midpoint = 0, inset = .4375f;
        var narrow = WideView.Fit(width, height, true).Width;
        Equal(unit, TvLayout.CameraScale(narrow));
        Equal((cropStart, cropEnd), TvLayout.SourceRange(narrow, standard));
        Equal((scaledStart, scaledEnd), TvLayout.SourceRange(narrow, doubled));
        Equal((left, standard), TvLayout.SourceRange(standard, standard));
        Equal((left, doubled), TvLayout.SourceRange(wide, doubled));
        Equal((float)standard / wide, TvLayout.CameraScale(wide));
        Equal(inset, TvLayout.HudOffset(left, left, square));
        Equal(midpoint, TvLayout.HudOffset(center, left, square));
        Equal(-inset, TvLayout.HudOffset(standard, left, square));
        Equal((float)(standard - wide) / wide, TvLayout.HudOffset(left, left, wide));
    }

    internal static void QualityPreferences()
    {
        const string prefix = "Boom-Resolution-", doubled = "2", unsupported = "3";
        var work = Directory.CreateTempSubdirectory(prefix);
        try
        {
            var library = new Library(work.FullName);
            var game = Game.All.First(g => g.WiiU);
            var handheld = Game.All.First(g => !g.WiiU);
            var original = new VideoOptions(true, VideoOptions.STANDARD);
            Equal(default(VideoOptions), library.Video(game));
            var tv = original with { DoubleTv = true };
            var shadows = original with { DoubleShadows = true };
            var both = tv with { DoubleShadows = true };
            Array.ForEach(new[] { tv, shadows, both, original }, value =>
            {
                library.SaveVideo(game, value);
                var restored = new Library(work.FullName).Video(game);
                Equal(value, restored);
                var args = new List<string>();
                restored.Append(args);
                Equal(value.DoubleTv, args.Contains(VideoOptions.TV_OPTION));
                Equal(value.DoubleShadows, args.Contains(VideoOptions.SHADOW_OPTION));
            });
            library.SaveVideo(handheld, both);
            Equal(original, library.Video(handheld));
            Equal(default(VideoOptions), VideoOptions.Parse([VideoOptions.TV_OPTION, unsupported, VideoOptions.SHADOW_OPTION]));
            var simple = new VideoOptions(false, VideoOptions.NATIVE, DoubleShadows: true);
            Equal(simple, VideoOptions.Parse([VideoOptions.SHADOW_OPTION, doubled]));
            var options = new List<string>();
            simple.Append(options);
            Equal(simple, VideoOptions.Parse(options.ToArray()));
        }
        finally { work.Delete(true); }
    }

    internal static void Subtitles()
    {
        const uint caption = 1, tutorial = 2, glyph = 8, panel = 20, slices = 52;
        const uint width = 128, height = 64, bc3 = 0x33, rgba = 0x1A;
        const uint tutorialWidth = 1024, tutorialHeight = 512;
        var batch = new Wiiu.Gpu.SubtitleBatch();
        Equal(false, batch.Continue(caption, glyph));
        Equal(true, Wiiu.Gpu.SubtitleBatch.Panel(panel, slices));
        Equal(false, Wiiu.Gpu.SubtitleBatch.Panel(glyph, slices));
        Equal(true, batch.Begin(caption, width, height, bc3));
        Equal(true, batch.Continue(caption, glyph));
        Equal(true, batch.Continue(caption, glyph));
        Equal(false, batch.Continue(tutorial, glyph));
        Equal(false, batch.Continue(caption, glyph));

        Equal(true, batch.Begin(caption, width, height, bc3));
        Equal(false, batch.Begin(tutorial, tutorialWidth, tutorialHeight, rgba));
        Equal(false, batch.Continue(tutorial, glyph));
        Equal(false, batch.Begin(caption, width, height, rgba));
        Equal(true, batch.Begin(caption, width, height, bc3));
        Equal(false, batch.Continue(caption, panel));
        Equal(false, batch.Continue(caption, glyph));
    }

    internal static void IndexBounds()
    {
        const int firstIndex = 0, batches = 17, tail = 3, seed = 71, shortCount = 2, scalarOnly = 0;
        const ushort marker = 523, vertexOrigin = 0;
        var lanes = System.Numerics.Vector<ushort>.Count;
        var count = lanes * batches + tail;
        var random = new Random(seed);
        var values = Enumerable.Range(firstIndex, count).Select(_ => (ushort)random.Next(ushort.MaxValue)).ToArray();
        values[firstIndex] = marker;
        values[lanes] = marker;
        values[lanes - 1] = ushort.MaxValue;
        values[count - 1] = vertexOrigin;
        Verify(values, marker);
        Verify(values, ushort.MaxValue);
        Verify(values[..shortCount], marker);
        Verify([], marker);
        Verify(Enumerable.Repeat(marker, count).ToArray(), marker);
        Verify(Enumerable.Repeat(vertexOrigin, lanes).ToArray(), marker);
        Verify(Enumerable.Repeat(ushort.MaxValue, lanes).ToArray(), marker);

        static void Verify(ushort[] values, ushort marker)
        {
            Array.ForEach(new[] { false, true }, swap =>
            {
                var input = swap ? values.Select(System.Buffers.Binary.BinaryPrimitives.ReverseEndianness).ToArray() : values;
                var output = Enumerable.Repeat(uint.MaxValue, input.Length).ToArray();
                var (written, min, max) = Wiiu.Gpu.IndexExpansion.Expand(input, output, marker, swap);
                var lanes = System.Numerics.Vector<ushort>.Count;
                Equal(System.Numerics.Vector.IsHardwareAccelerated ? input.Length / lanes * lanes : scalarOnly, written);
                Equal(true, values.Take(written).Select(x => (uint)x).SequenceEqual(output.Take(written)));
                Equal(true, output.Skip(written).All(x => x == uint.MaxValue));
                var vertices = values.Take(written).Where(x => x != marker).Select(x => (uint)x).ToArray();
                Equal(vertices.DefaultIfEmpty(uint.MaxValue).Min(), min);
                Equal(vertices.DefaultIfEmpty().Max(), max);
            });
        }
    }

    internal static void FrameTitle()
    {
        const string title = "Boom", expectedTitle = "Boom [60 FPS]";
        const int start = 0, idleEnd = 2, resumedEnd = 4;
        const int idle = 0, native = 30, standard = 60, high = 120;
        var rate = new FrameRate();
        long second = Stopwatch.Frequency;
        rate.Presented(true);
        Equal<int?>(null, rate.Sample(start));
        Array.ForEach(Enumerable.Range(start, high).ToArray(), _ => rate.Presented(true));
        rate.Presented(false);
        Equal<int?>(null, rate.Sample(second - 1));
        Equal<int?>(high, rate.Sample(second));
        Equal<int?>(idle, rate.Sample(idleEnd * second));
        Array.ForEach(Enumerable.Range(start, high).ToArray(), _ => rate.Presented(true));
        Equal<int?>(standard, rate.Sample(resumedEnd * second));
        Equal(expectedTitle, MenuPipe.WithRate(title, standard));
        var mouse = new MenuPipe.MouseCaption();
        const long later = 10000;
        const string toggle = "F7";
        Equal(expectedTitle, mouse.Apply(expectedTitle, start));
        mouse.Show(MenuPipe.Notice.MouseCaptured, start);
        Equal(true, mouse.Apply(expectedTitle, later).Contains(toggle, StringComparison.Ordinal));
        mouse.Show(MenuPipe.Notice.MouseReleased, later);
        Equal(false, mouse.Apply(expectedTitle, later) == expectedTitle);
        Equal(expectedTitle, mouse.Apply(expectedTitle, later + later));
        Equal(false, MenuPipe.TryRequest(MenuPipe.Notice.MouseKeyboard, out _));
        Equal(false, MenuPipe.LinkSignal(MenuPipe.Notice.MouseFailed));
        Array.ForEach(Enum.GetValues<MenuPipe.Notice>(), notice => Equal<int?>(null, MenuPipe.ReadRate(notice)));
        Array.ForEach(new[] { idle, native, standard, high }, fps =>
        {
            var notice = MenuPipe.Rate(fps);
            Equal<int?>(fps, MenuPipe.ReadRate(notice));
            Equal(false, MenuPipe.TryLayout(notice, out _));
        });
    }

    internal static void NativePreferences(Library library, Library reopened, Game game, GameFiles files)
    {
        Equal(false, library.Start(game, files).ArgumentList.Contains(LiveOptions.NATIVE_60));
        var video = library.Video(game);
        library.SaveVideo(game, video with { Rate = VideoOptions.HIGH });
        reopened.SaveNative60(true);
        var options = LiveOptions.Parse([.. library.Start(game, files).ArgumentList]);
        Equal(game.WiiU, options.Native60);
        Equal(game.WiiU ? VideoOptions.NATIVE : VideoOptions.HIGH, options.Rate);
        Equal(VideoOptions.HIGH, library.Video(game).Rate);
        reopened.SaveNative60(false);
        Equal(VideoOptions.HIGH, LiveOptions.Parse([.. library.Start(game, files).ArgumentList]).InterpolationRate);
        library.SaveVideo(game, video);
    }

    internal static void MovementPreferences(Library library, Library reopened, Game game, GameFiles files)
    {
        const string legacy = "True", invalid = "8";
        Equal(RunSpeed.X125, RunSpeeds.Parse(legacy));
        Equal(RunSpeed.Off, RunSpeeds.Parse(invalid));
        Equal(RunSpeed.X125, RunSpeeds.Read([LiveOptions.HUB, LiveOptions.KNUCKLES], LiveOptions.HUB));
        reopened.SaveFasterHub(RunSpeed.X150);
        reopened.SaveFasterStage(RunSpeed.X175);
        if (game.WiiU)
        {
            var locked = library.Start(game, files).ArgumentList.ToArray();
            Equal(RunSpeed.Off, RunSpeeds.Read(locked, LiveOptions.HUB));
            Equal(RunSpeed.Off, RunSpeeds.Read(locked, LiveOptions.STAGE));
            var folder = Directory.CreateDirectory(library.SaveFolder(game, files.Version));
            const string slot = "game_02.sav";
            File.WriteAllBytes(Path.Combine(folder.FullName, slot), ProgressTests.Sample());
        }

        var args = library.Start(game, files).ArgumentList.ToArray();
        Equal(game.WiiU ? RunSpeed.X150 : RunSpeed.Off, RunSpeeds.Read(args, LiveOptions.HUB));
        Equal(game.WiiU ? RunSpeed.X175 : RunSpeed.Off, RunSpeeds.Read(args, LiveOptions.STAGE));
        reopened.SaveFasterHub(RunSpeed.Off);
        reopened.SaveFasterStage(RunSpeed.Off);
    }

    internal static void LiveSettings()
    {
        bool[] states = [false, true];
        int[] rates = [VideoOptions.NATIVE, VideoOptions.STANDARD, VideoOptions.HIGH];
        var speeds = Enum.GetValues<RunSpeed>();
        var settings = from rate in rates from wide in states from hub in speeds from fix in states from stage in speeds
                       from native60 in states select new LiveOptions(wide, rate, hub, fix, stage, native60);
        Array.ForEach(settings.ToArray(), options =>
        {
            Equal(options.Native60 ? VideoOptions.NATIVE : options.Rate, options.InterpolationRate);
            var signal = MenuPipe.Options(options);
            Equal(false, MenuPipe.CameraCommand(signal));
            Equal(false, MenuPipe.TryLayout(signal, out _));
            Equal(false, Enum.IsDefined(signal));
            var movement = MenuPipe.Movement(options);
            Equal(false, Enum.IsDefined(movement));
            Equal(null, MenuPipe.ReadOptions(movement));
            Equal(options, MenuPipe.ReadOptions(movement, MenuPipe.ReadOptions(signal)));
        });
        Array.ForEach(Enum.GetValues<MenuPipe.Notice>(), signal => Equal(null, MenuPipe.ReadOptions(signal)));
    }

    internal static void RateChanges()
    {
        const int start = 0, source = 30;
        const float complete = 1;
        var interval = Stopwatch.Frequency / source;
        var clock = new FramePacer(VideoOptions.NATIVE);
        void Switch(int fps)
        {
            clock.SetRate(fps);
            Equal(false, clock.Due(interval, out _));
            clock.Push(start);
            Equal(true, clock.Due(start, out var first));
            Equal(complete, first);
            clock.Push(interval);
            clock.SetRate(fps);
            Equal(true, clock.Due(interval, out var phase));
            Equal((float)source / fps, phase);
        }

        Switch(VideoOptions.STANDARD);
        Switch(VideoOptions.HIGH);
        clock.SetRate(VideoOptions.NATIVE);
        Equal(false, clock.Due(Stopwatch.Frequency, out _));
        Switch(VideoOptions.STANDARD);
    }

    private const int SOURCE_FPS = 30, FIRST = 0, NEXT = 1, WARMUP_FRAMES = 2, INPUT_COUNT = 8;
    private const float FULL_FRAME = 1;
    private const double EARLY_DRIFT = .1;

    internal static void InterpolationSlots() =>
        Array.ForEach(new[] { VideoOptions.STANDARD, VideoOptions.HIGH }, _CheckSlots);

    private static void _CheckOverdueSlot(int fps)
    {
        var clock = new FramePacer(fps);
        var slots = fps / SOURCE_FPS;
        var period = (double)Stopwatch.Frequency / fps;
        long At(double slot) => (long)Math.Round(slot * period);
        clock.Push(FIRST);
        Equal(true, clock.Due(FIRST, out _));
        var early = At(slots - EARLY_DRIFT);
        clock.Push(early);
        Equal(true, clock.Due(early, out var first));
        Equal(false, clock.Due(At(slots), out _));
        Equal(FULL_FRAME / slots, first);
        Equal(true, clock.Due(At(slots + NEXT), out var second));
        Equal(first + FULL_FRAME / slots, second);
    }

    private static void _CheckSlots(int fps)
    {
        _CheckOverdueSlot(fps);
        var clock = new FramePacer(fps);
        var slots = fps / SOURCE_FPS;
        var period = (double)Stopwatch.Frequency / fps;
        long At(double slot) => (long)Math.Round(slot * period);
        clock.Push(FIRST);
        Equal(true, clock.Due(FIRST, out var first));
        Equal(FULL_FRAME, first);
        clock.Push(At(slots));
        Equal(true, clock.Due(At(slots), out var firstStep));
        Equal(FULL_FRAME / slots, firstStep);
        Equal(true, clock.Due(At(slots * WARMUP_FRAMES - NEXT), out var end));
        Equal(FULL_FRAME, end);
        Array.ForEach(Enumerable.Range(FIRST, INPUT_COUNT).ToArray(), input =>
        {
            var start = slots * (input + WARMUP_FRAMES);
            var early = At(start - (input + NEXT) * EARLY_DRIFT);
            clock.Push(early);
            Equal(false, clock.Due(early, out _));
            Array.ForEach(Enumerable.Range(FIRST, slots).ToArray(), slot =>
            {
                var tick = At(start + slot);
                Equal(true, clock.Due(tick, out var phase));
                Equal((slot + NEXT) / (float)slots, phase);
                Equal(false, clock.Due(tick, out _));
            });
        });

        var last = slots * (INPUT_COUNT + WARMUP_FRAMES);
        clock.Push(At(last - INPUT_COUNT * EARLY_DRIFT));
        Equal(true, clock.Due(At(last + slots - NEXT), out var tail));
        Equal(FULL_FRAME, tail);

        var next = last + slots;
        var finalSlot = next + slots - NEXT;
        var earlyByAlmostOneSlot = At(next - (INPUT_COUNT + NEXT) * EARLY_DRIFT);
        clock.Push(earlyByAlmostOneSlot);
        Equal(false, clock.Due(earlyByAlmostOneSlot, out _));
        Equal(true, clock.Due(At(finalSlot - NEXT), out var catchUp));
        Equal(FULL_FRAME, catchUp);
        Equal(false, clock.Due(At(finalSlot), out _));
    }

    internal static void Cadence()
    {
        const int source = 30, second = 1, firstFrame = 0;
        const float full = 1;
        Array.ForEach(new[] { VideoOptions.STANDARD, VideoOptions.HIGH }, fps =>
        {
            var clock = new FramePacer(fps);
            long At(int i) => (long)Math.Round((double)i * Stopwatch.Frequency / fps);
            var ratio = fps / source;
            clock.Push(At(firstFrame));
            Equal(true, clock.Due(At(firstFrame), out var first));
            Equal(full, first);
            clock.Push(At(ratio));
            Array.ForEach(Enumerable.Range(firstFrame, ratio).ToArray(), i =>
            {
                long now = At(ratio + i);
                Equal(true, clock.Due(now, out var phase));
                Equal((i + second) / (float)ratio, phase);
                Equal(false, clock.Due(now, out _));
            });
            Equal(false, clock.Due(At(fps), out _));
            clock.Push(At(fps));
            Equal(true, clock.Due(At(fps), out var resumed));
            Equal(full, resumed);
            clock.Reset();
            Equal(false, clock.Due(At(fps), out _));
        });
    }
}
