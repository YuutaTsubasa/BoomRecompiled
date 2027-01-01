using Boom.Cli;
using Boom.Compiler;

namespace Boom.Launcher;

internal static class MobilePreparation
{
    private const string SOURCE = "gen", OUTPUT = "gen/bin/Release/net11.0", DLL = ".dll";
    private const string CODE = "code.bin", HEADER = "exheader.bin", PROGRAM = "code/WiiULauncher.rpx";
    private const string CHECK = "Checking the game...", TRANSLATE = "Preparing game code...";
    private const string BUILD = "Compiling locally. This can take several minutes.";
    private const string INVALID = "Unexpected game assembly.";
    private const string PART = "Compiling part {0} of {1}...";

    internal static void Prepare(string id, string directory, Action<string> progress, CancellationToken cancellation)
    {
        var game = Game.All.Single(title => title.Id == id);
        cancellation.ThrowIfCancellationRequested();
        progress(CHECK);
        var files = MobileHost.Imported(directory, game);
        files.Validate(game);
        cancellation.ThrowIfCancellationRequested();
        var scratch = Path.Combine(directory, Guid.NewGuid().ToString());
        try
        {
            progress(TRANSLATE);
            var assembly = GamePreparation.Emit(id, files.Image, files.DiscKey, files.CommonKey, scratch,
                mobile: true, version: files.Version);
            if (assembly != game.Assembly) throw new InvalidDataException(INVALID);

            cancellation.ThrowIfCancellationRequested();
            GC.Collect();
            progress(BUILD);
            var output = Path.Combine(directory, OUTPUT);
            GameCompiler.Compile(Path.Combine(scratch, SOURCE), output, assembly, (part, total) =>
            {
                cancellation.ThrowIfCancellationRequested();
                progress(string.Format(PART, part, total));
            }, mobile: true, cancellation: cancellation);
            cancellation.ThrowIfCancellationRequested();
            if (!Library.PortableAssembly(Path.Combine(output, assembly + DLL), assembly))
                throw new InvalidDataException(INVALID);

            void Move(string relative)
            {
                var destination = Path.Combine(directory, relative);
                Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
                File.Move(Path.Combine(scratch, relative), destination);
            }

            if (game.WiiU) Move(PROGRAM);
            else
            {
                Move(CODE);
                Move(HEADER);
            }
        }
        finally
        {
            GC.Collect();
            if (Directory.Exists(scratch)) Directory.Delete(scratch, recursive: true);
        }
    }
}
