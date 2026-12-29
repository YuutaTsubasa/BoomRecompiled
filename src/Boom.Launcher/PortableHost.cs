#if BOOM_DESKTOP
using System.Reflection;
using Boom.Cli;
using Boom.Compiler;
using Boom.Formats.Wiiu;

namespace Boom.Launcher;

internal static class PortableHost
{
    private const int FAILURE = 1, SUCCESS = 0, GAME_ID = 1, GAME_ARGUMENTS = 2;
    private const string GENERATED = "gen", BIN = "bin", LOCK = ".import.lock", SOURCE = "--wux";
    private const string INCOMPLETE = ".incomplete-", INVALID = "Unexpected game assembly.";
    private const string CARD_SOURCE = "--cci";

    internal static bool Handles(string? option) =>
        option is LocalBuild.PREPARE or LocalBuild.RUN ||
        LocalBuild.Portable && option is MobileJob.ANDROID or MobileJob.IOS or MobileJob.PERSONALIZE;

    internal static int Run(Library library, string[] args)
    {
        try
        {
            if (args.Length == GAME_ARGUMENTS && args[0] == MobileJob.PERSONALIZE)
            {
                Console.WriteLine(Personalize(args[GAME_ID]));
                return SUCCESS;
            }

            if (args.Length <= GAME_ARGUMENTS) return FAILURE;

            var game = Game.All.Single(g => g.Id == args[GAME_ID]);
            if (args[0] != LocalBuild.RUN) return _Prepare(library, game, args[GAME_ARGUMENTS..], args[0]);

            var index = Array.IndexOf(args, game.WiiU ? SOURCE : CARD_SOURCE) + 1;
            if (index <= GAME_ARGUMENTS || index >= args.Length) return FAILURE;

            var files = game.WiiU ? GameFiles.ForWorker(args[index]) : new GameFiles(args[index]);
            var version = files.UpdateFolder == null ? WiiUContent.BASE_VERSION : WiiUContent.PATCH_VERSION;
            if (!game.WiiU || WiiUContent.IsUnpacked(args[index]))
            {
                files.Validate(game);
                version = files.Version;
            }

            if (!LocalBuild.CanPrepare(game, version)) return FAILURE;

            var path = library.GameAssembly(game, version);
            var entry = Assembly.LoadFrom(path).EntryPoint ?? throw new InvalidDataException(INVALID);
            return entry.CreateDelegate<Func<string[], int>>()(args[GAME_ARGUMENTS..]);
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine(ex.Message);
            return FAILURE;
        }
    }

    private const string WORK = "__work__", TRUST = "ios-trust", PIN = ".sha256";
    private const string ANDROID_DIR = "android-export", IOS_DIR = "ios-import/Boom", DLL = ".dll";
    private const string RPX = "code/WiiULauncher.rpx", CODE = "code.bin", HEADER = "exheader.bin";
    private const string NEED_IMPORT = "Export at least one game for iOS first.";
    private static string Work => Path.Combine(AppContext.BaseDirectory, WORK);

    internal static string Personalize(string ipa)
    {
        var ids = Game.All.Select(game => game.Id).Where(id => File.Exists(Path.Combine(Work, TRUST, id + PIN))).ToArray();
        if (ids.Length == 0) throw new InvalidOperationException(NEED_IMPORT);

        IosTransfer.Personalize(Work, ipa, ids);
        return MobileJob.DONE + Path.Combine(Work, IosTransfer.OUTPUT);
    }

    private static int _Export(Game game, string scratch, string target, GameFiles files)
    {
        var dll = Path.Combine(scratch, BIN, game.Assembly + DLL);
        string[] paths = game.WiiU
            ? [files.Image, files.DiscKey!, files.CommonKey!, Path.Combine(scratch, RPX), dll]
            : [files.Image, Path.Combine(scratch, CODE), Path.Combine(scratch, HEADER), dll];
        Console.WriteLine(MobileJob.SAVING);
        if (target == MobileJob.ANDROID)
        {
            var dir = Directory.CreateDirectory(Path.Combine(Work, ANDROID_DIR));
            var path = Path.Combine(dir.FullName, game.Id + AndroidExport.SUFFIX);
            var code = AndroidExport.Save(path, game, paths);
            Console.WriteLine($"{MobileJob.DONE}{path}   Verification code   {code}");
        }
        else
        {
            IosTransfer.Prepare(Work, game.Id, paths);
            Console.WriteLine(MobileJob.DONE + Path.Combine(Work, IOS_DIR, game.Id));
        }

        return SUCCESS;
    }

    private static GameFiles _Inputs(Game game, string[] args, bool mobile)
    {
        const int discArgs = 4, cardArgs = 2, image = 1, disc = 2, common = 3;
        const string invalid = "Check the selected game source and key arguments.";
        var needsKeys = game.WiiU && !WiiUContent.IsUnpacked(args[image]);
        if (args.Length != (needsKeys ? discArgs : cardArgs)) throw new InvalidDataException(invalid);

        if (needsKeys && mobile) return new GameFiles(args[image], args[disc], args[common]);

        var files = game.WiiU && !mobile
            ? GameFiles.ForWorker(args[image], needsKeys ? args[disc] : null, needsKeys ? args[common] : null)
            : new GameFiles(args[image]);
        if (!needsKeys || files.UpdateFolder != null) files.Validate(game);

        return files;
    }

    private static int _Prepare(Library library, Game game, string[] args, string target)
    {
        const int minimum = 2;
        if (args.Length < minimum || !Guid.TryParse(args[0], out var job)) return FAILURE;

        var mobile = target is MobileJob.ANDROID or MobileJob.IOS;
        var files = _Inputs(game, args, mobile);
        if (!LocalBuild.CanPrepare(game, files.Version)) return FAILURE;

        var cache = library.PreparedDirectory(game, files.Version);
        var parent = Directory.CreateDirectory(Path.GetDirectoryName(cache)!);
        using var lease = File.Open(Path.Combine(parent.FullName, LOCK), FileMode.OpenOrCreate, FileAccess.Write, FileShare.None);
        var scratch = library.Scratch(game, job);
        if (Directory.Exists(scratch)) return FAILURE;

        try
        {
            var name = GamePreparation.Emit(game.Id, files.Image, files.DiscKey, files.CommonKey, scratch, mobile,
                files.Version, files.UpdateSource);
            if (name != game.Assembly) throw new InvalidDataException(INVALID);

            var source = Path.Combine(scratch, GENERATED);
            GameCompiler.Compile(source, Path.Combine(scratch, BIN), name,
                (index, total) => Console.WriteLine($"{LocalBuild.PART}{index}/{total}"), mobile);
            Directory.Delete(source, recursive: true);
            if (mobile) return _Export(game, scratch, target, files);

            if (game.WiiU && files.Version == WiiUContent.BASE_VERSION)
                File.WriteAllText(Path.Combine(scratch, Library.KNUCKLES_MARKER), string.Empty);
            if (library.HasBuild(game, files.Version)) return SUCCESS;

            if (Directory.Exists(cache)) Directory.Move(cache, cache + INCOMPLETE + job);
            Directory.Move(scratch, cache);
            return SUCCESS;
        }
        finally
        {
            if (Directory.Exists(scratch)) Directory.Delete(scratch, recursive: true);
        }
    }
}
#endif
