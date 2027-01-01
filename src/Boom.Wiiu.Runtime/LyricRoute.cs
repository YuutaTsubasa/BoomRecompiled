namespace Boom.Wiiu;

internal sealed class LyricRoute
{
    private const string LEVELS = "/content/sonic_crytek/levels/", STREAM = ".wiiu.stream";
    private const string MOVIES = "/content/sonic_crytek/movies/", ESCAPE = MOVIES + "l09-04.bk2";
    private const string TITLE = MOVIES + "ui/start_press_a_view_bg.bk2";
    private const string CLOUD = LEVELS + "level09_cloudcity" + STREAM;
    private const string PLANT = LEVELS + "level06_oceanwaterfall" + STREAM, SUB = LEVELS + "vehicle_06-su" + STREAM;
    private const int OCEAN = 25, SKY = 29, SPEED = 11;
    private const StringComparison MATCH = StringComparison.OrdinalIgnoreCase;
    private static readonly Dictionary<string, string> ROADS = new(StringComparer.OrdinalIgnoreCase)
    {
        [LEVELS + "road_h1-r2" + STREAM] = LEVELS + "level02_ancientfactorypresent_a" + STREAM,
        [LEVELS + "road_h1-r4" + STREAM] = LEVELS + "level04_lyricsdigsite" + STREAM,
        [LEVELS + "road_h2-r5" + STREAM] = LEVELS + "level05_sunkenruins" + STREAM,
        [LEVELS + "road_h2-r7" + STREAM] = LEVELS + "level07_mysteryisland" + STREAM
    };
    private string _level = string.Empty;

    internal void Opened(string path, Action<int> earn)
    {
        if (path.Equals(TITLE, MATCH)) _level = string.Empty;
        if (_level.Equals(CLOUD, MATCH) && path.Equals(ESCAPE, MATCH))
        {
            earn(SKY);
            _level = string.Empty;
        }

        if (!path.StartsWith(LEVELS, MATCH) || !path.EndsWith(STREAM, MATCH)) return;

        if (_level.Equals(PLANT, MATCH) && path.Equals(SUB, MATCH)) earn(OCEAN);
        if (ROADS.TryGetValue(_level, out var destination) && path.Equals(destination, MATCH)) earn(SPEED);
        _level = path;
    }
}
