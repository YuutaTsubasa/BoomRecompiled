using System.Diagnostics;

namespace Boom.Titles.Assets;

internal sealed class MovieStreams : IDisposable
{
    private readonly Process _worker;
    private readonly CancellationTokenRegistration _registration;
    public int Width { get; }
    public int Height { get; }
    public int ChromaWidth => Width / 2;
    public int ChromaHeight => Height / 2;
    public double FrameSeconds { get; }
    public byte[] Pixels { get; }
    public TitleTheme? Music { get; }

    public MovieStreams(ProcessStartInfo start, CancellationToken cancellation)
    {
        cancellation.ThrowIfCancellationRequested();
        _worker = Process.Start(start) ?? throw new IOException("Cannot start RoL title decoder.");
        _registration = cancellation.Register(_Stop);
        try
        {
            var header = LyricStream.ReadHeader(_worker.StandardOutput.BaseStream);
            (Width, Height, FrameSeconds) = (header.Width, header.Height, header.FrameSeconds);
            Music = header.Music is { } music ? new TitleTheme(music) : null;
            Pixels = new byte[checked(Width * Height * 3 / 2)];
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    public void Frame() => _worker.StandardOutput.BaseStream.ReadExactly(Pixels);

    private void _Stop()
    {
        try { if (!_worker.HasExited) _worker.Kill(); }
        catch (InvalidOperationException) { } // Worker exited between the check and Kill.
    }

    public void Dispose()
    {
        _registration.Dispose();
        _Stop();
        _worker.WaitForExit();
        _worker.Dispose();
    }
}
