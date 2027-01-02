using Boom.Titles.Display;

namespace Boom.Titles.Assets;

internal static class HandheldAwardArt
{
    private readonly record struct Tile(string Key, int X, int Y, int Width, int Height, bool Round = false);
    private readonly record struct Collectible(uint Id, int X, int Y, int Size);
    private readonly record struct Page(uint Id, int Width, int Height, Tile[] Tiles);
    private readonly record struct Archive(string Path, Page[] Pages);

    private const int START = 0, MAX_ARCHIVE = 24 * 1024 * 1024;
    private const string LEVELS = "/Levels/", COMBINED = "/All_Combined.asan.cooked";
    private static readonly Archive CRYSTAL = new("Frontend/Map" + COMBINED,
    [
        new(0x34f6f5e8, 512, 256, [new(TitleScene.AwardPictures.BACKDROP, 0, 0, 512, 256)]),
        new(0x12920b22, 256, 256,
        [
            new("Enemy", 0, 0, 32, 32), new("Shard", 64, 0, 64, 64), new("Blueprint", 128, 0, 64, 64),
            new("Token", 192, 0, 64, 64), new("Badge", 21, 64, 87, 64), new("Amy", 129, 65, 62, 62, true),
            new("MetalSonic", 193, 65, 62, 62, true), new("Sonic", 1, 129, 62, 62, true),
            new("Sticks", 65, 129, 62, 62, true), new("Shadow", 129, 129, 62, 62, true),
            new("Flag", 192, 128, 64, 32), new("SeaFox", 192, 160, 64, 32), new("Toy", 160, 192, 32, 32),
            new("Ring", 0, 192, 32, 32),
            new("Tails", 192, 192, 32, 32, true), new("Knuckles", 192, 224, 32, 32, true),
            new("Clock", 64, 224, 32, 32)
        ]),
        new(0xd5510c6d, 128, 128, [new("Enerbeam", 7, 7, 114, 114, true)]),
        new(0xf04330ee, 512, 256,
        [
            new("Island1", 46, 14, 100, 100, true), new("Island2", 205, 14, 100, 100, true),
            new("Island3", 375, 14, 100, 100, true), new("Island4", 45, 142, 100, 100, true),
            new("Island5", 206, 142, 100, 100, true), new("Island6", 369, 142, 100, 100, true)
        ])
    ]);

    private static readonly Archive FIRE = new("WorldMap/Frontend" + COMBINED,
    [
        new(0x6011d28a, 512, 256, [new("Race", 0, 0, 512, 256)]),
        new(0x9bb549aa, 512, 256, [new("Ring", 0, 0, 64, 64)]),
        new(0xbd0162fb, 256, 256,
        [
            new("Map", 110, 6, 65, 49), new("Ragnium", 6, 96, 51, 59),
            new("Clock", 68, 192, 54, 62), new("Flag", 200, 232, 48, 16)
        ]),
        new(0xc7911c9f, 256, 256,
        [
            new("Duo", 0, 0, 64, 90), new("SeaFox", 214, 96, 42, 27),
            new("Painting", 0, 128, 64, 64), new("Fire", 192, 192, 64, 64)
        ]),
        new(0xfc7757e0, 256, 256,
        [
            new("Ice", 64, 0, 64, 64),
            new("Scrap", 96, 118, 64, 54), new("Eggman", 166, 190, 90, 66)
        ]),
        new(0x456d87f8, 256, 128,
        [
            new("Hammer", 0, 0, 64, 64), new("HammerGold", 64, 0, 64, 64),

            new("HammerGreen", 0, 64, 64, 64), new("HammerPurple", 64, 64, 64, 64)
        ]),
        new(0x63461b1d, 256, 128,
        [
            new("BotTails", 0, 0, 64, 64), new("BotAmy", 64, 0, 64, 64),
            new("BotKnuckles", 128, 0, 64, 64), new("Craft", 0, 64, 64, 64)
        ])
    ]);

    private static readonly Archive HEROES = new("Kodiak01/ZoneA" + COMBINED,
    [
        new(0xad1edb6c, 512, 512,
        [
            new("Sonic", 10, 10, 140, 140, true), new("Tails", 170, 10, 140, 140, true),
            new("Amy", 330, 10, 140, 140, true), new("Knuckles", 10, 170, 140, 140, true),
            new("Sticks", 170, 170, 140, 140, true)
        ]),
        new(0x98fb943d, 256, 128, [new("BlueRing", 0, 0, 32, 32)])
    ]);

    private static readonly Archive CRYSTAL_SCENERY = new("Loading/All_Combined.san.cooked",
    [
        new(0x3770adc6, 512, 512,
        [
            new("Seaside", 0, 2, 512, 82), new("Scrapyard", 0, 87, 512, 82),
            new("Canyons", 0, 172, 512, 82), new("Ruins", 0, 257, 512, 82),
            new("Volcano", 0, 342, 512, 82), new("Fortress", 0, 427, 512, 82)
        ])
    ]);

