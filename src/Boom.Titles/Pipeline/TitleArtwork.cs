namespace Boom.Titles.Assets;

internal static class TitleArtwork
{
    private const string ATLAS_PREFIX = "libs/ui/gfx/start_views_";
    private const string EXTENSION = ".dds";
    private const string MAIN_PAGE = "i1";
    private const string SECOND_PAGE = "i5";
    public static (SurfaceMap Logo, SurfaceMap Start) Lyric(GameDisc disc)
    {
        const string SOURCE = "/content/Sonic_Crytek/frontend.wiiu.stream";
        var archive = new Lazy<CryEntry[]>(() => CryStream.DefaultAssets(disc.Assets.Single(a => a.Path == SOURCE)).ToArray());
        SurfaceMap Atlas(string page)
        {
            var selector = ATLAS_PREFIX + page + EXTENSION;
            return DdsAtlas.Decode(archive.Value.Single(e => e.Name == selector).Decode());
        }

        return (Atlas(MAIN_PAGE), Atlas(SECOND_PAGE));
    }
}
