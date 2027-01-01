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
