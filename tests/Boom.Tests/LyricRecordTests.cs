using Boom.Launcher;
using static Boom.Launcher.LyricAchievement;
using static Boom.Tests.Check;

namespace Boom.Tests;

internal static class LyricRecordTests
{
    private const int NONE = 0, STEP = 1, LAST = 64, PARTIAL = 99, HOMING = 2;
    private const string GATE = ".lock", INVALID = "{broken", FUTURE = """{"Version":2,"Earned":{}}""";

    internal static void Persistence()
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            var path = Path.Combine(root.FullName, LyricRecord.FILE_NAME);
            Equal(LAST, All.Length);
            Equal(LAST, All.Select(item => item.Title).Distinct().Count());
            File.WriteAllText(path, nameof(LyricAwards.Complete));
            Equal(LyricAwards.Complete, LyricRecord.Read(path).Reward);
            Equal(true, LyricRecord.Update(path, [HOMING, HOMING, ALL_REGULAR], PARTIAL, false, out var record, out var added));
            Equal(true, added.SequenceEqual([HOMING, FIRST_BOUNCE]));
            Equal(true, record.Has(STORY) && record.Has(COMPLETE));
            Equal(PARTIAL, LyricRecord.Read(path).Bounces);
            Equal(false, record.Has(BOUNCE_GOAL));
            Equal(true, LyricRecord.Update(path, [HOMING], BOUNCES, false, out record, out added));
            Equal(true, added.SequenceEqual([BOUNCE_GOAL]));
            Equal(BOUNCES, record.Bounces);
            Equal(true, LyricRecord.Update(path, [], STEP, false, out _, out added));
            Equal(NONE, added.Length);
            Equal(true, LyricRecord.Update(path, [STORY], NONE, true, out record, out _));
            Equal(STEP, record.Count);
            Equal(LyricAwards.Story, LyricRecord.Read(path).Reward);
            Equal(NONE, record.Bounces);
            Equal(true, LyricRecord.Update(path, Enumerable.Range(STEP, COMPLETE).ToArray(), STEP, false, out record, out _));
            Equal(ALL_REGULAR, record.Count);
            Equal(true, LyricRecord.Read(path).Has(ALL_REGULAR));
        }
        finally { root.Delete(true); }
    }

    internal static void Transitions()
    {
        const string levels = "/content/sonic_crytek/levels/", movies = "/content/sonic_crytek/movies/";
        const string sky = levels + "level09_cloudcity.wiiu.stream", escape = movies + "L09-04.bk2";
        const string menu = movies + "ui/start_press_a_view_bg.bk2", road = levels + "road_h1-r4.wiiu.stream";
        const string pit = levels + "level04_lyricsdigsite.wiiu.stream", sub = levels + "vehicle_06-su.wiiu.stream";
        const string plant = levels + "level06_oceanwaterfall.wiiu.stream";
        const int speed = 11, ocean = 25, citadel = 29;
        var route = new Wiiu.LyricRoute();
        var ids = new List<int>();
        void Open(string path) => route.Opened(path, ids.Add);
        Array.ForEach(new[] { escape, sky, menu, escape, road, plant, pit, sub }, Open);
        Equal(NONE, ids.Count);
        Array.ForEach(new[] { road, road, pit, plant, sub, sky, escape, escape }, Open);
        Equal(true, ids.SequenceEqual([speed, ocean, citadel]));
    }

    internal static void Recovery()
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            var path = Path.Combine(root.FullName, LyricRecord.FILE_NAME);
            File.WriteAllText(path, nameof(LyricAwards.Story));
            Equal(LyricAwards.Story, LyricRecord.Read(path).Reward);
            using (File.Open(path + GATE, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                Equal(false, LyricRecord.Update(path, [HOMING], STEP, false, out _, out var added));
                Equal(NONE, added.Length);
            }

            Equal(nameof(LyricAwards.Story), File.ReadAllText(path));
            Array.ForEach(new[] { INVALID, FUTURE }, text =>
            {
                File.WriteAllText(path, text);
                Equal(NONE, LyricRecord.Read(path).Count);
                Equal(false, LyricRecord.Update(path, [HOMING], STEP, false, out _, out _));
                Equal(text, File.ReadAllText(path));
            });
            Equal(true, LyricRecord.Update(path, [], NONE, true, out _, out _));
            Equal(NONE, LyricRecord.Read(path).Count);
        }
        finally { root.Delete(true); }
    }
}
