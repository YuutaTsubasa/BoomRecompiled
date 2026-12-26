using System.Diagnostics;
using Boom.Titles;
using Boom.Wiiu;

namespace Boom.Launcher;

internal static class TitleWorker
{
    public const string OPTION = "--rol-title";
    private const string CHECKED = "--checked-memory", DOTNET = "dotnet";
    private const int SUCCESS = 0, FAILURE = 1;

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
        if (Path.GetFileNameWithoutExtension(exe).Equals(DOTNET, StringComparison.OrdinalIgnoreCase))
            info.ArgumentList.Add(typeof(TitleWorker).Assembly.Location);
#endif

        info.ArgumentList.Add(OPTION);
        info.ArgumentList.Add(files.Image);
        if (files.DiscKey != null)
        {
            info.ArgumentList.Add(files.DiscKey);
            info.ArgumentList.Add(files.CommonKey!);
        }

        info.ArgumentList.Add(CHECKED);
        return info;
    }

    public static int Run(Library library, string[] args)
    {
        const int discArgs = 5, localArgs = 3, image = 1, disc = 2, common = 3;
        if (args.Length is not (discArgs or localArgs) || args[^1] != CHECKED || !Console.IsOutputRedirected) return FAILURE;

        using var output = Console.OpenStandardOutput();
        Console.SetOut(Console.Error);
        try
        {
            var files = args.Length == discArgs ? new GameFiles(args[image], args[disc], args[common]) : new GameFiles(args[image]);
            if (args.Length == localArgs) files.Validate(Game.All.Single(game => game.WiiU));

            var (assembly, rpx) = library.TitleBuild(files.Version);
            var options = new RuntimeOptions
            {
                RpxPath = rpx, WuxPath = files.Image, DiscKeyPath = files.DiscKey, CommonKeyPath = files.CommonKey
            };
            using var video = Runtime.OpenTitle(options, assembly);
            LyricStream.Write(output, files, video.DecodeMusic, video.Width, video.Height, video.Rate, video.Divisor,
                pixels => video.ReadFrame(pixels));
            return SUCCESS;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"RoL title: {ex.Message}");
            return FAILURE;
        }
    }
}
