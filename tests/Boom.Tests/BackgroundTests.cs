using Boom.Launcher;
using static Boom.Tests.Check;

namespace Boom.Tests;

internal static class BackgroundTests
{
    private const ulong START = 0, SHORT = BackgroundPlayback.SWITCH_MS - 1;
    private const ulong AWAY = BackgroundPlayback.SWITCH_MS, LATER = AWAY + AWAY, RETURNED = LATER + AWAY;

    internal static void FocusChanges()
    {
        var pauses = new List<bool>();
        var playback = new BackgroundPlayback(pauses.Add);
        Equal(false, playback.Update(false, false, false, START));
        Equal(false, playback.Update(false, false, false, AWAY));
        Equal(false, playback.Muted);
        playback.Options = new(Mute: true, Pause: false);
        Equal(false, playback.Update(false, false, false, LATER));
        Equal(true, playback.Muted);
        Equal(false, playback.Update(false, true, false, RETURNED));
        Equal(false, playback.Muted);
        Equal(false, pauses.Any());

        playback.Options = new(Mute: true, Pause: true);
        Equal(false, playback.Update(false, false, false, START));
        Equal(false, playback.Update(false, false, false, SHORT));
        Equal(false, playback.Muted);
        Equal(true, playback.Update(false, false, false, AWAY));
        Equal(true, playback.Muted);
        Equal(true, playback.Update(false, false, false, LATER));
        Equal(false, playback.Update(true, false, false, RETURNED));
        Equal(false, playback.Muted);
        Equal(true, pauses.SequenceEqual([true, false]));

        pauses.Clear();
        playback.Options = new(Mute: false, Pause: true);
        Equal(false, playback.Update(false, false, false, START));
        Equal(true, playback.Update(false, false, false, AWAY));
        Equal(false, playback.Muted);
        Equal(true, playback.Update(true, false, true, LATER));
        Equal(true, playback.Update(false, true, true, LATER));
        Equal(true, pauses.Single());
        playback.Options = default;
        Equal(false, playback.Update(false, false, false, RETURNED));
        Equal(true, pauses.SequenceEqual([true, false]));
    }

