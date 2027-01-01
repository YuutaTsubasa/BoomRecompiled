using static BitHelper;
using System.Collections.Concurrent;
using System.Text;

namespace Boom.Wiiu;

internal static partial class Coreinit
{
    private const int MAX_PACED_PROCESSORS = 2;
    private const ulong TRUNCATED_MILLISECOND = Guest.TIMER_HZ / MS_PER_SECOND;
    private static readonly bool PACE_TRUNCATED_SLEEP = OperatingSystem.IsLinux() && !OperatingSystem.IsAndroid()
        && Environment.ProcessorCount <= MAX_PACED_PROCESSORS;

    [Export("coreinit", "OSCreateThread")]
    public static void OsCreateThread(Cpu c)
    {
        Threads.Create(c.r3, c.r4, c.r5, c.r6, c.r7, c.r8, (int)c.r9, c.r10);
        c.r3 = SUCCESS;
    }

    [Export("coreinit", "OSResumeThread")]
    public static void OsResumeThread(Cpu c) => c.r3 = (uint)Threads.Resume(c.r3);

    [Export("coreinit", "OSSuspendThread")]
    public static void OsSuspendThread(Cpu c)
    {
        const string ignored = "[thread] OSSuspendThread(0x{0:X8}) ignored";
        Log.Write(string.Format(ignored, c.r3));
        c.r3 = NO_RESULT;
    }

    [Export("coreinit", "OSJoinThread")]
    public static void OsJoinThread(Cpu c)
    {
        var t = Threads.Get(c.r3);
        Threads.Join(t);
        if (c.r4 != 0) M.W32(c.r4, t.ExitValue);
        c.r3 = SUCCESS;
    }

    [Export("coreinit", "OSDetachThread")]
    public static void OsDetachThread(Cpu c) => Threads.Get(c.r3).Detached = true;

    [Export("coreinit", "OSGetCurrentThread")]
    public static void OsGetCurrentThread(Cpu c) => c.r3 = c.Thread;

    [Export("coreinit", "OSGetCoreId")]
    public static void OsGetCoreId(Cpu c) => c.r3 = (uint)c.Core;

    [Export("coreinit", "OSSetThreadName")]
    public static void OsSetThreadName(Cpu c)
    {
        var t = Threads.Get(c.r3);
        t.Name = M.ReadCString(c.r4);
        M.W32(c.r3 + THREAD_NAME, c.r4);
        if (t.Host is null) return;

        Log.Write(string.Format(THREAD_LOG, c.r3, t.Name));
    }

    [Export("coreinit", "OSGetThreadName")]
    public static void OsGetThreadName(Cpu c) => c.r3 = M.R32(c.r3 + THREAD_NAME);

    [Export("coreinit", "OSSetThreadPriority")]
    public static void OsSetThreadPriority(Cpu c)
    {
        Threads.Get(c.r3).Priority = (int)c.r4;
        c.r3 = SUCCESS;
    }

    [Export("coreinit", "OSGetThreadPriority")]
    public static void OsGetThreadPriority(Cpu c) => c.r3 = (uint)Threads.Get(c.r3).Priority;

    [Export("coreinit", "OSSetThreadAffinity")]
    public static void OsSetThreadAffinity(Cpu c)
    {
        Threads.Get(c.r3).Affinity = c.r4;
        c.r3 = SUCCESS;
    }

    [Export("coreinit", "OSGetThreadAffinity")]
    public static void OsGetThreadAffinity(Cpu c) => c.r3 = Threads.Get(c.r3).Affinity;

    [Export("coreinit", "OSSetThreadDeallocator")]
    public static void OsSetThreadDeallocator(Cpu c)
    {
        var t = Threads.Get(c.r3);
        (t.Deallocator, c.r3) = (c.r4, t.Deallocator);
    }

    [Export("coreinit", "OSSetThreadCleanupCallback")]
    public static void OsSetThreadCleanupCallback(Cpu c)
    {
        var t = Threads.Get(c.r3);
        (t.Cleanup, c.r3) = (c.r4, t.Cleanup);
    }

    [Export("coreinit", "OSYieldThread")]
    public static void OsYield(Cpu c) => Thread.Yield();

    [Export("coreinit", "OSSleepTicks")]
    public static void OsSleepTicks(Cpu c)
    {
        var ticks = Combine(ShiftLeft((ulong)c.r3, WORD_BITS), c.r4);
        if (SemaphorePoll.ENABLED && c.SemaphorePoll.TryParkUntilRetry(ticks == POLL_TICKS)) return;

        var ms = (double)ticks * MS_PER_SECOND / Guest.TIMER_HZ;
        if (PACE_TRUNCATED_SLEEP && ticks == TRUNCATED_MILLISECOND) ms = MIN_SLEEP;
        if (ms >= MIN_SLEEP) Threads.Sleep(TimeSpan.FromMilliseconds(ms));
        else Thread.Yield();
    }

    [Export("coreinit", "OSSetThreadSpecific")]
    public static void OsSetThreadSpecific(Cpu c) => Threads.Current.Specific[Mask(c.r3, SPECIFIC_MASK)] = c.r4;

    [Export("coreinit", "OSGetThreadSpecific")]
    public static void OsGetThreadSpecific(Cpu c) => c.r3 = Threads.Current.Specific[Mask(c.r3, SPECIFIC_MASK)];

    [Export("coreinit", "OSGetStackPointer")]
    public static void OsGetStackPointer(Cpu c) => c.r3 = c.r1;

    [Export("coreinit", "__gh_errno_ptr")]
    public static void ErrnoPtr(Cpu c) => c.r3 = Threads.Current.ErrnoAddress;

    [Export("coreinit", "__gh_set_errno")]
    public static void SetErrno(Cpu c) => M.W32(Threads.Current.ErrnoAddress, c.r3);

    [Export("coreinit", "__gh_get_errno")]
    public static void GetErrno(Cpu c) => c.r3 = M.R32(Threads.Current.ErrnoAddress);

    [Export("coreinit", "exit")]
    [Export("coreinit", "_Exit")]
    public static void ExitGame(Cpu c)
    {
        if (c is null) throw new ArgumentNullException(nameof(c));
        else throw new GuestExitException((int)c.r3);
    }
}
