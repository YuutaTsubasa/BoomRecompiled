namespace Boom.Wiiu;

internal static class StepFile
{
    private const int SHARING_VIOLATION = 32, LOCK_VIOLATION = 33, WIN32_CODE = 0xffff;
    private const int POLL_MS = 25, WAIT_MS = 300_000;
    private const string STOP = "stop", REJECTED_PATH = "{0}.{1:N}.invalid";

    internal static Queue<PadStep>? Read(string path, Func<string, uint> resolve,
        Action waiting, Func<bool> cancelled, Action<string>? rejected = null)
    {
        const int firstAttempt = 0, increment = 1;
        var deadline = Environment.TickCount64 + WAIT_MS;
        return Enumerable.InfiniteSequence(firstAttempt, increment)
            .TakeWhile(_ => !cancelled())
            .Select(Poll)
            .FirstOrDefault(batch => batch != null);

        Queue<PadStep>? Poll(int attempt)
        {
            var batch = _TryRead(path, resolve, attempt == firstAttempt ? null : rejected);
            if (batch != null) return batch;

            if (Environment.TickCount64 >= deadline) throw new TimeoutException(path);

            if (attempt == firstAttempt) waiting();
            Thread.Sleep(POLL_MS);
            return null;
        }
    }

    private static Queue<PadStep>? _TryRead(string path, Func<string, uint> resolve, Action<string>? rejected)
    {
        try { return _ParseBatch(path, File.ReadAllLines(path), resolve, rejected); }
        catch (FileNotFoundException) { return null; }
        catch (IOException e) when (BitHelper.Mask(e.HResult, WIN32_CODE) is SHARING_VIOLATION or LOCK_VIOLATION)
        {
            return null;
        }
    }

    private static Queue<PadStep>? _ParseBatch(string path, string[] lines, Func<string, uint> resolve, Action<string>? rejected)
    {
        if (lines is [STOP]) return new();

        try
        {
            if (lines.Length == 0) throw new FormatException("Empty input batch.");

            return new(lines.Select(line => PadStep.Parse(line, resolve)));
        }
        catch (Exception ex) when (rejected != null && ex is FormatException or ArgumentException)
        {
            File.Move(path, string.Format(REJECTED_PATH, path, Guid.NewGuid()));
            rejected(ex.Message);
            return null;
        }
    }
}
