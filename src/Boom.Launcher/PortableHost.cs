#if BOOM_PORTABLE
using System.Reflection;
using Boom.Cli;
using Boom.Compiler;

namespace Boom.Launcher;

internal static class PortableHost
{
    private const int FAILURE = 1, SUCCESS = 0, GAME_ID = 1, GAME_ARGUMENTS = 2;
    private const string GENERATED = "gen", BIN = "bin", LOCK = ".import.lock";
    private const string INCOMPLETE = ".incomplete-", INVALID = "Unexpected game assembly.";

    internal static int Run(Library library, string[] args)
    {
        try
        {
            if (args.Length <= GAME_ARGUMENTS) return FAILURE;

            var game = Game.All.Single(g => g.Id == args[GAME_ID]);
            if (args[0] == LocalBuild.PREPARE) return _Prepare(library, game, args[GAME_ARGUMENTS..]);

            var path = library.GameAssembly(game);
            var entry = Assembly.LoadFrom(path).EntryPoint ?? throw new InvalidDataException(INVALID);
            return entry.CreateDelegate<Func<string[], int>>()(args[GAME_ARGUMENTS..]);
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine(ex.Message);
            return FAILURE;
        }
    }

    private static int _Prepare(Library library, Game game, string[] args)
    {
        const int discArgs = 4, cardArgs = 2, image = 1, disc = 2, common = 3;
        if (args.Length != (game.WiiU ? discArgs : cardArgs) || !Guid.TryParse(args[0], out var job)) return FAILURE;

        var cache = library.BuildDirectory(game);
        var parent = Directory.CreateDirectory(Path.GetDirectoryName(cache)!);
        using var lease = File.Open(Path.Combine(parent.FullName, LOCK), FileMode.OpenOrCreate, FileAccess.Write, FileShare.None);
        var scratch = LocalBuild.Scratch(game, job);
        if (Directory.Exists(scratch)) return FAILURE;

        try
        {
            var name = GamePreparation.Emit(game.Id, args[image], game.WiiU ? args[disc] : null,
                game.WiiU ? args[common] : null, scratch);
            if (name != game.Assembly) throw new InvalidDataException(INVALID);

            var source = Path.Combine(scratch, GENERATED);
            GameCompiler.Compile(source, Path.Combine(scratch, BIN), name,
                (index, total) => Console.WriteLine($"{LocalBuild.PART}{index}/{total}"));
            Directory.Delete(source, recursive: true);
            if (library.HasBuild(game)) return SUCCESS;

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
