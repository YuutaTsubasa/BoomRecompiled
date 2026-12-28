using Boom.Wiiu;
using static Boom.Tests.Check;

namespace Boom.Tests;

internal static class StoryTests
{
    private const string BUTTON_A = "A", BUTTON_B = "B";
    private const uint MASK_A = 1, MASK_B = 2;

    internal static void AlternateTitleMenu()
    {
        const int fastReady = 12, fastRelease = 14, beforeTitle = 143, regularReady = 144;
        const int lastPress = 198, beforeReveal = 215, reveal = 216, later = 720;
        Equal(TitleStep.PressPlus, TitleAdvance.Next(fastReady, true, false));
        Equal(TitleStep.Wait, TitleAdvance.Next(fastRelease, true, true));
        Equal(TitleStep.Wait, TitleAdvance.Next(beforeTitle, false, true));
        Equal(TitleStep.PressPlus, TitleAdvance.Next(regularReady, false, true));
        Equal(TitleStep.PressPlus, TitleAdvance.Next(lastPress, false, true));
        Equal(TitleStep.Wait, TitleAdvance.Next(beforeReveal, false, true));
        Equal(TitleStep.Reveal, TitleAdvance.Next(reveal, false, true));
        Equal(TitleStep.Reveal, TitleAdvance.Next(later, true, true));
        Equal(TitleStep.PressPlus, TitleAdvance.Next(reveal, false, false));
        Equal(TitleStep.PressPlus, TitleAdvance.Next(later, true, false));
    }

    private static uint _Key(string name) => name switch
    {
        BUTTON_A => MASK_A,
        BUTTON_B => MASK_B,
        _ => throw new FormatException(name)
    };

