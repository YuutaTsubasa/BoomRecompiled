using System.Diagnostics;

namespace Boom.Remake.Assets;

internal static class MediaConvert
{
    private const int SUCCESS = 0;
    private const string FFMPEG = "ffmpeg";

    public static Process OpenBink(string input)
    {
        var windows = OperatingSystem.IsWindows();
        var path = Path.Combine(AppContext.BaseDirectory, windows ? "boom-bink-video.exe" : "boom-bink-video");
        if (!System.IO.File.Exists(path))
            throw new FileNotFoundException(windows ? "Build the Bink 2 decoder with third_party/BoomTriedRemake/tools/setup-bink.ps1"
                : "Missing native boom-bink-video beside the player. On Linux run bash third_party/BoomTriedRemake/tools/bink-video/build.sh.");
        var info = new ProcessStartInfo(path) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true };
        info.ArgumentList.Add(input);
        return Process.Start(info) ?? throw new IOException("Cannot start Bink 2 video decoder");
    }

    public static byte[] Pcm(ReadOnlyMemory<byte> input, string demuxer)
        => _Pipe(input, ["-f", demuxer, "-i", "pipe:0", "-f", "s16le", "-c:a", "pcm_s16le", "pipe:1"]);

    public static SurfaceMap Atlas(CryEntry entry)
    {
        const int HEIGHT = 12, WIDTH = 16, PIXEL = 4;
        var data = entry.Decode();
        if (DdsAtlas.IsBgra(data))
            return DdsAtlas.Decode(data);

        var height = System.Buffers.Binary.BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(HEIGHT));
        var width = System.Buffers.Binary.BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(WIDTH));
        var pixels = _Pipe(data, ["-f", "dds_pipe", "-frame_size", data.Length.ToString(System.Globalization.CultureInfo.InvariantCulture),
            "-i", "pipe:0", "-frames:v", "1", "-pix_fmt", "rgba", "-f", "rawvideo", "pipe:1"]);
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
        if (process.ExitCode != SUCCESS || output.Length == default)
            throw new InvalidDataException($"FFmpeg conversion failed ({string.Join(' ', arguments)})");
        return output.ToArray();
    }

    private static ProcessStartInfo _Command(string[] args)
    {
        var info = new ProcessStartInfo(FFMPEG) { UseShellExecute = false, CreateNoWindow = true };
        Array.ForEach<string>(["-nostdin", "-v", "error", ..args], info.ArgumentList.Add);
        return info;
    }
}
