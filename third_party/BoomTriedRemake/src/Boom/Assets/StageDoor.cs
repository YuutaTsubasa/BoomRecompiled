using System.Buffers.Binary;
using System.Text;

namespace Boom.Remake.Assets;

internal sealed record StageDoor(string Name, Point3 Position, string Level, string Target)
{
    private const int CLASS = 1, COUNT = 9, OFFSETS = 13, VALUES = 15, TABLE = 29;
    private const int WORD = sizeof(uint), SHORT = sizeof(ushort), MAX_NAME = 64;
    private const uint TELEPORTER = 0xbac3712b, ZONE_DOOR = 0x7e807751;
    private const uint TELEPORT_LEVEL = 0xa327b03e, TELEPORT_SPAWN = 0xc475d2e6;
    private const uint ZONE_LEVEL = 0x04c41073, ZONE_SPAWN = 0x884a0cb4;
    private const uint SPRING = 0x28b62326, SPRING_TARGET = 0x93116591;

    public bool WorldMap => Level is "Map" or "Frontend";
    public bool Spring { get; init; }
    public float Impulse { get; init; }
    public float Duration { get; init; }

    public static uint? EntityGroup(Chunk chunk)
    {
        const uint ENTITY_GROUP = 0xa08efea9, GROUP_NAME = 0x4dbf296a;
        return _Attribute(chunk, ENTITY_GROUP, GROUP_NAME);
    }

    public static MotionBinding? Motion(Chunk chunk)
    {
        const uint SCRIPT = 0xa747374c, NAME = 0x976546c4, ACTIVATION = 0xa2429968, OFFSET = 0x7b2f95a0, RELATIVE = 0x06e201c0;
        const uint ACTIVATE_GROUP = 0x18e518b6, LOOP_TYPE = 0xb54353de, ONCE = 1;
        return _Attribute(chunk, SCRIPT, NAME) is uint name ? new(name, checked((int)_Attribute(chunk, SCRIPT, ACTIVATION).GetValueOrDefault()),
            BitConverter.UInt32BitsToSingle(_Attribute(chunk, SCRIPT, OFFSET).GetValueOrDefault()), (byte)_Attribute(chunk, SCRIPT, RELATIVE).GetValueOrDefault() != default,
            BinaryPrimitives.ReadUInt32LittleEndian(chunk.Payload.Span[(CLASS + WORD)..]), (byte)_Attribute(chunk, SCRIPT, ACTIVATE_GROUP).GetValueOrDefault() != default,
            _Attribute(chunk, SCRIPT, LOOP_TYPE) == ONCE) : null;
    }

    public static uint? TriggerTag(Chunk chunk)
    {
        const uint SCRIPT_TRIGGER = 0x9c67357a, TARGET = 0xce80af88;
        return _Attribute(chunk, SCRIPT_TRIGGER, TARGET);
    }

    public static (float Degrees, float Period)? Rotation(Chunk chunk, uint periodKey, uint degreesKey)
    {
        const uint ROTATION = 0xd044899a;
        var period = _Attribute(chunk, ROTATION, periodKey);
        if (period == null)
            return null;
        var seconds = BitConverter.UInt32BitsToSingle(period.Value);
        var degrees = BitConverter.UInt32BitsToSingle(_Attribute(chunk, ROTATION, degreesKey).GetValueOrDefault());
        return seconds > default(float) && degrees != default(float) ? (degrees, seconds) : null;
    }

    public static float? FanDistance(Chunk chunk)
    {
        const uint FAN = 0x9c8bd6e3, DISTANCE = 0x3fd77bf5;
        return _Attribute(chunk, FAN, DISTANCE) is uint distance ? BitConverter.UInt32BitsToSingle(distance) : null;
    }

