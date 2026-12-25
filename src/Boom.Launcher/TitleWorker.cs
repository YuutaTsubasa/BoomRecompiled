using System.Diagnostics;
using Boom.Titles;
using Boom.Wiiu;

namespace Boom.Launcher;

internal static class TitleWorker
{
    public const string Option = "--rol-title";

    public static ProcessStartInfo Start(ITitleSource files)
    {
        var exe = Environment.ProcessPath ?? throw new IOException("Missing launcher executable.");
        var info = new ProcessStartInfo(exe)
        {
            CreateNoWindow = true,
            UseShellExecute = false,
            RedirectStandardOutput = true
        };
#if !BOOM_PORTABLE
        if (Path.GetFileNameWithoutExtension(exe).Equals("dotnet", StringComparison.OrdinalIgnoreCase))
            info.ArgumentList.Add(typeof(TitleWorker).Assembly.Location);
#endif

        info.ArgumentList.Add(Option);
        info.ArgumentList.Add(files.Image);
        info.ArgumentList.Add(files.DiscKey!);
        info.ArgumentList.Add(files.CommonKey!);
        info.ArgumentList.Add("--checked-memory");
        return info;
    }

    public static int Run(Library library, string[] args)
    {
        if (args.Length != 5 || args[4] != "--checked-memory" || !Console.IsOutputRedirected) return 1;

        using var output = Console.OpenStandardOutput();
        Console.SetOut(Console.Error); // Guest logging must never be interleaved with PCM or IYUV.
        try
        {
            var files = new GameFiles(args[1], args[2], args[3]);
            var (assembly, rpx) = library.TitleBuild();
            var options = new RuntimeOptions
            {
                RpxPath = rpx, WuxPath = files.Image, DiscKeyPath = files.DiscKey, CommonKeyPath = files.CommonKey
            };
            using var video = Runtime.OpenTitle(options, assembly);
            LyricStream.Write(output, files, video.DecodeMusic, video.Width, video.Height, video.Rate, video.Divisor,
                pixels => video.ReadFrame(pixels));
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"RoL title: {ex.Message}");
            return 1;
        }
    }
}
