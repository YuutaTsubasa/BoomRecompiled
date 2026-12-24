using System.Diagnostics;
using System.Globalization;
using System.Text;
using Boom.Remake.Collections;

namespace Boom.Remake.Assets;

internal sealed class MovieStreams : IDisposable
{
    private const int HEADER_LIMIT = 512, ONE = 1, TWO = 2, MAX_SIDE = 8192;
    private readonly string _input;
    private Process? _video;
    private readonly int _binkFrames;
    private int _decoded;
    public int Width { get; }
    public int Height { get; }
    public int ChromaWidth => (Width + ONE) / TWO;
    public int ChromaHeight => (Height + ONE) / TWO;
    public double FrameSeconds { get; }
    public byte[] Pixels { get; }
    public bool FullRange { get; }

    public MovieStreams(DiscAsset asset)
    {
        _input = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + Path.GetExtension(asset.Path));
        try
        {
            using (var file = File.Create(_input))
            {
                asset.Copy(file);
                const int FRAME_COUNT_OFFSET = 8;
                file.Position = FRAME_COUNT_OFFSET;
                using var reader = new BinaryReader(file, Encoding.UTF8, leaveOpen: true);
                _binkFrames = reader.ReadInt32();
                if (_binkFrames <= default(int))
                    throw new InvalidDataException("Invalid Bink frame count.");
            }
            _video = MediaConvert.OpenBink(_input);
            var header = _Line(_video.StandardOutput.BaseStream)?.Split(' ') ?? [];
            if (header.FirstOrDefault() != "YUV4MPEG2")
                throw new InvalidDataException("Missing video header");
            Width = Number('W');
            Height = Number('H');
            var fps = header.Single(s => s.StartsWith('F'))[ONE..].Split(':');
            FrameSeconds = (double)int.Parse(fps.Last(), CultureInfo.InvariantCulture) / int.Parse(fps.First(), CultureInfo.InvariantCulture);
            if (Width <= default(int) || Width > MAX_SIDE || Height <= default(int) || Height > MAX_SIDE || !(FrameSeconds > default(double) && double.IsFinite(FrameSeconds)))
                throw new InvalidDataException("Invalid video dimensions or frame rate");
            FullRange = header.Contains("XCOLORRANGE=FULL", StringComparer.Ordinal);
            Pixels = new byte[checked(Width * Height + TWO * ChromaWidth * ChromaHeight)];
            int Number(char key) => int.Parse(header.Single(s => s.StartsWith(key))[ONE..], CultureInfo.InvariantCulture);
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    public bool Frame()
    {
        var stream = _video!.StandardOutput.BaseStream;
        var marker = _Line(stream);
        if (marker == null)
        {
            _video.WaitForExit();
            if (_video.ExitCode != default)
                throw new InvalidDataException("Movie decoder failed");
            if (_binkFrames > default(int) && _decoded != _binkFrames)
                throw new InvalidDataException($"Bink file declares {_binkFrames} frames but the decoder produced {_decoded}.");
            return false;
        }
        if (marker != "FRAME" && !marker.StartsWith("FRAME ", StringComparison.Ordinal))
            throw new InvalidDataException("Invalid video frame marker");
        stream.ReadExactly(Pixels);
        _decoded++;
        return true;
    }

    public void LoopBink()
    {
        _Stop();
        _decoded = default;
        _video = MediaConvert.OpenBink(_input);
        if (_Line(_video.StandardOutput.BaseStream)?.StartsWith("YUV4MPEG2 ", StringComparison.Ordinal) != true)
            throw new InvalidDataException("Invalid looping movie header.");
    }

    private static string? _Line(Stream input)
    {
        const int NEWLINE = 10;
        var line = new List<byte>();
        Sequence.Repeat(() =>
        {
            var value = input.ReadByte();
            if (value < default(int) || value == NEWLINE)
                return false;
            if (line.Count == HEADER_LIMIT)
                throw new InvalidDataException("Movie header is too long");
            line.Add((byte)value);
            return true;
        });
        return line.Count == default ? null : Encoding.ASCII.GetString(line.ToArray());
    }

    public void Dispose()
    {
        try
        {
            _Stop();
        }
        finally
        {
            File.Delete(_input);
        }
    }

    private void _Stop()
    {
        var process = _video;
        _video = null;
        if (process == null)
            return;
        try
        {
            if (!process.HasExited)
                process.Kill();
            process.WaitForExit();
        }
        finally
        {
            process.Dispose();
        }
    }
}
