namespace Boom.Launcher;

internal abstract unsafe partial class AwardCanvas
{
    private readonly record struct Mark(uint Color, int Width, params int[] Points);
    private const uint GOLD = 0xffc229, SUN = 0xffee80, BRONZE = 0xcf591b, ORANGE = 0xff8521;
    private const uint SEA = 0x27e9f0, BLUE = 0x198de9, DEEP = 0x10325a, FOAM = 0xe9feff;
    private const uint RED = 0xff4a34, CHERRY = 0xbc1b46, PINK = 0xff6a9d, GREEN = 0xa6ed55, LEAF = 0x1eaf82;
    private const int POLYGON = 0, PAIR = 2, PIN_CENTER = 50;
    private static readonly Dictionary<AwardIcon, Mark[]> MARKS = new()
    {
        [AwardIcon.Ring] =
        [
            new(BRONZE, 87, 50, 54), new(SUN, 86, 50, 48), new(GOLD, 78, 50, 50),
            new(ORANGE, 59, 50, 45), new(SUN, 55, 50, 48), new(DEEP, 49, 50, 50),
            new(WHITE, 7, 22, 29, 29, 22, 38, 17), new(SUN, 5, 78, 72, 68, 81)
        ],
        [AwardIcon.Bolt] =
        [
            new(ORANGE, 0, 55, 6, 86, 6, 54, 53, 13, 58),
            new(ORANGE, 0, 44, 41, 83, 41, 22, 97),
            new(GOLD, 0, 49, 5, 79, 5, 48, 46, 12, 56),
            new(GOLD, 0, 37, 37, 80, 37, 23, 89),
            new(SUN, 0, 49, 5, 59, 5, 12, 56)
        ],
        [AwardIcon.Spring] =
        [
            new(FOAM, 7, 31, 48, 69, 58, 31, 70, 69, 83), new(BLUE, 7, 26, 87, 74, 87),
            new(CHERRY, 0, 9, 35, 91, 35, 86, 50, 14, 50), new(RED, 0, 9, 35, 18, 22, 82, 22, 91, 35),
            new(SUN, 5, 21, 27, 78, 27), new(GOLD, 6, 36, 14, 50, 5, 64, 14)
        ],
        [AwardIcon.Button] =
        [
            new(BLUE, 0, 8, 83, 15, 62, 85, 62, 92, 83), new(SEA, 6, 17, 63, 82, 63),
            new(RED, 0, 24, 62, 28, 46, 72, 46, 76, 62), new(PINK, 5, 30, 48, 68, 48),
            new(GOLD, 10, 50, 9, 50, 29), new(SUN, 0, 30, 20, 70, 20, 50, 38)
        ],
        [AwardIcon.Triple] =
        [
            new(ORANGE, 12, 23, 81, 50, 64, 77, 81), new(GOLD, 12, 23, 56, 50, 39, 77, 56),
            new(WHITE, 12, 23, 31, 50, 14, 77, 31)
        ],
        [AwardIcon.Wing] =
        [
            new(BLUE, 0, 12, 68, 19, 46, 95, 16, 58, 78, 25, 85),
            new(FOAM, 0, 9, 68, 17, 42, 96, 11, 78, 37, 26, 56, 20, 78),
            new(SEA, 0, 23, 73, 30, 60, 80, 43, 65, 61),
            new(WHITE, 0, 26, 85, 34, 75, 63, 68, 51, 81)
        ],
        [AwardIcon.Claw] =
        [
            new(RED, 0, 6, 76, 23, 36, 51, 10, 32, 47), new(SUN, 0, 6, 76, 23, 36, 51, 10),
            new(RED, 0, 21, 91, 43, 42, 79, 7, 53, 54), new(FOAM, 0, 21, 91, 43, 42, 79, 7),
            new(RED, 0, 47, 91, 64, 55, 94, 24, 73, 65), new(SUN, 0, 47, 91, 64, 55, 94, 24)
        ],
        [AwardIcon.Chest] =
        [
            new(BRONZE, 0, 10, 82, 10, 34, 23, 20, 77, 20, 90, 34, 90, 82),
            new(ORANGE, 0, 10, 44, 10, 33, 23, 20, 77, 20, 90, 33, 90, 44),
            new(GOLD, 7, 24, 24, 24, 81), new(GOLD, 7, 76, 24, 76, 81),
            new(DEEP, 6, 10, 46, 90, 46), new(SUN, 5, 10, 79, 90, 79),
            new(SUN, 21, 50, 50), new(BRONZE, 8, 50, 50)
        ],
        [AwardIcon.Loop] =
        [
            new(SEA, 9, 14, 91, 39, 56, 27, 43, 30, 23, 49, 12, 74, 19, 85, 38, 78, 56, 56, 64, 39, 56, 58, 88),
            new(FOAM, 4, 16, 88, 39, 56, 27, 43, 30, 23, 49, 12, 74, 19), new(GOLD, 15, 39, 56)
        ],
        [AwardIcon.Speed] =
        [
            new(SEA, 6, 11, 34, 37, 34), new(FOAM, 6, 4, 50, 47, 50), new(SEA, 6, 11, 66, 37, 66),
            new(GOLD, 14, 49, 19, 83, 50, 49, 81), new(SUN, 6, 49, 17, 84, 49)
        ],
        [AwardIcon.Bot] =
        [
            new(WHITE, 5, 50, 33, 50, 13), new(RED, 13, 50, 13), new(BLUE, 16, 12, 54, 88, 54),
            new(SEA, 0, 16, 39, 28, 26, 72, 26, 84, 39, 84, 72, 72, 83, 28, 83, 16, 72),
            new(DEEP, 21, 33, 51, 67, 51), new(GOLD, 10, 36, 51), new(GOLD, 10, 64, 51),
            new(DEEP, 5, 42, 71, 58, 71)
        ],
        [AwardIcon.Gem] =
        [
            new(BLUE, 0, 5, 39, 25, 15, 75, 15, 95, 39, 50, 92),
            new(SEA, 0, 5, 39, 25, 15, 75, 15, 95, 39), new(FOAM, 0, 29, 39, 50, 15, 71, 39),
            new(SEA, 0, 29, 39, 71, 39, 50, 92), new(WHITE, 0, 5, 39, 25, 15, 29, 39),
            new(FOAM, 0, 5, 39, 29, 39, 50, 92)
        ],
        [AwardIcon.Tool] =
        [
            new(GOLD, 19, 22, 78, 65, 35), new(SUN, 9, 21, 76, 60, 37),
            new(FOAM, 0, 46, 24, 58, 12, 76, 9, 61, 28, 45, 40),
            new(FOAM, 0, 45, 40, 60, 26, 74, 39, 62, 55), new(SEA, 0, 62, 55, 91, 25, 89, 45, 79, 54),
            new(DEEP, 8, 22, 78)
        ],
        [AwardIcon.Crown] =
        [
            new(ORANGE, 0, 8, 28, 50, 51, 92, 28, 79, 77, 21, 77),
            new(GOLD, 0, 8, 28, 44, 50, 31, 72, 19, 72), new(GOLD, 0, 92, 28, 81, 72, 60, 72, 60, 51),
            new(SUN, 0, 21, 71, 50, 14, 79, 71), new(GOLD, 8, 22, 80, 78, 80),
            new(RED, 0, 41, 52, 50, 39, 59, 52, 50, 65), new(WHITE, 8, 8, 28), new(WHITE, 8, 92, 28), new(WHITE, 9, 50, 14)
        ],
        [AwardIcon.Flag] =
        [
            new(FOAM, 7, 22, 90, 31, 14), new(GOLD, 12, 31, 14),
            new(RED, 0, 35, 18, 87, 24, 65, 42, 30, 55),
            new(CHERRY, 0, 30, 55, 65, 41, 81, 62), new(WHITE, 6, 36, 35, 67, 38)
        ],
        [AwardIcon.Clock] =
        [
            new(SEA, 8, 50, 13, 50, 24), new(FOAM, 8, 42, 10, 58, 10),
            new(ORANGE, 74, 50, 57), new(GOLD, 75, 50, 54), new(DEEP, 60, 50, 54),
            new(WHITE, 6, 50, 31, 50, 54, 67, 62), new(RED, 10, 50, 54)
        ],
        [AwardIcon.Wave] =
        [
            new(BLUE, 0, 5, 72, 27, 32, 53, 17, 46, 74),
            new(SEA, 0, 27, 32, 57, 15, 77, 19, 92, 40, 60, 32),
            new(FOAM, 0, 5, 77, 36, 37, 62, 23, 45, 49, 37, 73),
            new(SEA, 9, 11, 74, 30, 81, 50, 72, 69, 81, 88, 74), new(WHITE, 9, 75, 49)
        ],
        [AwardIcon.Plane] =
        [
            new(FOAM, 0, 6, 45, 94, 9, 43, 60), new(SEA, 0, 94, 9, 70, 84, 47, 61),
            new(BLUE, 0, 41, 57, 94, 9, 39, 85), new(WHITE, 5, 14, 71, 26, 62)
        ],
        [AwardIcon.Star] =
        [
            new(GOLD, 0, 50, 5, 80, 90, 50, 68), new(GOLD, 0, 50, 5, 50, 68, 20, 90),
            new(GOLD, 0, 9, 36, 91, 36, 50, 68),
            new(SUN, 0, 50, 5, 50, 50, 35, 37), new(ORANGE, 0, 50, 50, 80, 90, 50, 68)
        ],
        [AwardIcon.Cup] =
        [
            new(ORANGE, 7, 25, 22, 8, 22, 10, 34, 16, 41, 30, 45, 70, 45, 84, 41, 90, 34, 92, 22, 75, 22),
            new(GOLD, 10, 50, 47, 50, 80), new(GOLD, 0, 22, 16, 78, 16, 72, 51, 50, 67, 28, 51),
            new(SUN, 6, 22, 16, 78, 16), new(SUN, 6, 32, 25, 37, 46), new(ORANGE, 11, 30, 85, 70, 85)
        ],
        [AwardIcon.Arrow] =
        [
            new(SEA, 16, 50, 8, 50, 54), new(FOAM, 0, 14, 40, 86, 40, 50, 76),
            new(GOLD, 7, 21, 86, 79, 86)
        ],
        [AwardIcon.Palm] =
        [
            new(GOLD, 0, 6, 86, 32, 74, 66, 74, 95, 86), new(ORANGE, 10, 38, 76, 43, 50, 54, 30),
            new(LEAF, 0, 51, 31, 28, 27, 7, 48), new(GREEN, 0, 51, 31, 33, 11, 13, 14),
            new(LEAF, 0, 51, 31, 82, 34, 88, 57), new(GREEN, 0, 51, 31, 71, 12, 97, 22), new(GOLD, 20, 77, 62)
        ],
        [AwardIcon.Shard] =
        [
            new(SEA, 0, 50, 3, 69, 27, 46, 94, 32, 36), new(BLUE, 0, 50, 3, 69, 27, 46, 94),
            new(FOAM, 0, 50, 3, 50, 31, 32, 36), new(WHITE, 0, 50, 3, 69, 27, 50, 31),
            new(SEA, 0, 10, 36, 29, 48, 38, 87, 14, 59), new(BLUE, 0, 10, 36, 22, 55, 38, 87),
            new(FOAM, 0, 91, 28, 84, 61, 57, 87, 69, 49), new(SEA, 0, 91, 28, 84, 61, 57, 87)
        ],
        [AwardIcon.Blueprint] =
        [
            new(BLUE, 0, 11, 21, 85, 21, 85, 83, 11, 83),
            new(SEA, 4, 17, 24, 84, 24, 84, 80, 17, 80, 17, 24),
            new(FOAM, 5, 33, 52, 51, 37, 70, 52, 51, 67, 33, 52), new(FOAM, 4, 51, 36, 51, 69),
            new(WHITE, 10, 14, 20, 14, 82), new(GOLD, 6, 66, 85, 91, 53)
        ],
        [AwardIcon.Boomerang] =
        [
            new(ORANGE, 0, 10, 63, 42, 12, 60, 9, 52, 34, 17, 74),
            new(GOLD, 0, 45, 14, 60, 9, 92, 69, 84, 82, 48, 35),
            new(FOAM, 6, 21, 48, 33, 57), new(FOAM, 6, 70, 62, 82, 51), new(RED, 13, 51, 24)
        ],
        [AwardIcon.Tunnel] =
        [
            new(BLUE, 6, 8, 49, 29, 15, 71, 15, 92, 49, 71, 84, 29, 84, 8, 49),
            new(SEA, 5, 22, 49, 36, 27, 64, 27, 78, 49, 64, 71, 36, 71, 22, 49),
            new(GOLD, 7, 44, 37, 57, 49, 44, 61)
        ],
        [AwardIcon.Toy] =
        [
            new(SUN, 9, 50, 13, 50, 22), new(RED, 14, 50, 11),
            new(FOAM, 0, 20, 25, 80, 25, 83, 58, 17, 58),
            new(DEEP, 13, 32, 41, 68, 41), new(SEA, 8, 37, 41), new(SEA, 8, 63, 41),
            new(ORANGE, 15, 33, 70, 67, 70), new(GOLD, 9, 16, 64, 16, 73),
            new(GOLD, 9, 84, 64, 84, 73), new(WHITE, 9, 32, 85, 40, 85), new(WHITE, 9, 60, 85, 68, 85)
        ],
        [AwardIcon.Flame] =
        [
            new(RED, 0, 49, 58, 14, 43, 25, 44, 43, 24, 43, 3, 70, 29, 73, 47, 85, 33, 87, 61, 76, 81, 51, 95, 28, 87, 12, 67, 14, 43),
            new(ORANGE, 0, 50, 63, 21, 59, 49, 30, 60, 52, 77, 48, 73, 72, 52, 94, 30, 83, 21, 59),
            new(GOLD, 0, 49, 71, 35, 60, 45, 64, 55, 46, 66, 73, 52, 94, 34, 81, 35, 60),
            new(SUN, 0, 43, 84, 53, 66, 59, 82, 52, 94)
        ],
        [AwardIcon.Frost] =
        [
            new(SEA, 8, 50, 50, 50, 8), new(FOAM, 5, 40, 14, 50, 24, 60, 14),
            new(SEA, 8, 50, 50, 86, 29), new(FOAM, 5, 76, 23, 73, 37, 86, 41),
            new(SEA, 8, 50, 50, 86, 71), new(FOAM, 5, 86, 59, 73, 63, 76, 77),
            new(SEA, 8, 50, 50, 50, 92), new(FOAM, 5, 60, 86, 50, 76, 40, 86),
            new(SEA, 8, 50, 50, 14, 71), new(FOAM, 5, 24, 77, 27, 63, 14, 59),
            new(SEA, 8, 50, 50, 14, 29), new(FOAM, 5, 14, 41, 27, 37, 24, 23),
            new(BLUE, 28, 50, 50), new(WHITE, 0, 50, 36, 63, 50, 50, 64, 37, 50)
        ],
        [AwardIcon.Elements] =
        [
            new(ORANGE, 0, 36, 54, 11, 39, 22, 40, 34, 28, 39, 6, 54, 23, 43, 52, 52, 52, 31, 87, 15, 76, 8, 56, 11, 39),
            new(GOLD, 0, 27, 80, 20, 58, 35, 40, 32, 60, 43, 57, 31, 87),
            new(SEA, 0, 64, 13, 93, 48, 83, 76, 46, 92, 62, 45, 52, 46),
            new(BLUE, 0, 46, 92, 93, 48, 83, 76),
            new(WHITE, 0, 64, 13, 72, 39, 52, 46), new(FOAM, 0, 62, 45, 72, 39, 46, 92)
        ],
        [AwardIcon.Hammer] =
        [
            new(GOLD, 11, 48, 43, 21, 85), new(RED, 13, 29, 72, 20, 86),
            new(RED, 0, 31, 6, 93, 41, 73, 76, 11, 41),
            new(PINK, 0, 31, 6, 93, 41, 87, 50, 25, 15),
            new(GOLD, 10, 33, 10, 16, 40), new(GOLD, 10, 88, 41, 71, 71),
            new(WHITE, 5, 46, 23, 68, 35)
        ],
        [AwardIcon.Card] =
        [
            new(BLUE, 0, 49, 6, 94, 32, 60, 92, 16, 67),
            new(WHITE, 0, 10, 24, 62, 9, 83, 81, 31, 96),
            new(SEA, 0, 17, 28, 58, 16, 71, 60, 30, 72),
            new(DEEP, 32, 44, 43), new(GOLD, 0, 41, 27, 58, 40, 48, 59, 30, 46),
            new(SUN, 0, 41, 27, 45, 42, 30, 46), new(BLUE, 5, 38, 82, 69, 73)
        ],
        [AwardIcon.Ragnium] =
        [
            new(CHERRY, 0, 7, 42, 32, 12, 74, 12, 94, 42, 50, 93),
            new(RED, 0, 7, 42, 32, 12, 74, 12, 94, 42), new(ORANGE, 0, 28, 42, 50, 13, 72, 42, 50, 93),
            new(SUN, 0, 7, 42, 32, 12, 28, 42), new(GOLD, 0, 28, 42, 50, 13, 72, 42),
            new(WHITE, 4, 31, 36, 42, 21)
        ],
        [AwardIcon.Gear] =
        [
            new(GOLD, 15, 50, 21, 50, 11), new(GOLD, 15, 75, 36, 84, 31),
            new(GOLD, 15, 75, 65, 84, 70), new(GOLD, 15, 50, 79, 50, 89),
            new(GOLD, 15, 25, 65, 16, 70), new(GOLD, 15, 25, 36, 16, 30),
            new(GOLD, 71, 50, 50), new(BRONZE, 46, 50, 50), new(DEEP, 36, 50, 50), new(FOAM, 14, 50, 50)
        ],
        [AwardIcon.Submarine] =
        [
            new(GOLD, 7, 42, 33, 42, 15, 56, 15), new(RED, 9, 57, 14, 57, 18),
            new(ORANGE, 0, 9, 33, 36, 52, 10, 73), new(GOLD, 48, 44, 54, 66, 54),
            new(SUN, 5, 40, 36, 66, 36), new(DEEP, 33, 65, 54), new(SEA, 23, 65, 54),
            new(WHITE, 7, 61, 50), new(RED, 5, 31, 51, 42, 51), new(RED, 5, 31, 59, 42, 59)
        ],
        [AwardIcon.Racer] =
        [
            new(FOAM, 0, 12, 50, 36, 24, 71, 24, 85, 50),
            new(BLUE, 0, 28, 47, 39, 31, 64, 31, 76, 47),
            new(RED, 0, 9, 48, 86, 48, 95, 58, 91, 72, 7, 72), new(ORANGE, 6, 79, 56, 90, 56),
            new(PIN_INK, 31, 26, 71), new(PIN_INK, 31, 74, 71), new(WHITE, 17, 26, 71), new(WHITE, 17, 74, 71),
            new(GOLD, 0, 53, 49, 46, 60, 58, 58, 44, 72, 48, 62, 38, 63)
        ],
        [AwardIcon.Dog] =
        [
            new(BRONZE, 40, 29, 69, 73, 37), new(GOLD, 40, 28, 64, 70, 32),
            new(RED, 19, 18, 71, 81, 24), new(SUN, 5, 22, 66, 30, 54, 40, 59, 44, 45, 54, 48, 59, 35, 70, 36, 75, 27)
        ]
    };
}
