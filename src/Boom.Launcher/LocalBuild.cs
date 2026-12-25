using System.ComponentModel;
using System.Diagnostics;

namespace Boom.Launcher;

// Only an explicit file selection or Prepare action may start a desktop build.
// Never execute scripts found by walking parents of a user's working directory.
internal sealed class LocalBuild : IDisposable
{
    private const string SCRIPT = "build-game.ps1", SCRIPTS = "scripts", START = "START-HERE.txt";
    private const string POWERSHELL = "pwsh.exe", PATH = "PATH";
    private const string TOOLS = "Install PowerShell 7 and the .NET 11 SDK, then retry.";
    private const string FAILED = "Build failed. Check the .NET 11 SDK and follow START-HERE.txt to retry.";
    private const string IMAGE = "Check the US image format and version, then choose the file again.";
    private const string MANUAL = "Build this game first. See the local game instructions.";
    private const string VERIFIED = "Verified ", MISMATCH = "SHA-256 mismatch", SIZE = "Unexpected image size";
    private Process? _process;
    private volatile bool _verified;
    private volatile bool _invalidImage;
    public int? Index { get; private set; }
    public string Stage => _verified ? "Building" : "Verifying";

    internal static bool Package(string root) =>
        File.Exists(Path.Combine(root, START)) && File.Exists(Path.Combine(root, SCRIPTS, SCRIPT));

    internal static bool Available => OperatingSystem.IsWindows() && Package(AppContext.BaseDirectory);

    internal static ProcessStartInfo Command(string root, string shell, Game game, GameFiles files)
    {
        var info = new ProcessStartInfo(shell)
        {
            WorkingDirectory = root,
            UseShellExecute = false,
            RedirectStandardError = true,
            RedirectStandardOutput = true,
            CreateNoWindow = true
        };
        string[] args = ["-NoProfile", "-NonInteractive", "-File", Path.Combine(root, SCRIPTS, SCRIPT),
            "-Game", game.Id, "-Image", files.Image];
        Array.ForEach(args, info.ArgumentList.Add);
        if (game.WiiU)
        {
            info.ArgumentList.Add("-DiscKey");
            info.ArgumentList.Add(files.DiscKey!);
            info.ArgumentList.Add("-CommonKey");
            info.ArgumentList.Add(files.CommonKey!);
        }
        return info;
    }

    public void Start(int index, GameFiles files)
    {
        if (_process != null) throw new InvalidOperationException("Wait for the current build to finish.");
        if (!Available) throw new InvalidOperationException(MANUAL);

        var shell = Environment.GetEnvironmentVariable(PATH)?.Split(Path.PathSeparator)
            .Where(Path.IsPathFullyQualified).Select(dir => Path.Combine(dir, POWERSHELL)).FirstOrDefault(File.Exists)
            ?? throw new InvalidOperationException(TOOLS);
        _verified = _invalidImage = false;
        var process = new Process { StartInfo = Command(AppContext.BaseDirectory, shell, Game.All[index], files) };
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
            throw new InvalidOperationException(TOOLS, ex);
        }
    }

    private void _Read(object sender, DataReceivedEventArgs args)
    {
        if (args.Data is not { } line) return;
        if (line.StartsWith(VERIFIED, StringComparison.Ordinal)) _verified = true;
        if (line.Contains(MISMATCH) || line.Contains(SIZE)) _invalidImage = true;
    }

    public bool Finished(out string? error)
    {
        error = null;
        if (_process is not { HasExited: true }) return false;

        _process.WaitForExit(); // Drain asynchronous output before evaluating the result.
        if (_process.ExitCode != 0) error = _invalidImage ? IMAGE : FAILED;
        Dispose();
        return true;
    }

    public void Dispose()
    {
        if (_process == null) return;
        try
        {
            if (!_process.HasExited) _process.Kill(entireProcessTree: true);
        }
        catch (Exception ex) when (ex is InvalidOperationException or Win32Exception)
        {
            Console.Error.WriteLine(ex.Message);
        }
        finally
        {
            _process.Dispose();
            _process = null;
            Index = null;
        }
    }
}
