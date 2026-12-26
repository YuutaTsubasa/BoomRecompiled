using Boom.Wiiu;
using static Boom.Tests.Check;

namespace Boom.Tests;

internal static class StoryTests
{
    private static uint _Key(string name) => name switch
    {
        "A" => 1, "B" => 2, _ => throw new FormatException(name)
    };

    internal static void InputPublication()
    {
        var file = Path.GetTempFileName();
        try
        {
            if (!OperatingSystem.IsWindows()) return;
            File.WriteAllText(file, "5 B");
            int retries = 0;
            using var writer = File.Open(file, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
            var steps = StepFile.Read(file, _Key, () =>
            {
                retries++;
                writer.Dispose();
            }, () => false);
            Equal(1, retries);
            Equal(PadStep.Parse("5 B", _Key), steps!.Single());
            Equal(true, StepFile.Read(file, _Key, () => throw new InvalidOperationException(), () => true) == null);
        }
        finally { File.Delete(file); }
    }

    internal static void RetryInput()
    {
        var file = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
        string invalid = "1 A\n101 . 1 0 * *";
        try
        {
            int rejected = 0;
            var steps = StepFile.Read(file, _Key, () => File.WriteAllText(file, invalid), () => false, _ =>
            {
                Equal(false, File.Exists(file));
                rejected++;
                File.WriteAllText(file, "6 B");
            });
            Equal(1, rejected);
            Equal(PadStep.Parse("6 B", _Key), steps!.Single());
            File.WriteAllText(file, "stop");
            Equal(0, StepFile.Read(file, _Key, () => { }, () => false)!.Count);
            File.WriteAllText(file, invalid);
            try { StepFile.Read(file, _Key, () => { }, () => false, _ => throw new InvalidOperationException()); }
            catch (FormatException) { return; }
            throw new InvalidOperationException("Invalid queued batch was accepted.");
        }
        finally
        {
            File.Delete(file);
            foreach (var copy in Directory.GetFiles(Path.GetTempPath(), Path.GetFileName(file) + ".*.invalid"))
                File.Delete(copy);
        }
    }

    internal static void PadInputs()
    {
        var step = PadStep.Parse("3 A,B -1 0.5 0 1 *", _Key);
        Equal(new PadStep(3, 3, -1, 0.5f, 0, 1, true), step);
        Equal(new PadStep(1, 0, 0, 0, 0, 0, false), PadStep.Parse("1 .", _Key));
        Equal(new PadStep(4, 0, 0, 0, 0, 0, true, CapturePad: true, Touch: (0, 0.75f)),
            PadStep.Parse("4 touch 0 0.75 **", _Key));
        Equal(true, PadStep.Parse("2 @pad.movie **", _Key).CapturePad);
        Equal(true, PadStep.Parse("3 A **", _Key).CapturePad);
        var clock = new StepClock();
        clock.Begin(24, step);
        clock.Opened("unrelated");
        Equal(false, clock.Done(26, step));
        Equal(true, clock.Done(27, step));

        string[] invalid = ["", "*", "0 A", "-1 B", "1 Bad", "2 A,", "1 . 1", "1 . NaN 0",
            "5 B 1.1 0", "1 . 1,0 1", "1 @", "1 @foo/bar", "1 @file 1 1",
            "3 touch", "3 touch 1 0", "3 touch 0 -0.1", "3 touch 0 0 0 0"];
        foreach (string line in invalid)
        {
            try { PadStep.Parse(line, _Key); }
            catch (FormatException) { continue; }
            throw new InvalidOperationException($"Accepted '{line}'.");
        }
    }

    internal static void TouchCoordinates()
    {
        Equal(0x40000000, VpadTouch.Pack(0, 0));
        Equal(0x42800168, VpadTouch.Pack(0.5f, 0.5f));
        Equal(0x44FF02CF, VpadTouch.Pack(0.99999f, 0.99999f));
        Equal(0, VpadTouch.Pack(-0.1f, 0));
        Equal(0, VpadTouch.Pack(0, 1));
        Equal(0, VpadTouch.Pack(float.NaN, 0));
        var tap = PadStep.Parse("8 touch 0.925 0.415", _Key).Touch!.Value;
        Equal(0x44A0012A, VpadTouch.Pack(tap.X, tap.Y));
        var pad = new VpadTouch();
        Equal(((ushort)0, (ushort)0, false), pad.Read(0));
        Equal(((ushort)1184, (ushort)298, true), pad.Read(VpadTouch.Pack(tap.X, tap.Y)));
        Equal(((ushort)1184, (ushort)298, false), pad.Read(0));
        Equal(((ushort)0, (ushort)0, true), pad.Read(VpadTouch.Pack(0, 0)));
        Equal(((ushort)0, (ushort)0, false), pad.Read(0));
    }

    internal static void StoryMilestones()
    {
        var clock = new StepClock();
        var wait = PadStep.Parse("60 @entry.movie *", _Key);
        clock.Opened("entry.movie");
        clock.Begin(100, wait);
        clock.Opened("old-entry.movie");
        Equal(false, clock.Done(101, wait));
        clock.Opened("movies/Entry.movie");
        Equal(true, clock.Done(102, wait));
        clock.Begin(102, wait);
        Equal(false, clock.Done(161, wait));
        try { clock.Done(162, wait); }
        catch (TimeoutException) { return; }
        throw new InvalidOperationException("Expected timeout on a missing second open.");
    }
}