    public static PlatformTiming? Timing(Chunk chunk)
    {
        const uint TIMED = 0xa51c7283, DEACTIVATE = 0x8b31ad41, INACTIVE = 0x262369b8;
        if (_Attribute(chunk, TIMED, DEACTIVATE) is not uint warning)
            return null;
        var inactive = _Attribute(chunk, TIMED, INACTIVE) ?? throw new InvalidDataException("Missing timed platform inactive time");
        return new(BitConverter.UInt32BitsToSingle(warning), BitConverter.UInt32BitsToSingle(inactive));
    }

    public static uint? Prefab(Chunk chunk)
    {
        const uint ITEM = 0x04b6fb5b, PREFAB = 0x79f40122;
        return _Attribute(chunk, ITEM, PREFAB);
    }

    public static bool Shield(Chunk chunk)
    {
        const uint ENEMY = 0xd08af42d, SHIELD = 0x91bb1369;
        return _Attribute(chunk, ENEMY, SHIELD).GetValueOrDefault() != default;
    }

    private static string _Text(ReadOnlyMemory<byte> field)
    {
        var text = field.Span[..Math.Min(field.Length, MAX_NAME)];
        var end = text.IndexOf((byte)default);
        return Encoding.ASCII.GetString(end < default(int) ? text : text[..end]);
    }

    private static uint? _Attribute(Chunk chunk, uint kind, uint key) => _Field(chunk, kind, key) is {} field
        ? BinaryPrimitives.ReadUInt32LittleEndian(field.Span) : null;

    private static ReadOnlyMemory<byte>? _Field(Chunk chunk, uint kind, uint key)
    {
        var data = chunk.Payload;
        uint Word(int p) => BinaryPrimitives.ReadUInt32LittleEndian(data.Span[p..]);
        int Short(int p) => BinaryPrimitives.ReadUInt16LittleEndian(data.Span[p..]);
        if (Word(CLASS) != kind)
            return null;
        var count = checked((int)Word(COUNT));
        var index = Enumerable.Range(default, count).FirstOrDefault(i => Word(TABLE + i * WORD) == key, -ONE);
        return index < default(int) ? (ReadOnlyMemory<byte>?)null : data[(TABLE + Short(VALUES) + Short(TABLE + Short(OFFSETS) + index * SHORT))..];
    }

    public static StageDoor? Read(SceneObject item, Chunk chunk)
    {
        var data = chunk.Payload;
        var kind = Word(CLASS);
        if (kind != TELEPORTER && kind != ZONE_DOOR && kind != SPRING)
            return null;
        var count = checked((int)Word(COUNT));
        var offsets = TABLE + Short(OFFSETS);
        var values = TABLE + Short(VALUES);
        if (offsets < checked(TABLE + count * WORD) || values < checked(offsets + count * SHORT) || values > data.Length)
            throw new InvalidDataException("Invalid TAG2 attribute index");
        if (kind == SPRING)
        {
            var aim = Text(SPRING_TARGET);
            float Scalar(string key) => BitConverter.UInt32BitsToSingle(_Attribute(chunk, SPRING, Xmb.Hash(key)).GetValueOrDefault());
            return new(item.Name, item.Position, string.Empty, aim) { Spring = true, Impulse = Scalar("Impulse"), Duration = Scalar("Duration") };
        }
        var level = Text(kind == TELEPORTER ? TELEPORT_LEVEL : ZONE_LEVEL);
        var target = Text(kind == TELEPORTER ? TELEPORT_SPAWN : ZONE_SPAWN);
        return level.Length == default && target.Length == default ? null : new(item.Name, item.Position, level, target);

        uint Word(int offset) => BinaryPrimitives.ReadUInt32LittleEndian(data.Span[offset..]);
        ushort Short(int offset) => BinaryPrimitives.ReadUInt16LittleEndian(data.Span[offset..]);

        string Text(uint key)
        {
            var index = Enumerable.Range(default, count).FirstOrDefault(i => Word(TABLE + i * WORD) == key, -ONE);
            if (index < default(int))
                return string.Empty;
            return _Text(data[(values + Short(offsets + index * SHORT))..]);
        }
    }

    private const int ONE = 1;
}
