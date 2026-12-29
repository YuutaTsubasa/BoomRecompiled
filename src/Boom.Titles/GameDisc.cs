using Boom.Formats;
using Boom.Formats.Ctr;
using Boom.Formats.Wiiu;

namespace Boom.Titles.Assets;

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
    internal SurfaceMap? ReadIcon() => GameIcon.Read(image as Ncsd, Assets);

    public DiscAsset Find(string path) =>
        Assets.Single(asset => asset.Path.Equals(path, StringComparison.OrdinalIgnoreCase));

    public static GameDisc Open(ITitleSource files, ModLibrary? mods = null)
    {
        if (!TitleScene.IsWiiU(files))
        {
            var card = new Ncsd(files.Image);
            try
            {
                var rom = card.OpenPartition(MAIN_PARTITION).OpenRomFs();
                return new(card, rom.Files.Select(f => new DiscAsset(f.Path, f.Size, output => rom.CopyTo(f, output))));
            }
            catch { card.Dispose(); throw; }
        }

        var content = WiiUContent.Open(files.Image, files.DiscKey, files.CommonKey, files.UpdateSource);
        try
        {
            if (mods != null) content = ModContent.Mount(content, mods, _ => { });
            return new(content, content.Files.Select(f => new DiscAsset(f.Path, f.Size, output => content.CopyTo(f, output))));
        }
        catch { content.Dispose(); throw; }
    }

    public void Dispose() => image.Dispose();
}
