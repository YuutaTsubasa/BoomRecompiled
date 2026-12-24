using Boom.Formats.Ctr;
using Boom.Formats.Wiiu;
using Boom.Launcher;

namespace Boom.Remake.Assets;

internal sealed class DiscAsset(string path, long bytes, Action<Stream> copy)
{
    public string Path => path;
    public long Bytes => bytes;
    public Action<Stream> Copy => copy;
}

internal sealed class GameDisc(IDisposable image, IEnumerable<DiscAsset> assets) : IDisposable
{
    private const int MAIN_PARTITION = 0;

    public DiscAsset[] Assets { get; } = assets.ToArray();

    public static GameDisc Open(GameFiles files)
    {
        if (files.DiscKey == null)
        {
            var card = new Ncsd(files.Image);
            try
            {
                var rom = card.OpenPartition(MAIN_PARTITION).OpenRomFs();
                return new(card, rom.Files.Select(f => new DiscAsset(f.Path, f.Size, output => rom.CopyTo(f, output))));
            }
            catch { card.Dispose(); throw; }
        }

        var wux = new WuxImage(files.Image);
        try
        {
            var disc = new WudDisc(wux, File.ReadAllBytes(files.DiscKey));
            var (fst, key) = disc.OpenGame(File.ReadAllBytes(files.CommonKey!));
            return new(wux, fst.Files.Select(f => new DiscAsset(f.Path, f.Size, output => disc.ReadFile(fst, f, key, output))));
        }
        catch { wux.Dispose(); throw; }
    }

    public void Dispose() => image.Dispose();
}
