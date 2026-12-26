using System.Security.Cryptography;

namespace Boom.Launcher;

internal sealed class KeyImport(string folder) : IDisposable
{
    private const int SIZE = 16, DIGITS = SIZE * 2, UNBUFFERED = 0;
    private const string EXTENSION = ".key";
    private const UnixFileMode OWNER_READ_WRITE = (UnixFileMode)0b110_000_000;
    private static readonly byte[] WHITESPACE = " \r\n\t"u8.ToArray();
    private readonly List<string> _pending = [];

    internal static bool Binary(string? path) => File.Exists(path) && new FileInfo(path).Length == SIZE;

    internal string? Paste(ReadOnlySpan<byte> text)
    {
        Span<byte> digits = stackalloc byte[DIGITS];
        Span<byte> key = stackalloc byte[SIZE];
        try
        {
            if (!_CollectDigits(text.Trim(WHITESPACE), digits) ||
                Convert.FromHexString(digits, key, out _, out _) != System.Buffers.OperationStatus.Done)
                return null;

            return _Save(key);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(digits);
            CryptographicOperations.ZeroMemory(key);
        }
    }

    private static bool _CollectDigits(ReadOnlySpan<byte> text, Span<byte> remaining)
    {
        if (text.Length == remaining.Length) return text.TryCopyTo(remaining);

        if (text.Length < remaining.Length || remaining.IsEmpty) return false;

        var end = text.IndexOfAny(WHITESPACE);
        return end > 0 && text[..end].TryCopyTo(remaining) &&
            _CollectDigits(text[end..].TrimStart(WHITESPACE), remaining[end..]);
    }

    private string _Save(ReadOnlySpan<byte> key)
    {
        Directory.CreateDirectory(folder);
        var path = Path.Combine(folder, Guid.NewGuid() + EXTENSION);
        var options = new FileStreamOptions { Mode = FileMode.CreateNew, Access = FileAccess.Write, BufferSize = UNBUFFERED };
        if (!OperatingSystem.IsWindows()) options.UnixCreateMode = OWNER_READ_WRITE;

        using var file = new FileStream(path, options);
        _pending.Add(path);
        file.Write(key);
        return path;
    }

    internal void Keep() => _pending.Clear();

    public void Dispose() => Discard();

    internal void Discard()
    {
        _pending.ForEach(path =>
        {
            try { File.Delete(path); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Console.Error.WriteLine("Could not remove a temporary key. Check the private launcher keys folder.");
            }
        });
        _pending.Clear();
    }
}
