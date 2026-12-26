namespace Boom.Wiiu;

internal static class StepFile
{
    private const int SHARING_VIOLATION = 32, LOCK_VIOLATION = 33;
    private const int POLL_MS = 25, WAIT_MS = 300_000;

    // Windows can expose the destination of a rename before the handle
    // used to publish it has closed. Do not advance the guest in between.
    internal static string[]? Read(string path, Action waiting, Func<bool> cancelled)
    {
        var deadline = Environment.TickCount64 + WAIT_MS;
        bool notified = false;
        while (!cancelled())
        {
            try { return File.ReadAllLines(path); }
            catch (FileNotFoundException) { }
            catch (IOException e) when ((e.HResult & 0xffff) is SHARING_VIOLATION or LOCK_VIOLATION) { }
            if (Environment.TickCount64 >= deadline) throw new TimeoutException(path);
            if (!notified) waiting();
            notified = true;
            Thread.Sleep(POLL_MS);
        }
        return null;
    }
}
