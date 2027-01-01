using System.ComponentModel;
using System.Diagnostics;

namespace Boom.Launcher;

internal sealed class LocalBuild : IDisposable
{
    private const string SCRIPT = "build-game.ps1", SCRIPTS = "scripts", START = "START-HERE.txt";
    internal const string PREPARE = "--prepare-local", RUN = "--run-local";
    private const string FIRE = "fi", CARD_CACHE = "portable-v1", FIRE_CACHE = "portable-v2", PPC_CACHE = "portable-v3";
    private const string START_FAILED = "Could not start game preparation. Extract the full ZIP to a writable folder.";
    private const string FAILED = "Preparation failed. Check free space and memory, then select Prepare.";
    private const string IMAGE = "Image verification failed. Select Change ROM and try a supported copy.";
    private const string MANUAL = "Build this game first with scripts/build-game.ps1, then select it again.";
    private const string VERIFIED = "Verified ", MISMATCH = "SHA-256 mismatch", SIZE = "Unexpected image size";
    private const string VERIFYING = "Verifying", BUILDING = "Building";
    private const string WORK = "__work__", PREFIX = ".import-";
    private const string COMPUTED = "BOOM_NO_COMPUTED_CALL", RETURN = "BOOM_AFTER_RETURN";
    private string? _scratch;
    private Process? _process;
    internal const string PART = "Part ";
    private volatile string _stage = VERIFYING;
    private volatile bool _invalidImage;
    public int? Index { get; private set; }
    public string Stage => _stage;

    internal static bool Package(string root) =>
        File.Exists(Path.Combine(root, START)) && File.Exists(Path.Combine(root, SCRIPTS, SCRIPT));

#if BOOM_PORTABLE
    internal static bool Portable => true;
#else
    internal static bool Portable => false;
#endif
    internal static bool CanPrepare(Game game) => !MobileHost.Active && (Portable || !game.WiiU);

    internal static string Cache(Game game) => game.WiiU
        ? PPC_CACHE
        : game.Id == FIRE
            ? FIRE_CACHE
            : CARD_CACHE;

    internal static string Host => Environment.ProcessPath ?? throw new InvalidOperationException(START_FAILED);

    internal static void AppendLauncher(ProcessStartInfo info)
    {
#if !BOOM_PORTABLE
        const string dotnet = "dotnet";
        if (!Path.GetFileNameWithoutExtension(info.FileName).Equals(dotnet, StringComparison.OrdinalIgnoreCase)) return;

        info.ArgumentList.Add(typeof(LocalBuild).Assembly.Location);
#endif
    }

    internal static string Scratch(Game game, Guid job, string? work = null) =>
        Path.Combine(work ?? Path.Combine(AppContext.BaseDirectory, WORK), game.Id, PREFIX + job);

    internal static ProcessStartInfo Command(string root, string host, Game game, GameFiles files, Guid job)
    {
        var info = new ProcessStartInfo(host)
        {
            WorkingDirectory = root,
            UseShellExecute = false,
            RedirectStandardError = true,
            RedirectStandardOutput = true,
            CreateNoWindow = true
        };
        info.Environment.Remove(COMPUTED);
        info.Environment.Remove(RETURN);
        AppendLauncher(info);
        string[] args = [PREPARE, game.Id, job.ToString(), files.Image];
        Array.ForEach(args, info.ArgumentList.Add);
        if (game.WiiU && !Formats.Wiiu.WiiUContent.IsUnpacked(files.Image))
        {
            info.ArgumentList.Add(files.DiscKey!);
            info.ArgumentList.Add(files.CommonKey!);
        }

        return info;
    }

    public void Start(Library library, int index, GameFiles files)
    {
        if (_process != null) throw new InvalidOperationException("Wait for the current build to finish.");

        if (!CanPrepare(Game.All[index])) throw new InvalidOperationException(MANUAL);

        var job = Guid.NewGuid();
        _scratch = library.Scratch(Game.All[index], job);
        _stage = VERIFYING;
        _invalidImage = false;
        var process = new Process { StartInfo = Command(AppContext.BaseDirectory, Host, Game.All[index], files, job) };
        process.OutputDataReceived += _Read;
        process.ErrorDataReceived += _Read;
        _process = process;
        try
        {
            process.Start();
            process.BeginOutputReadLine();
            process.BeginErrorReadLine();
            Index = index;
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or IOException)
        {
            Dispose();
            throw new InvalidOperationException(START_FAILED, ex);
        }
    }

    private void _Read(object sender, DataReceivedEventArgs args)
    {
        if (args.Data is not { } line) return;

        if (line.StartsWith(VERIFIED, StringComparison.Ordinal)) _stage = BUILDING;
        if (line.StartsWith(PART, StringComparison.Ordinal)) _stage = line;
        if (!line.Contains(MISMATCH) && !line.Contains(SIZE)) return;

        _invalidImage = true;
    }

    public bool Finished(out string? error)
    {
        error = null;
        if (_process is not { HasExited: true }) return false;

        _process.WaitForExit();
        if (_process.ExitCode != 0) error = _invalidImage ? IMAGE : FAILED;
        Dispose();
        return true;
    }

    public void Dispose()
    {
        if (_process == null) return;

        try
        {
            if (!_process.HasExited)
            {
                _process.Kill(entireProcessTree: true);
                _process.WaitForExit();
            }

            if (_scratch != null && Directory.Exists(_scratch)) Directory.Delete(_scratch, recursive: true);
        }
        catch (Exception ex) when (ex is InvalidOperationException or Win32Exception or IOException or UnauthorizedAccessException)
        {
            Console.Error.WriteLine(ex.Message);
        }
        finally
        {
            _process.Dispose();
            _process = null;
            _scratch = null;
            Index = null;
        }
    }
}
