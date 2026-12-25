#if BOOM_PORTABLE
using System.Diagnostics;

namespace Boom.Launcher;

internal sealed class MobileJob : IDisposable
{
    internal const string ANDROID = "--export-android", IOS = "--export-ios", PERSONALIZE = "--personalize-ios";
    internal const string DONE = "Exported ", SAVING = "Saving private files...";
    private const string VERIFIED = "Verified ", BUILDING = "Building mobile game...", VERIFYING = "Verifying image...";
    private readonly Process _process;
    private readonly string _scratch;
    private volatile string _stage = VERIFYING;
    private string? _result, _error;

    internal string Stage => _stage;
    internal MobileJob(Game game, GameFiles files, bool android)
    {
        var job = Guid.NewGuid();
        _scratch = LocalBuild.Scratch(game, job);
        var command = LocalBuild.Command(AppContext.BaseDirectory, LocalBuild.Host, game, files, job);
        command.ArgumentList[0] = android ? ANDROID : IOS;
        _process = new Process { StartInfo = command };
        _process.OutputDataReceived += _Read;
        _process.ErrorDataReceived += (_, line) => _error ??= line.Data;
        try
        {
            _process.Start();
            _process.BeginOutputReadLine();
            _process.BeginErrorReadLine();
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    private void _Read(object sender, DataReceivedEventArgs e)
    {
        if (e.Data is not { } line) return;

        if (line.StartsWith(VERIFIED, StringComparison.Ordinal)) _stage = BUILDING;
        if (line.StartsWith(LocalBuild.PART, StringComparison.Ordinal) || line == SAVING) _stage = line;
        if (!line.StartsWith(DONE, StringComparison.Ordinal)) return;

        _result = line;
    }

    internal bool Finished(out string? result)
    {
        result = null;
        if (!_process.HasExited) return false;

        _process.WaitForExit();
        result = _process.ExitCode == 0 ? _result : _error;
        return true;
    }

    public void Dispose()
    {
        try
        {
            if (!_process.HasExited)
            {
                _process.Kill(entireProcessTree: true);
                _process.WaitForExit();
            }

            if (Directory.Exists(_scratch)) Directory.Delete(_scratch, recursive: true);
        }
        catch (Exception ex) when (ex is InvalidOperationException or IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception)
        {
            Console.Error.WriteLine(ex.Message);
        }
        finally { _process.Dispose(); }
    }
}
#endif
