using Boom.Formats.Wiiu;
using Boom.Titles.Collections;
using System.Buffers.Binary;
using static BitHelper;

namespace Boom.Titles.Assets;

internal static class LyricAwardArt
{
    private readonly record struct Tile(string Name, int X, int Y, int Width, int Height);

    private readonly struct Bc3Pixels(byte[] data, byte[] pixels) : IPixelVisitor
    {
        private const int SIDE = 4, BLOCK = 16, COLOR = 8, INDICES = 12, ENDPOINT = sizeof(ushort), SECOND = 1;
        private const int RED = 11, GREEN = 5, BLUE = 0, SHORT = 31, LONG = 63;
        private const int SELECT_BITS = 2, ALPHA_BITS = 3, ALPHA_START = 16;
        private const int THIRDS = 3, FIFTHS = 5, SEVENTHS = 7, ZERO_ALPHA = 6;

        public void Visit(int index)
        {
            int x = index % WIDTH, y = index / WIDTH;
            int tile = HEADER + (x / SIDE + y / SIDE * (WIDTH / SIDE)) * BLOCK;
            int within = y % SIDE * SIDE + x % SIDE;
            int first = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(tile + COLOR));
            int last = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(tile + COLOR + ENDPOINT));
            int color = Extract(BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(tile + INDICES)), SELECT_BITS * within, THIRDS);
            int alpha = (int)Extract(BinaryPrimitives.ReadUInt64LittleEndian(data.AsSpan(tile)), ALPHA_START + ALPHA_BITS * within, SEVENTHS);
            int output = index * CHANNELS;
            pixels[output++] = _Color(first, last, color, RED, SHORT);
            pixels[output++] = _Color(first, last, color, GREEN, LONG);
            pixels[output++] = _Color(first, last, color, BLUE, SHORT);
            pixels[output] = _Alpha(data[tile], data[tile + 1], alpha);
        }

        private static byte _Color(int a, int b, int index, int shift, int mask)
        {
            int first = Extract(a, shift, mask) * byte.MaxValue / mask;
            int last = Extract(b, shift, mask) * byte.MaxValue / mask;
            return (byte)(index switch
            {
                START => first,
                SECOND => last,
                _ => ((THIRDS + 1 - index) * first + (index - 1) * last) / THIRDS
            });
        }

        private static byte _Alpha(byte a, byte b, int index)
        {
            if (index == START) return a;

            if (index == SECOND) return b;

            if (a <= b && index >= ZERO_ALPHA) return index == ZERO_ALPHA ? byte.MinValue : byte.MaxValue;

            int scale = a > b ? SEVENTHS : FIFTHS;
            return (byte)(((scale + 1 - index) * a + (index - 1) * b) / scale);
        }
    }

    private const string LEVEL = "/content/Sonic_Crytek/Levels/road_h2-r7.wiiu.stream";
    private const string HUD = "libs/ui/gfx/synergyhud_i1.dds", MENU = "libs/ui/gfx/duplicated_views_i1.dds";
    private const string ICONS = "libs/ui/gfx/duplicated_views_ic.dds";
    private const int START = 0, WIDTH = 1024, MENU_HEIGHT = 1024, HUD_HEIGHT = 512, ICON_HEIGHT = 128;
    private const int HEADER = 128, PAGE_WIDTH = 16, PAGE_HEIGHT = 12, FOUR_CC = 84, CHANNELS = 4;
    private const int BC3_BYTES = 1;
    private const int HASH_BYTES = sizeof(uint), MAX_ENTRIES = 4096, ENTRY_HEADER = 512, MAX_ATLAS_BYTES = 3 * 1024 * 1024;
    private static readonly byte[] STREAM = "strm"u8.ToArray();
    private static readonly byte[] DDS = "DDS "u8.ToArray(), DXT5 = "DXT5"u8.ToArray();

    private static readonly Tile[] PORTRAITS = [
        new("Sonic", 381, 129, 102, 84), new("Tails", 483, 129, 102, 84),
        new("Amy", 720, 0, 81, 100), new("Knuckles", 801, 0, 82, 100),
        new("Timer", 132, 229, 54, 66), new("Flag", 134, 295, 62, 58),
        new("Hammer", 932, 295, 55, 58), new("Boat", 289, 295, 53, 58),
        new("Shell", 722, 295, 62, 58), new("Spring", 475, 295, 52, 58),
        new("Spade", 527, 295, 54, 58), new("Fork", 670, 295, 52, 58),
        new("Button", 0, 295, 74, 58), new("Bot", 72, 129, 108, 95)
    ];

    private static readonly Tile[] COLLECTIBLES = [
        new("Ring", 876, 921, 61, 62), new("Crown", 495, 920, 96, 85),
        new("Chest", 230, 920, 99, 87), new("Shiny", 739, 920, 137, 73),
        new("Scrap", 0, 920, 81, 88), new("Star", 503, 539, 112, 103),
        new("Map", 258, 824, 95, 92), new("CrystalHeart", 500, 312, 94, 117),
        new("CrystalWater", 594, 312, 93, 117), new("CrystalPink", 390, 312, 110, 117),
        new("CrystalDark", 264, 538, 62, 104), new("GlyphRings", 399, 180, 116, 128),
        new("GlyphDash", 255, 313, 135, 116), new("GlyphBolt", 130, 313, 125, 116),
        new("GlyphGold", 462, 0, 115, 146), new("GlyphJump", 790, 0, 99, 144),
        new("GlyphPink", 577, 0, 106, 144), new("GlyphBlue", 683, 0, 107, 144),
        new("GlyphGreen", 687, 312, 116, 116), new("GlyphShield", 515, 180, 132, 128),
        new("Sticks", 867, 432, 107, 106)
    ];

    private static readonly Tile[] SYMBOLS = [
        new("Gear", 558, 0, 68, 60), new("CrystalPurple", 269, 62, 42, 53),
        new("CrystalSky", 311, 62, 48, 54)
    ];

    private static readonly Tile[] SCENERY = [
        new("Vault", 280, 14, 232, 352), new("Harbor", 755, 480, 235, 340),
        new("Factory", 506, 480, 235, 340), new("Falls", 258, 480, 235, 340),
        new("Citadel", 6, 480, 235, 340)
    ];

    internal static void AddScenery(Dictionary<string, SurfaceMap> art, SurfaceMap main, SurfaceMap secondary)
    {
        const int left = 34, top = 18, width = 222, height = 346;
        art[TitleScene.AwardPictures.BACKDROP] = AwardCrop.Tile(main, left, top, width, height);
        Array.ForEach(SCENERY, tile =>
            art[tile.Name] = AwardCrop.Tile(secondary, tile.X, tile.Y, tile.Width, tile.Height));
    }

    internal static Dictionary<string, SurfaceMap> Load(ITitleSource source)
    {
        using var disc = WiiUContent.Open(source.Image, source.DiscKey, source.CommonKey);
        var level = disc.Files.Single(file => file.Path.Equals(LEVEL, StringComparison.OrdinalIgnoreCase));
        var pages = _Pages(disc, level);
        Dictionary<string, SurfaceMap> art = [];
        void Add(string name, int height, Tile[] tiles)
        {
            int size = WIDTH * height * (name == HUD ? CHANNELS : BC3_BYTES);
            if (!pages.TryGetValue(name, out var entry) || entry.Size != size + HEADER) return;

            var data = entry.Decode();
            if (!data.AsSpan().StartsWith(DDS) || BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(PAGE_WIDTH)) != WIDTH ||
                BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(PAGE_HEIGHT)) != height) return;

            var page = name == HUD ? DdsAtlas.Decode(data) : DecodeBc3(data, height);
            Array.ForEach(tiles, tile => art[tile.Name] = AwardCrop.Tile(page, tile.X, tile.Y, tile.Width, tile.Height));
        }

        Add(HUD, HUD_HEIGHT, PORTRAITS);
        Add(MENU, MENU_HEIGHT, COLLECTIBLES);
        Add(ICONS, ICON_HEIGHT, SYMBOLS);
        return art;
    }

    private static (string Name, short Variant, int Raw, int Packed) _Header(CryCursor cursor, ref long position)
    {
        if (position == START && !cursor.Take(STREAM.Length).Span.SequenceEqual(STREAM))
            throw new InvalidDataException("Missing CryEngine stream header.");

        var packed = cursor.BigEndian();
        var raw = cursor.BigEndian();
        cursor.Take(HASH_BYTES);
        var variant = unchecked((short)cursor.BigEndian());
        var name = cursor.Text();
        position += cursor.Position;
        if (raw < START || packed < START) throw new InvalidDataException("Negative CryEngine entry length.");

        return (name, variant, raw, packed);
    }

    private static Dictionary<string, CryEntry> _Pages(WiiUContent disc, FstFile level)
    {
        Dictionary<string, CryEntry> pages = [];
        var buffer = new byte[ENTRY_HEADER];
        long position = START;
        Sequence.Repeat(MAX_ENTRIES, () =>
        {
            if (position == level.Size) return false;

            var length = disc.ReadAt(level, position, buffer);
            var cursor = new CryCursor(buffer.AsMemory(START, length));
            var (name, variant, raw, packed) = _Header(cursor, ref position);
            var size = packed > START ? packed : raw;
            if (size > level.Size - position)
                throw new InvalidDataException("Invalid CryEngine entry length.");

            if (name is HUD or MENU or ICONS && size <= MAX_ATLAS_BYTES &&
                (!pages.TryGetValue(name, out var existing) || existing.Variant >= START && variant < START))
            {
                var data = new byte[size];
                if (disc.ReadAt(level, position, data) != size) throw new EndOfStreamException();

                pages[name] = new(name, raw, data, packed > START, variant);
            }

            position += size;
            return true;
        });
        return pages;
    }

    internal static SurfaceMap DecodeBc3(byte[] data, int height)
    {
        if (!data.AsSpan(FOUR_CC).StartsWith(DXT5)) throw new InvalidDataException("Expected a DXT5 DDS atlas.");

        var pixels = new byte[WIDTH * height * CHANNELS];
        var decoder = new Bc3Pixels(data, pixels);
        PixelTraversal.Apply(ref decoder, START, WIDTH * height);
        return new(WIDTH, height, pixels);
    }
}
