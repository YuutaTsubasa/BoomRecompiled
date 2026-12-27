namespace Boom.Wiiu;

internal static class StepFile
{
    private const int SHARING_VIOLATION = 32, LOCK_VIOLATION = 33;
    private const int POLL_MS = 25, WAIT_MS = 300_000;

    // Windows can expose the destination of a rename before the handle
    // used to publish it has closed. Do not advance the guest in between.
    internal static Queue<PadStep>? Read(string path, Func<string, uint> resolve,
        Action waiting, Func<bool> cancelled, Action<string>? rejected = null)
    {
        var deadline = Environment.TickCount64 + WAIT_MS;
        bool notified = false;
        while (!cancelled())
        {
            try
            {
                var lines = File.ReadAllLines(path);
                if (lines is ["stop"]) return new();
                try
                {
                    if (lines.Length == 0) throw new FormatException("Empty input batch.");
                    // Commit the batch only after every line has parsed.
                    return new(lines.Select(line => PadStep.Parse(line, resolve)));
                }
                catch (Exception ex) when (notified && rejected != null && ex is FormatException or ArgumentException)
                {
                    // Keep the same step number and the original wait deadline.
                    File.Move(path, $"{path}.{Guid.NewGuid():N}.invalid");
                    rejected(ex.Message);
                }
            }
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
