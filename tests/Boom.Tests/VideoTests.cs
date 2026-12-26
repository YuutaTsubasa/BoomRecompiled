using Boom.Launcher;
using System.Diagnostics;
using static Boom.Tests.Check;

namespace Boom.Tests;

internal static class VideoTests
{
    internal static void Preferences()
    {
        var work = Directory.CreateTempSubdirectory("Boom-Video-");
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
            Equal(original, VideoOptions.Parse(["--interpolate", "240"]));
            Equal(original, VideoOptions.Parse(["--interpolate"]));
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

    internal static void Cadence()
    {
        const int source = 30, second = 1;
        const float full = 1;
        Array.ForEach(new[] { VideoOptions.STANDARD, VideoOptions.HIGH }, fps =>
        {
            var clock = new FramePacer(fps);
            long At(int i) => (long)Math.Round((double)i * Stopwatch.Frequency / fps);
            var ratio = fps / source;
            clock.Push(At(0));
            Equal(true, clock.Due(At(0), out var first));
            Equal(full, first);
            clock.Push(At(ratio));
            Array.ForEach(Enumerable.Range(0, ratio).ToArray(), i =>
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
