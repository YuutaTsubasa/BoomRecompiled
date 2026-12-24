using System.Diagnostics;
using System.Globalization;
using System.Text;
using Boom.Titles.Collections;

namespace Boom.Titles.Assets;

internal sealed class MovieStreams : IDisposable
{
    private const string UNIQUE_FORMAT = "N";
    private const int START = 0;
    private const char SPACE = ' ';
    private const string HEADER = "YUV4MPEG2";
    private const char WIDTH_TAG = 'W';
    private const char HEIGHT_TAG = 'H';
    private const char FPS_TAG = 'F';
    private const char SEPARATOR = ':';
    private const double MIN_FPS = 0;
    private const string FULL_RANGE = "XCOLORRANGE=FULL";
    private const int FIRST_BYTE = 0;
    private const string FRAME = "FRAME";
    private const string FRAME_PREFIX = "FRAME ";
    private const string HEADER_PREFIX = "YUV4MPEG2 ";
    private const int HEADER_LIMIT = 512, TAG_LENGTH = 1, CHROMA_DIVISOR = 2, MAX_SIDE = 8192;
    private readonly string _input;
    private Process? _video;
    private readonly int _binkFrames;
    private int _decoded;
    public int Width { get; }
    public int Height { get; }
    public int ChromaWidth => (Width + TAG_LENGTH) / CHROMA_DIVISOR;
    public int ChromaHeight => (Height + TAG_LENGTH) / CHROMA_DIVISOR;
    public double FrameSeconds { get; }
    public byte[] Pixels { get; }
    public bool FullRange { get; }

    public MovieStreams(DiscAsset asset)
    {
        _input = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString(UNIQUE_FORMAT) + Path.GetExtension(asset.Path));
        try
        {
            using (var file = File.Create(_input))
            {
                asset.Copy(file);
                const int FRAME_COUNT_OFFSET = 8;
                file.Position = FRAME_COUNT_OFFSET;
                using var reader = new BinaryReader(file, Encoding.UTF8, leaveOpen: true);
                _binkFrames = reader.ReadInt32();
                if (_binkFrames <= START)
                    throw new InvalidDataException("Invalid Bink frame count.");
            }

            _video = MediaConvert.OpenBink(_input);
            var header = _Line(_video.StandardOutput.BaseStream)?.Split(SPACE) ?? [];
            if (header.FirstOrDefault() != HEADER)
                throw new InvalidDataException("Missing video header");

            Width = Number(WIDTH_TAG);
            Height = Number(HEIGHT_TAG);
            var fps = header.Single(s => s.StartsWith(FPS_TAG))[TAG_LENGTH..].Split(SEPARATOR);
            FrameSeconds = (double)int.Parse(fps.Last(), CultureInfo.InvariantCulture) / int.Parse(fps.First(), CultureInfo.InvariantCulture);
            if (Width <= START || Width > MAX_SIDE || Height <= START || Height > MAX_SIDE || !(FrameSeconds > MIN_FPS && double.IsFinite(FrameSeconds)))
                throw new InvalidDataException("Invalid video dimensions or frame rate");

            FullRange = header.Contains(FULL_RANGE, StringComparer.Ordinal);
            Pixels = new byte[checked(Width * Height + CHROMA_DIVISOR * ChromaWidth * ChromaHeight)];
            int Number(char key) => int.Parse(header.Single(s => s.StartsWith(key))[TAG_LENGTH..], CultureInfo.InvariantCulture);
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
            if (_video.ExitCode != FIRST_BYTE)
                throw new InvalidDataException("Movie decoder failed");

            if (_binkFrames > START && _decoded != _binkFrames)
                throw new InvalidDataException($"Bink file declares {_binkFrames} frames but the decoder produced {_decoded}.");

            return false;
        }

        if (marker != FRAME && !marker.StartsWith(FRAME_PREFIX, StringComparison.Ordinal))
            throw new InvalidDataException("Invalid video frame marker");

        stream.ReadExactly(Pixels);
        _decoded++;
        return true;
    }

    public void LoopBink()
    {
        _Stop();
        _decoded = FIRST_BYTE;
        _video = MediaConvert.OpenBink(_input);
        if (_Line(_video.StandardOutput.BaseStream)?.StartsWith(HEADER_PREFIX, StringComparison.Ordinal) != true)
            throw new InvalidDataException("Invalid looping movie header.");
    }

    private static string? _Line(Stream input)
    {
        const int NEWLINE = 10;
        var line = new List<byte>();
        Sequence.Repeat(HEADER_LIMIT, () =>
        {
            var value = input.ReadByte();
            if (value < START || value == NEWLINE)
                return false;

            if (line.Count == HEADER_LIMIT)
                throw new InvalidDataException("Movie header is too long");

            line.Add((byte)value);
            return true;
        });
        return line.Count == FIRST_BYTE ? null : Encoding.ASCII.GetString(line.ToArray());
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
