using System.Diagnostics;

namespace Boom.Titles.Assets;

internal sealed class MovieStreams : IDisposable
{
    private readonly Process _worker;
    private readonly CancellationTokenRegistration _registration;
    public int Width { get; }
    public int Height { get; }
    public int ChromaWidth => Width / LyricStream.CHROMA_SCALE;
    public int ChromaHeight => Height / LyricStream.CHROMA_SCALE;
    public double FrameSeconds { get; }
    public byte[] Pixels { get; }
    private readonly Lazy<TitleTheme?> _music;
    public TitleTheme? Music => _music.IsValueCreated ? _music.Value : null;

    public MovieStreams(ProcessStartInfo start, CancellationToken cancellation)
    {
        cancellation.ThrowIfCancellationRequested();
        _worker = Process.Start(start) ?? throw new IOException("Cannot start RoL title decoder.");
        _registration = cancellation.Register(_Stop);
        try
        {
            var stream = _worker.StandardOutput.BaseStream;
            (Width, Height, FrameSeconds, Pixels) = LyricStream.ReadHeader(stream);
            _music = new(() => LyricStream.ReadMusic(stream) is { } music ? new TitleTheme(music) : null);
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    public void Frame()
    {
        _ = _music.Value;
        _worker.StandardOutput.BaseStream.ReadExactly(Pixels);
    }

    private void _Stop()
    {
        try { if (!_worker.HasExited) _worker.Kill(); }
        catch (InvalidOperationException) { }
    }

    public void Dispose()
    {
        _registration.Dispose();
        _Stop();
        _worker.WaitForExit();
        _worker.Dispose();
    }
}