    internal static void InputPublication()
    {
        if (!OperatingSystem.IsWindows()) return;

        const string published = "5 B";
        const int initialRetries = 0, expectedRetries = 1;
        var file = Path.GetTempFileName();
        try
        {
            File.WriteAllText(file, published);
            int retries = initialRetries;
            using var writer = File.Open(file, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
            var steps = StepFile.Read(file, _Key, () =>
            {
                retries++;
                writer.Dispose();
            }, () => false);
            Equal(expectedRetries, retries);
            Equal(PadStep.Parse(published, _Key), steps!.Single());
            var waitedAfterCancellation = false;
            Equal(true, StepFile.Read(file, _Key, () => waitedAfterCancellation = true, () => true) == null);
            Equal(false, waitedAfterCancellation);
        }
        finally { File.Delete(file); }
    }

    internal static void RetryInput()
    {
        const string invalid = "1 A\n101 . 1 0 * *", retry = "6 B", stop = "stop", rejectedSuffix = ".*.invalid";
        const int initialRejections = 0, expectedRejections = 1, emptyQueue = 0;
        var file = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
        try
        {
            int rejected = initialRejections;
            var steps = StepFile.Read(file, _Key, () => File.WriteAllText(file, invalid), () => false, _ =>
            {
                Equal(false, File.Exists(file));
                rejected++;
                File.WriteAllText(file, retry);
            });
            Equal(expectedRejections, rejected);
            Equal(PadStep.Parse(retry, _Key), steps!.Single());
            File.WriteAllText(file, stop);
            Equal(emptyQueue, StepFile.Read(file, _Key, () => { }, () => false)!.Count);
            File.WriteAllText(file, invalid);
            var retriedQueuedBatch = false;
            Throws<FormatException>(() => StepFile.Read(file, _Key, () => { }, () => retriedQueuedBatch,
                _ => retriedQueuedBatch = true));
            Equal(false, retriedQueuedBatch);
        }
        finally
        {
            File.Delete(file);
            var copies = Directory.GetFiles(Path.GetTempPath(), Path.GetFileName(file) + rejectedSuffix);
            Array.ForEach(copies, File.Delete);
        }
    }

    internal static void PadInputs()
    {
        const string axes = "3 A,B -1 0.5 0 1 *", idle = "1 .", tap = "4 touch 0 0.75 **";
        const string captureMovie = "2 @pad.movie **", captureButton = "3 A **", unrelated = "unrelated";
        const int axisFrames = 3, idleFrames = 1, tapFrames = 4;
        const uint both = 3, noButtons = 0;
        const float left = -1, halfUp = 0.5f, center = 0, up = 1, leftEdge = 0, tapY = 0.75f;
        const int start = 24, lastActive = 26, complete = 27;
        var step = PadStep.Parse(axes, _Key);
        Equal(new PadStep(axisFrames, both, left, halfUp, center, up, true), step);
        Equal(new PadStep(idleFrames, noButtons, center, center, center, center, false), PadStep.Parse(idle, _Key));
        Equal(new PadStep(tapFrames, noButtons, center, center, center, center, true, CapturePad: true,
            Touch: (leftEdge, tapY)), PadStep.Parse(tap, _Key));
        Equal(true, PadStep.Parse(captureMovie, _Key).CapturePad);
        Equal(true, PadStep.Parse(captureButton, _Key).CapturePad);
        var clock = new StepClock();
        clock.Begin(start, step);
        clock.Opened(unrelated);
        Equal(false, clock.Done(lastActive, step));
        Equal(true, clock.Done(complete, step));

        _RejectMalformedInputs();
    }

    private static void _RejectMalformedInputs()
    {
        const string captureOnly = "*", zeroFrames = "0 A", negativeFrames = "-1 B";
        const string unknownButton = "1 Bad", trailingComma = "2 A,", missingAxis = "1 . 1";
        const string notFinite = "1 . NaN 0", overRange = "5 B 1.1 0", decimalComma = "1 . 1,0 1";
        const string emptyTarget = "1 @", pathTarget = "1 @foo/bar", targetWithAxes = "1 @file 1 1";
        const string missingTap = "3 touch", rightEdge = "3 touch 1 0", aboveScreen = "3 touch 0 -0.1";
        const string extraAxes = "3 touch 0 0 0 0";
        string[] invalid = [string.Empty, captureOnly, zeroFrames, negativeFrames, unknownButton, trailingComma,
            missingAxis, notFinite, overRange, decimalComma, emptyTarget, pathTarget, targetWithAxes,
            missingTap, rightEdge, aboveScreen, extraAxes];
        Array.ForEach(invalid, line => Throws<FormatException>(() => PadStep.Parse(line, _Key), line));
    }

    internal static void TouchCoordinates()
    {
        const float start = 0, center = 0.5f, last = 0.99999f, outside = -0.1f, end = 1;
        const int topLeft = 0x40000000, midpoint = 0x42800168, bottomRight = 0x44FF02CF, released = 0;
        const string tapStep = "8 touch 0.925 0.415";
        const int packedTap = 0x44A0012A;
        const ushort origin = 0, tapX = 1184, tapY = 298;
        Equal(topLeft, VpadTouch.Pack(start, start));
        Equal(midpoint, VpadTouch.Pack(center, center));
        Equal(bottomRight, VpadTouch.Pack(last, last));
        Equal(released, VpadTouch.Pack(outside, start));
        Equal(released, VpadTouch.Pack(start, end));
        Equal(released, VpadTouch.Pack(float.NaN, start));
        var tap = PadStep.Parse(tapStep, _Key).Touch!.Value;
        Equal(packedTap, VpadTouch.Pack(tap.X, tap.Y));
        var pad = new VpadTouch();
        Equal((origin, origin, false), pad.Read(released));
        Equal((tapX, tapY, true), pad.Read(VpadTouch.Pack(tap.X, tap.Y)));
        Equal((tapX, tapY, false), pad.Read(released));
        Equal((origin, origin, true), pad.Read(VpadTouch.Pack(start, start)));
        Equal((origin, origin, false), pad.Read(released));
    }

    internal static void StoryMilestones()
    {
        const string waitStep = "60 @entry.movie *", entry = "entry.movie", stale = "old-entry.movie";
        const string match = "movies/Entry.movie";
        const int start = 100, unmatched = 101, matched = 102, pending = 161, deadline = 162;
        var clock = new StepClock();
        var wait = PadStep.Parse(waitStep, _Key);
        clock.Opened(entry);
        clock.Begin(start, wait);
        clock.Opened(stale);
        Equal(false, clock.Done(unmatched, wait));
        clock.Opened(match);
        Equal(true, clock.Done(matched, wait));
        clock.Begin(matched, wait);
        Equal(false, clock.Done(pending, wait));
        Throws<TimeoutException>(() => clock.Done(deadline, wait));
    }
}
