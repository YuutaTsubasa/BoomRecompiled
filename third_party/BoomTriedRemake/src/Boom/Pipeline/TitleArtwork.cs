namespace Boom.Remake.Assets;

internal static class TitleArtwork
{
    public static (SurfaceMap Logo, SurfaceMap Start) Lyric(GameDisc disc)
    {
        const string SOURCE = "/content/Sonic_Crytek/frontend.wiiu.stream";
        var archive = new Lazy<CryEntry[]>(() => CryStream.DefaultAssets(disc.Assets.Single(a => a.Path == SOURCE)).ToArray());
        SurfaceMap Atlas(string page)
        {
            var selector = "libs/ui/gfx/start_views_" + page + ".dds";
            return MediaConvert.Atlas(archive.Value.Single(e => e.Name == selector));
        }
        return (Atlas("i1"), Atlas("i5"));
    }
}
