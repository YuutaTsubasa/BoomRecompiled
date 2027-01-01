using Boom.Formats.Wiiu;

namespace Boom.Wiiu;

internal static partial class Fs
{
    private sealed class OpenFile : IDisposable
    {
        public FstFile? Disc;
        public LyricPortraits.Reader? Portraits;
        public FileStream? Host;
        public bool Written;
        public long Position;
        public long Size => Disc?.Size ?? Host!.Length;

        public void Dispose()
        {
            if (Host == null) return;

            var path = Host.Name;
            Host.Dispose();
            Launcher.LyricEvents.Closed(path, Written);
        }
    }
}