    private static readonly Archive ISLANDS = new("Global/Loading/All_Combined.san.cooked",
    [
        new(0x34f6f5e8, 512, 256, [new(TitleScene.AwardPictures.BACKDROP, 56, 0, 400, 256)]),
        new(0x3770adc6, 512, 512,
        [
            new("Tropics", 0, 2, 512, 82), new("Glacier", 0, 87, 512, 82),
            new("Desert", 0, 172, 512, 82), new("Jungle", 0, 257, 512, 82),
            new("Castle", 0, 342, 512, 82), new("Swamp", 0, 427, 512, 82),
            new("Stage1", 65, 88, 80, 80, true), new("Stage2", 194, 88, 80, 80, true),
            new("Stage3", 312, 88, 80, 80, true), new("Stage4", 416, 88, 80, 80, true),
            new("Stage5", 85, 173, 80, 80, true), new("Stage6", 19, 3, 80, 80, true),
            new("Stage7", 337, 3, 80, 80, true), new("Stage8", 223, 173, 80, 80, true),
            new("Stage9", 14, 258, 80, 80, true), new("Stage10", 98, 258, 80, 80, true),
            new("Stage11", 360, 258, 80, 80, true), new("Stage12", 166, 258, 80, 80, true),
            new("Stage13", 45, 429, 80, 80, true), new("Stage14", 145, 429, 80, 80, true),
            new("Stage15", 307, 429, 80, 80, true), new("Stage16", 423, 429, 80, 80, true),
            new("Stage17", 85, 343, 80, 80, true), new("Stage18", 141, 343, 80, 80, true),
            new("Stage19", 301, 343, 80, 80, true), new("Stage20", 212, 343, 80, 80, true)
        ])
    ]);

    private static readonly Collectible[] CARDS =
    [
        new(0x2b7ebf09, 37, 2, 116), new(0x6064fa4a, 40, 0, 114), new(0x954b358b, 25, 0, 115),
        new(0xca3170cc, 18, 0, 120), new(0xff17ac0d, 13, 10, 125), new(0x33fde74e, 28, 4, 119)
    ];

    private static readonly Collectible[] DIAGRAMS =
    [
        new(0x88b911f8, 69, 18, 138), new(0xbd9f4d39, 18, 11, 155), new(0xf285887a, 37, 16, 153),
        new(0x276bc3bb, 4, 30, 124), new(0x5c51fefc, 27, 37, 120), new(0x91383a3d, 9, 6, 143),
        new(0xc61e757e, 38, 7, 157), new(0xfb04b0bf, 141, 47, 104)
    ];

    internal static Dictionary<string, SurfaceMap> Load(ITitleSource source, bool fire)
    {
        using var disc = GameDisc.Open(source);
        Dictionary<string, SurfaceMap> result = [];
        _Load(disc, fire ? FIRE : CRYSTAL, result, fire);
        _Load(disc, fire ? ISLANDS : CRYSTAL_SCENERY, result);
        if (fire) _Load(disc, HEROES, result);

        var items = fire ? CARDS : DIAGRAMS;
        Array.ForEach(Enumerable.Range(START, items.Length).ToArray(), i =>
            _Load(disc, _Collectible(fire, items[i], i + 1), result));
        return result;
    }

    private static Archive _Collectible(bool fire, Collectible item, int number)
    {
        const int side = 256;
        const string painting = "WorldMap/Paintings/Painting", diagram = "Frontend/Blueprints/Blueprint";
        const string card = "Card", blueprint = "Blueprint", digits = "00";
        string path = fire ? painting : diagram;
        Tile tile = new((fire ? card : blueprint) + number, item.X, item.Y, item.Size, item.Size, true);
        return new(path + number.ToString(digits) + COMBINED, [new(item.Id, side, side, [tile])]);
    }

    private static void _Tiles(byte[] bytes, Archive archive, Dictionary<string, SurfaceMap> result)
    {
        var textures = CookedModels.ReadTextures(bytes);
        Array.ForEach(archive.Pages, page =>
        {
            if (!textures.TryGetValue(page.Id, out var texture)) return;

            var image = texture.Value;
            if (image.Width != page.Width || image.Height != page.Height) return;

            Array.ForEach(page.Tiles, tile =>
            {
                var part = AwardCrop.Tile(image, tile.X, tile.Y, tile.Width, tile.Height);
                result[tile.Key] = tile.Round ? AwardCrop.Disc(part) : part;
            });
        });
    }

    private static void _Load(GameDisc disc, Archive archive, Dictionary<string, SurfaceMap> result, bool? title = null)
    {
        var path = LEVELS + archive.Path;
        var file = Array.Find(disc.Assets, entry => entry.Path.Equals(path, StringComparison.OrdinalIgnoreCase));
        if (file == null || file.Bytes is <= START or > MAX_ARCHIVE) return;

        try
        {
            var bytes = new byte[file.Bytes];
            using var stream = new MemoryStream(bytes);
            file.Copy(stream);
            if (stream.Position != file.Bytes) return;

            _Tiles(bytes, archive, result);

            if (title is { } fire && HandheldTitleScene.ReadSubtitle(bytes, fire) is { } logo)
                result[TitleScene.AwardPictures.LOGO] = logo;
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or ArgumentException or
            InvalidOperationException or OverflowException or NotSupportedException) { }
    }
}