    internal static void ImprovementMenu()
    {
        const int first = 0, step = 1;
        var temp = Directory.CreateTempSubdirectory();
        try
        {
            var library = new Library(temp.FullName);
            Equal(true, library.RecordAwards([LyricProgress.Parse(ProgressTests.Sample())]));
            ExtraPages Open(int index)
            {
                var page = new ExtraPages(index, null, null, null, library);
                page.Select(Array.IndexOf(page.Sections, ExtraSection.Improvement));
                return page;
            }

            var start = Open(first);
            Equal(false, start.Values.Muted);
            Equal(false, start.Values.Paused);
            start.Move(step, false, false, true);
            Array.ForEach(Game.Indices, index =>
            {
                var page = Open(index);
                Equal(true, page.Values.Muted);
                Equal(false, page.Values.Paused);
                Equal(Game.All[index].WiiU, page.Items.Contains(Improvement.ShadowScale));
                Equal(!Game.All[index].WiiU, page.Items.Contains(Improvement.Scale));
                Equal(Game.All[index].WiiU, page.Items.Contains(Improvement.Completion));
                Equal(Game.All[index].WiiU, page.Items.Contains(Improvement.Language));
                Equal(Game.All[index].WiiU, page.Items.Contains(Improvement.AddOn));
                Equal(Game.All[index].WiiU, page.Items.Contains(Improvement.HubRun));
                Equal(Game.All[index].WiiU, page.Items.Contains(Improvement.KnucklesFix));
                Equal(false, page.Values.KnucklesFix);
                Equal(Game.All[index].WiiU, page.Items.Contains(Improvement.Native60));
                Equal(false, page.Values.Native60);
                Equal(RunSpeed.Off, page.Values.FasterHub);
                Equal(RunSpeed.Off, page.Values.FasterStage);
                Equal(Game.All[index].WiiU, page.Items.Contains(Improvement.StageRun));
                Equal(false, page.AddOn);
                Equal(false, page.Values.Accurate);
                if (Game.All[index].WiiU)
                {
                    page.SelectRow(Array.IndexOf(page.Items, Improvement.Completion));
                    page.Move(step, false, false, true);
                    Equal(true, Open(index).Values.Accurate);
                    page.Move(step, false, false, true);
                    Equal(false, Open(index).Values.Accurate);
                    page.SelectRow(Array.IndexOf(page.Items, Improvement.HubRun));
                    page.Move(step, false, false, true);
                    Equal(RunSpeed.X125, Open(index).Values.FasterHub);
                    Equal(false, Open(index).Values.Accurate);
                    Equal(false, Open(index).AddOn);
                    page.SelectRow(Array.IndexOf(page.Items, Improvement.StageRun));
                    RunSpeed[] cycle = [RunSpeed.X125, RunSpeed.X150, RunSpeed.X175, RunSpeed.X200, RunSpeed.Off];
                    Array.ForEach(cycle, speed =>
                    {
                        page.Move(step, false, false, true);
                        Equal(speed, Open(index).Values.FasterStage);
                        Equal(RunSpeed.X125, Open(index).Values.FasterHub);
                    });
                    page.SelectRow(Array.IndexOf(page.Items, Improvement.Native60));
                    page.Move(step, false, false, true);
                    Equal(true, Open(index).Values.Native60);
                    page.SelectRow(Array.IndexOf(page.Items, Improvement.Interpolation));
                    Equal(false, page.Actionable);
                    page.SelectRow(Array.IndexOf(page.Items, Improvement.KnucklesFix));
                    page.Move(step, false, false, true);
                    Equal(true, Open(index).Values.KnucklesFix);
                    var updated = new ExtraPages(index, null, null, null, library, Formats.Wiiu.WiiUContent.PATCH_VERSION);
                    Equal(false, updated.Items.Contains(Improvement.KnucklesFix));
                    Equal(false, updated.Values.KnucklesFix);
                    Equal(false, updated.Items.Contains(Improvement.Native60));
                    Equal(false, updated.Values.Native60);
                    Equal(RunSpeed.X125, Open(index).Values.FasterHub);
                    page.Move(step, false, false, true);
                    Equal(false, Open(index).Values.KnucklesFix);
                    page.SelectRow(Array.IndexOf(page.Items, Improvement.Native60));
                    page.Move(step, false, false, true);
                    Equal(false, Open(index).Values.Native60);
                    page.SelectRow(Array.IndexOf(page.Items, Improvement.Interpolation));
                    Equal(true, page.Actionable);
                    page.SelectRow(first);
                }

                page.Scroll(int.MaxValue);
                Equal(page.Items.Length - ExtraPages.VISIBLE_ROWS, page.ScrollTop);
                Equal(page.ScrollTop, page.Row);
                page.Scroll(int.MinValue);
                Equal(first, page.ScrollTop);
                page.SelectRow(first);
                page.Move(-step, true, false, false);
                bool link = OperatingSystem.IsWindows() && Game.All[index].Id is MenuPipe.CRYSTAL or MenuPipe.LYRIC;
                var lastSetting = Game.All[index].WiiU ? Improvement.KnucklesFix : Improvement.Scale;
                Equal(link ? Improvement.Link : lastSetting, page.Item);
                Equal(link || Game.All[index].WiiU, page.CanScroll);
                Equal(true, page.Actionable);
                Equal(page.Items.Length - ExtraPages.VISIBLE_ROWS, page.ScrollTop);
                page.Move(step, false, false, true);
                if (link) Equal(page.Values.Quick, Open(first).Values.Quick);
                Equal(true, library.MuteInBackground);
                Equal(false, library.PauseInBackground);
                page.Move(step, true, false, false);
                Equal(Improvement.Mute, page.Item);
                Equal(first, page.ScrollTop);
            });
        }
        finally { temp.Delete(true); }
    }

    internal static void OptionsRoundTrip()
    {
        const string controls = "test.controls", invalid = "invalid";
        var temp = Directory.CreateTempSubdirectory();
        try
        {
            var path = Path.Combine(temp.FullName, controls);
            var mute = Path.Combine(temp.FullName, BackgroundOptions.MUTE);
            var pause = Path.Combine(temp.FullName, BackgroundOptions.PAUSE);
            Equal(default(BackgroundOptions), BackgroundOptions.Load(null));
            Equal(default(BackgroundOptions), BackgroundOptions.Load(path));
            File.WriteAllText(mute, bool.TrueString);
            File.WriteAllText(pause, invalid);
            Equal(new BackgroundOptions(true, false), BackgroundOptions.Load(path));
            File.WriteAllText(pause, bool.TrueString);
            Equal(new BackgroundOptions(true, true), BackgroundOptions.Load(path));
            File.WriteAllText(mute, bool.FalseString);
            Equal(new BackgroundOptions(false, true), BackgroundOptions.Load(path));
        }
        finally { temp.Delete(true); }
    }
}
