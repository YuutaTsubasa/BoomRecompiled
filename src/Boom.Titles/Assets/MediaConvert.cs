using System.Diagnostics;

namespace Boom.Titles.Assets;

internal static class MediaConvert
{
    private const string WINDOWS_HELPER = "boom-bink-video.exe";
    private const string UNIX_HELPER = "boom-bink-video";
    private const string FORMAT = "-f";
    private const string INPUT = "-i";
    private const string STDIN = "pipe:0";
    private const string SIGNED_SAMPLES = "s16le";
    private const string AUDIO_CODEC = "-c:a";
    private const string PCM_FORMAT = "pcm_s16le";
    private const string STDOUT = "pipe:1";
    private const string DDS_FORMAT = "dds_pipe";
    private const string FRAME_SIZE = "-frame_size";
    private const string FRAME_COUNT = "-frames:v";
    private const string SINGLE_FRAME = "1";
    private const string PIXEL_FORMAT = "-pix_fmt";
    private const string RGBA = "rgba";
    private const string RAW_VIDEO = "rawvideo";
    private const long START = 0;
    private const char SPACE = ' ';
    private const string NO_STDIN = "-nostdin";
    private const string VERBOSITY = "-v";
    private const string ERRORS = "error";
    private const int SUCCESS = 0;
    private const string FFMPEG = "ffmpeg";

    public static Process OpenBink(string input)
    {
        var windows = OperatingSystem.IsWindows();
        var path = Path.Combine(AppContext.BaseDirectory, windows ? WINDOWS_HELPER : UNIX_HELPER);
        if (!System.IO.File.Exists(path))
            throw new FileNotFoundException(windows ? "Build the Bink 2 decoder with tools/setup-bink.ps1"
                : "Missing native boom-bink-video beside the player. On Linux run bash tools/bink-video/build.sh.");

        var info = new ProcessStartInfo(path) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true };
        info.ArgumentList.Add(input);
        return Process.Start(info) ?? throw new IOException("Cannot start Bink 2 video decoder");
    }

    public static byte[] Pcm(ReadOnlyMemory<byte> input, string demuxer)
        => _Pipe(input, [FORMAT, demuxer, INPUT, STDIN, FORMAT, SIGNED_SAMPLES, AUDIO_CODEC, PCM_FORMAT, STDOUT]);

    public static SurfaceMap Atlas(CryEntry entry)
    {
        const int HEIGHT = 12, WIDTH = 16, PIXEL = 4;
        var data = entry.Decode();
        if (DdsAtlas.IsBgra(data))
            return DdsAtlas.Decode(data);

        var height = System.Buffers.Binary.BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(HEIGHT));
        var width = System.Buffers.Binary.BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(WIDTH));
        var pixels = _Pipe(data, [FORMAT, DDS_FORMAT, FRAME_SIZE, data.Length.ToString(System.Globalization.CultureInfo.InvariantCulture),
            INPUT, STDIN, FRAME_COUNT, SINGLE_FRAME, PIXEL_FORMAT, RGBA, FORMAT, RAW_VIDEO, STDOUT]);
        if (pixels.Length != checked(width * height * PIXEL))
            throw new InvalidDataException("Invalid title atlas dimensions.");

        return new(width, height, pixels);
    }

    private static byte[] _Pipe(ReadOnlyMemory<byte> input, string[] arguments)
    {
        var info = _Command(arguments);
        info.RedirectStandardInput = true;
        info.RedirectStandardOutput = true;
        using var process = Process.Start(info) ?? throw new IOException("Cannot start FFmpeg");
        using var output = new MemoryStream();
        var read = process.StandardOutput.BaseStream.CopyToAsync(output);
        try
        {
            process.StandardInput.BaseStream.Write(input.Span);
        }
        finally
        {
            process.StandardInput.Close();
            read.GetAwaiter().GetResult();
            process.WaitForExit();
        }

        if (process.ExitCode != SUCCESS || output.Length == START)
            throw new InvalidDataException($"FFmpeg conversion failed ({string.Join(SPACE, arguments)})");

        return output.ToArray();
    }

    private static ProcessStartInfo _Command(string[] args)
    {
        var info = new ProcessStartInfo(FFMPEG) { UseShellExecute = false, CreateNoWindow = true };
        Array.ForEach<string>([NO_STDIN, VERBOSITY, ERRORS, ..args], info.ArgumentList.Add);
        return info;
    }
}
