using System.Diagnostics;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using Foundation;
using static SDL.SDL3;

namespace Boom.Launcher;

#if !BOOM_IOS_PREVIEW
[AttributeUsage(AttributeTargets.Assembly, AllowMultiple = true)]
internal sealed class GameFingerprintAttribute(string name, string digest) : Attribute
{
    internal string Name => name;
    internal string Digest => digest;
}

#endif

internal static partial class IosHost
{
    private const string ARGUMENTS = "Boom.GameArguments";
    private const int SUCCESS = 0, FAILURE = 1;

    private const string LIBRARY = "Library", SUPPORT = "Application Support", FOLDER = "Boom";
    private const string START_FAILED = "Game failed to start. Check your local import.";
    private const string LOCAL_FAILED = "Game verification failed. Import your ROM again.";
    private const string STOPPED = "Game stopped with an error.";
#if BOOM_IOS_PREVIEW
    private const string UNTRUSTED = "Personalize the IPA with your local build and sign it again.";
#else
    private const string UNTRUSTED = "Rebuild the app with your local game fingerprint.";
#endif
    private static readonly byte[] EXECUTABLE = "BoomRecompiled\0"u8.ToArray();

    internal static unsafe int Main()
    {
        const int argumentCount = 1, noData = 0;
        const string sdl = "SDL3", binary = "Frameworks/SDL3.framework/SDL3";
        var handle = NativeLibrary.Load(Path.Combine(AppContext.BaseDirectory, binary));
        NativeLibrary.SetDllImportResolver(typeof(SDL.SDL3).Assembly,
            (library, _, _) => library == sdl ? handle : nint.Zero);
        fixed (byte* name = EXECUTABLE)
        {
            byte** argv = stackalloc byte*[] { name, null };
            return SDL_RunApp(argumentCount, argv, &_Run, noData);
        }
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static unsafe int _Run(int argc, byte** argv)
    {
        try
        {
            var root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                LIBRARY, SUPPORT, FOLDER);
            _PrivateDirectory(root);
            _PrivateDirectory(Path.Combine(MobileHost.IosDocuments!, FOLDER));
            IosImport.Initialize(root);
            Directory.SetCurrentDirectory(root);
            return _RunPicker(root);
        }
        catch (Exception error)
        {
            Console.Error.WriteLine(error);
            return FAILURE;
        }
    }

    private static void _PrivateDirectory(string path)
    {
        var folder = Directory.CreateDirectory(path);
        var error = NSFileManager.SetSkipBackupAttribute(folder.FullName, true);
        if (error != null) throw new IOException(error.LocalizedDescription);
    }

    static partial void _SmokeTest(ref int? status);

    private static int _RunPicker(string root)
    {
        var status = FAILURE;
        EventPump.RunUntil(() =>
        {
            int? probe = null;
            _SmokeTest(ref probe);
            status = probe ?? Program.Main([]);
            if (Program.PendingGame is not { } game) return true;

            try { _Play(game); }
            catch (Exception error)
            {
                Console.Error.WriteLine(error);
                Program.SessionMessage = START_FAILED;
            }
            finally
            {
                AppContext.SetData(ARGUMENTS, null);
                Directory.SetCurrentDirectory(root);
            }

            return false;
        });
        return status;
    }

    private static void _Play(ProcessStartInfo game)
    {
        var name = Path.GetFileNameWithoutExtension(game.FileName);
        var title = Game.All.SingleOrDefault(item => item.Assembly == name);
        if (title != null && IosImport.Digest(title, game.FileName) is { } local)
        {
            if (!_Invoke(game, local)) Program.SessionMessage = LOCAL_FAILED;

            return;
        }

#if BOOM_IOS_PREVIEW
        var digest = title == null ? null : PreviewTrust.Digest(title.Id);
#else
        var digest = typeof(IosHost).Assembly.GetCustomAttributes<GameFingerprintAttribute>()
            .SingleOrDefault(attribute => attribute.Name == name)?.Digest;
#endif
        if (!string.IsNullOrEmpty(digest) && _Invoke(game, digest)) return;

        Program.SessionMessage = UNTRUSTED;
    }

    private static bool _Invoke(ProcessStartInfo game, string digest)
    {
        var bytes = File.ReadAllBytes(game.FileName);
        if (!Convert.ToHexString(SHA256.HashData(bytes)).Equals(digest, StringComparison.OrdinalIgnoreCase))
            return false;

        Program.GameUsed = true;
        Directory.SetCurrentDirectory(game.WorkingDirectory);
        var args = game.ArgumentList.ToArray();
        AppContext.SetData(ARGUMENTS, args);
        var entry = Assembly.Load(bytes).EntryPoint ?? throw new MissingMethodException();
        if (entry.Invoke(null, [args]) is int code && code != SUCCESS)
            Program.SessionMessage = STOPPED;

        return true;
    }
}
