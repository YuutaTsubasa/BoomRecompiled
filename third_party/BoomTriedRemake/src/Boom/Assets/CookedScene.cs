using System.Buffers.Binary;
using System.Text;
using System.Numerics;
using System.Text.Json.Serialization;
using Boom.Remake.Collections;

namespace Boom.Remake.Assets;

internal sealed record PlatformTiming(float DeactivateTime, float InactiveTime)
{
    public static readonly uint COLLAPSING = Xmb.Hash("STATIC_CollapsingPlatformA");
    private const float DEFAULT_SECONDS = 1f;
    public static readonly PlatformTiming DEFAULT = new(DEFAULT_SECONDS, DEFAULT_SECONDS);
}
internal sealed record MotionBinding(uint Script, int Activation, float Offset, bool RelativeOffset, uint Tag, bool ActivateGroup, bool PlayOnce);
internal sealed record SceneObject(string Name, Point3 Position, uint Definition, Point3 Right, Point3 Forward, Point3 Scale, bool Placed)
{
    [JsonIgnore]
    public uint? Prefab { get; init; }
    [JsonIgnore] public uint[] Groups { get; init; } = [];
    [JsonIgnore] public (string Header, string Message)? Hint { get; init; }
    public uint LightMask { get; init; }
    [JsonIgnore] public Point3? ParentPosition { get; init; }
    public bool Shield { get; init; }
    public PlatformTiming? Timing { get; init; }
    public float? FanDistance { get; init; }
    [JsonIgnore] public (float Degrees, float Period)? YRotation { get; init; }
    [JsonIgnore] public (float Degrees, float Period)? XRotation { get; init; }
    public MotionBinding? Motion { get; init; }
    [JsonIgnore]
    public SceneObject[] Children { get; init; } = [];
    [JsonIgnore]
    public Matrix4x4 Transform
    {
        get
        {
            const float HOMOGENEOUS = 1f;
            var right = new Vector3(Right.X, Right.Y, Right.Z);
            var forward = new Vector3(Forward.X, Forward.Y, Forward.Z);
            var up = Vector3.Cross(forward, right) * Scale.Y;
            right *= Scale.X;
            forward *= Scale.Z;
            return new(right.X, right.Y, right.Z, default, up.X, up.Y, up.Z, default,
                forward.X, forward.Y, forward.Z, default, Position.X, Position.Y, Position.Z, HOMOGENEOUS);
        }
    }
}
internal sealed record ScriptTrigger(string Name, uint Tag, Matrix4x4 Inverse, Vector3 Min, Vector3 Max);
internal sealed record DigVolume(Matrix4x4 Inverse, Vector3 Min, Vector3 Max)
{
    public bool Contains(Vector3 position)
    {
        var local = Vector3.Transform(position, Inverse);
        return Vector3.Clamp(local, Min, Max) == local;
    }
}

internal sealed record CookedScene(SceneObject[] Objects, SceneObject[] Markers, StageDoor[] Doors, StageDoor[] Springs, MusicZone[] Music)
{
    [JsonIgnore] public (Vector3 Min, Vector3 Max)? DigTrigger { get; init; }
    [JsonIgnore] public DigVolume[] DigEntrances { get; init; } = [];
    [JsonIgnore] public SceneWeather[] Weather { get; init; } = [];
    [JsonIgnore] public ScriptTrigger[] ScriptTriggers { get; init; } = [];
    [JsonIgnore] public (string Name, Matrix4x4 Inverse, Vector3 Min, Vector3 Max)[] DamageWater { get; init; } = [];
    public FieldLight[] Lights { get; init; } = [];
    [JsonIgnore] public float? TarHeight { get; init; }
    [JsonIgnore] public (Vector3 Min, Vector3 Max)? BoomerangGate { get; init; }
    [JsonIgnore] public (Vector3 Min, Vector3 Max)? SticksGateHazard { get; init; }
    private const int VOLUME_ID = 1, VOLUME_MIN = 77, VOLUME_MAX = 89;
    private const int POSITION_OFFSET = 26;
    private const int NAME_OFFSET = 62;
    private const int NAME_BYTES = 32;
    private const int COMPONENT_BYTES = sizeof(float);
    private const int RIGHT_OFFSET = 2;
    private const int FORWARD_OFFSET = 14;
    private const int SCALE_OFFSET = 38;
    private const int FLAGS_OFFSET = 50;
    private const int INSTANCE_ID = 54, DEFINITION_OFFSET = 58, LIGHT_MASK = 110;
    private static readonly uint HINT_MARKER = Xmb.Hash("STATIC_HintMarker");
    private static readonly uint X_PERIOD = Xmb.Hash("XAnglePeriod"), X_DEGREES = Xmb.Hash("XAngleAmplitude");
    private static readonly uint Y_PERIOD = Xmb.Hash("YAnglePeriod"), Y_DEGREES = Xmb.Hash("YAngleAmplitude");

    public static CookedScene Read(byte[] archive)
    {
        var root = Chunk.Children(archive).Single(c => c.Tag is "ASWW" or "FORM");
        var world = root.Tag == "FORM" ? root : root.Children().Single(c => c.Tag == "FORM");
        var profiles = world.Children().Where(c => c.Tag == "PROF").SelectMany(p => p.Children()).ToArray();
        var markers = ReadGroup("PNTC", "PNTH").ToList();
        var geometry = profiles.Where(c => c.Tag == "GINS").Select(c => c.Children().ToArray()).ToArray();
        var templateLights = geometry.Select(chunks => chunks.Single(h => h.Tag == "GINH")).Where(h =>
            BinaryPrimitives.ReadUInt32LittleEndian(h.Payload.Span[INSTANCE_ID..]) == BinaryPrimitives.ReadUInt32LittleEndian(h.Payload.Span[DEFINITION_OFFSET..]))
            .ToDictionary(h => BinaryPrimitives.ReadUInt32LittleEndian(h.Payload.Span[DEFINITION_OFFSET..]), h => BinaryPrimitives.ReadUInt32LittleEndian(h.Payload.Span[LIGHT_MASK..]));
        var objects = geometry.Select(children =>
        {
            var tags = children.Where(c => c.Tag == "TAG2").ToArray();
            var item = Instance(children, Matrix4x4.Identity, true) with { Shield = tags.Any(StageDoor.Shield), Timing = tags.Select(StageDoor.Timing).OfType<PlatformTiming>().FirstOrDefault(),
                FanDistance = tags.Select(StageDoor.FanDistance).FirstOrDefault(d => d.HasValue), Motion = tags.Select(StageDoor.Motion).OfType<MotionBinding>().FirstOrDefault(),
                Groups = tags.Select(StageDoor.EntityGroup).OfType<uint>().ToArray() };
            if (item.Placed && item.Definition == PlatformTiming.COLLAPSING && item.Timing == null)
                item = item with { Timing = PlatformTiming.DEFAULT };
            if (item.Definition == HINT_MARKER && item.Placed)
                item = item with { Hint = tags.Select(tag => HandheldStageTag.ReadHintKeys(tag.Payload)).FirstOrDefault(t => t.HasValue) };
            var prefab = tags.Select(StageDoor.Prefab).OfType<uint>().FirstOrDefault();
            if (prefab != default)
                item = item with { Prefab = prefab };
            var doors = tags.Select(t => StageDoor.Read(item, t)).OfType<StageDoor>().ToArray();
            return (Item: item, Doors: doors);
        }).ToArray();
        var links = objects.SelectMany(p => p.Doors).ToArray();
        var volumeGroups = profiles.Where(c => c.Tag == "VOLB").Select(c => c.Children().ToArray()).ToArray();
        var volumes = volumeGroups.SelectMany(c => c).Where(c => c.Tag == "VOLH").ToArray();
        var triggerTags = volumeGroups.SelectMany(group => group.Where(c => c.Tag == "TAG2").Select(StageDoor.TriggerTag).OfType<uint>()
            .Select(tag => (Id: BinaryPrimitives.ReadUInt32LittleEndian(group.Single(c => c.Tag == "VOLH").Payload.Span[VOLUME_ID..]), Tag: tag)))
            .ToLookup(binding => binding.Id, binding => binding.Tag);
        var instances = ReadGroup("VINS", "VINH");
        var water = volumeGroups.Where(group => group.Any(c => c.Tag == "TAG2" && HandheldStageTag.IsDamageWater(c.Payload)))
            .Select(group => BinaryPrimitives.ReadUInt32LittleEndian(group.Single(c => c.Tag == "VOLH").Payload.Span[VOLUME_ID..])).ToHashSet();
        return new(Array.ConvertAll(objects, pair => pair.Item), markers.ToArray(), links.Where(l => !l.Spring).ToArray(), links.Where(l => l.Spring).ToArray(),
            VolumeMusic.Read(profiles, instances))
        {
            Lights = FieldLight.Read(profiles, ReadGroup("LINS", "LINH")),
            Weather = SceneWeather.Read(profiles, volumeGroups, instances, VolumeBounds),
            DamageWater = instances.Where(i => i.Placed && water.Contains(i.Definition)).Select(i =>
            {
                if (VolumeBounds(i.Definition) is not {} bounds || !Matrix4x4.Invert(i.Transform, out var inverse))
                    throw new InvalidDataException("Invalid water damage volume " + i.Name);
                return (i.Name, inverse, bounds.Min, bounds.Max);
            }).ToArray(),
            ScriptTriggers = instances.SelectMany(i => triggerTags[i.Definition].Select(tag =>
            {
                if (VolumeBounds(i.Definition) is not {} bounds || !Matrix4x4.Invert(i.Transform, out var inverse))
                    throw new InvalidDataException("Invalid script trigger " + i.Name);
                return new ScriptTrigger(i.Name, tag, inverse, bounds.Item1, bounds.Item2);
            })).ToArray(),
            DigTrigger = Bounds("VOLUME_MoundA"), BoomerangGate = Bounds("VOLUME_BoomerangDoorARot"), SticksGateHazard = Bounds("VOLUME_SticksGateRot"),
            TarHeight = Bounds("VOLUME_PALBossTarA") is {} tar && instances.FirstOrDefault(i => i.Name == "VOLUME_PALBossTarA") is {} surface
                ? Vector3.Transform(tar.Item2, surface.Transform).Y : null,
            DigEntrances = instances.Where(i => i.Name.StartsWith("VOLUME_DigEnterTrigger", StringComparison.Ordinal)).Select(i =>
            {
                if (Bounds(i.Name) is not {} bounds || !Matrix4x4.Invert(i.Transform, out var inverse))
                    throw new InvalidDataException("Invalid dig entrance " + i.Name);
                return new DigVolume(inverse, bounds.Item1, bounds.Item2);
            }).ToArray()
        };

        (Vector3, Vector3)? Bounds(string name) => VolumeBounds(Xmb.Hash(name));
        (Vector3 Min, Vector3 Max)? VolumeBounds(uint id)
        {
            var header = volumes.FirstOrDefault(c => BinaryPrimitives.ReadUInt32LittleEndian(c.Payload.Span[VOLUME_ID..]) == id);
            if (header == null)
                return null;
            var min = Point(header.Payload.Span[VOLUME_MIN..]);
            var max = Point(header.Payload.Span[VOLUME_MAX..]);
            return (new(min.X, min.Y, min.Z), new(max.X, max.Y, max.Z));
        }

        SceneObject[] ReadGroup(string type, string header) => profiles.Where(c => c.Tag == type)
            .Select(c => c.Children().Single(h => h.Tag == header)).Select(Parse).ToArray();

        SceneObject Instance(Chunk[] children, Matrix4x4 parent, bool parentPlaced)
        {
            var item = Parse(children.Single(h => h.Tag == "GINH"));
            if (item.LightMask == default)
                item = item with { LightMask = templateLights.GetValueOrDefault(item.Definition) };
            var worldTransform = item.Transform * parent;
            var placed = parentPlaced && item.Placed;
            if (placed)
                markers.AddRange(children.Where(c => c.Tag == "PNTC").Select(c => Parse(c.Children().Single(h => h.Tag == "PNTH")))
                    .Where(marker => marker.Placed).Select(marker => WorldMarker(marker, worldTransform)));
            var tags = children.Where(c => c.Tag == "TAG2").ToArray();
            return item with { YRotation = tags.Select(c => StageDoor.Rotation(c, Y_PERIOD, Y_DEGREES)).FirstOrDefault(t => t.HasValue),
                XRotation = tags.Select(c => StageDoor.Rotation(c, X_PERIOD, X_DEGREES)).FirstOrDefault(t => t.HasValue),
                Children = children.Where(c => c.Tag == "GINS").Select(c => Instance(c.Children().ToArray(), worldTransform, placed)).ToArray() };
        }

        static SceneObject WorldMarker(SceneObject marker, Matrix4x4 parent)
        {
            var transform = marker.Transform * parent;
            if (!Matrix4x4.Decompose(transform, out var scale, out var rotation, out var position))
                throw new InvalidDataException("Invalid marker transform for " + marker.Name);
            return marker with { Position = Components(position), ParentPosition = Components(parent.Translation), Scale = Components(scale),
                Right = Components(Vector3.Transform(Vector3.UnitX, rotation)), Forward = Components(Vector3.Transform(Vector3.UnitZ, rotation)) };

            static Point3 Components(Vector3 v) => new(v.X, v.Y, v.Z);
        }

        SceneObject Parse(Chunk header)
        {
            var span = header.Payload.Span;
            var name = span.Slice(NAME_OFFSET, NAME_BYTES);
            var end = name.IndexOf((byte)default);
            return new(Encoding.ASCII.GetString(end < default(int) ? name : name[..end]),
                Point(span[POSITION_OFFSET..]), BinaryPrimitives.ReadUInt32LittleEndian(span[DEFINITION_OFFSET..]),
                Point(span[RIGHT_OFFSET..]), Point(span[FORWARD_OFFSET..]), Point(span[SCALE_OFFSET..]),
                FreeRiders.Core.IO.BitHelper.GetBit(BinaryPrimitives.ReadUInt32LittleEndian(span[FLAGS_OFFSET..]), default))
            { LightMask = header.Tag is "GINH" or "LINH" ? BinaryPrimitives.ReadUInt32LittleEndian(span[LIGHT_MASK..]) : default };
        }
        static Point3 Point(ReadOnlySpan<byte> pos) => new(BinaryPrimitives.ReadSingleLittleEndian(pos),
            BinaryPrimitives.ReadSingleLittleEndian(pos[COMPONENT_BYTES..]), BinaryPrimitives.ReadSingleLittleEndian(pos[(COMPONENT_BYTES + COMPONENT_BYTES)..]));
    }
}

internal sealed record Chunk(string Tag, ReadOnlyMemory<byte> Payload)
{
    private const int SIZE_BYTES = sizeof(int);
    private const int TAG_BYTES = 4;
    private const int HEADER_BYTES = TAG_BYTES + SIZE_BYTES;

    public IEnumerable<Chunk> Children() => Children(Payload);

    public static IEnumerable<Chunk> Children(ReadOnlyMemory<byte> data)
    {
        var offset = default(int);
        return Sequence.Unfold<Chunk>(Next);

        (bool, Chunk) Next()
        {
            if (offset == data.Length)
                return (false, null!);
            var remaining = data.Span[offset..];
            if (remaining.Length < HEADER_BYTES)
                throw new InvalidDataException("Incomplete ASAN chunk header");
            var size = BinaryPrimitives.ReadInt32LittleEndian(remaining[TAG_BYTES..]);
            if (size < SIZE_BYTES || size > remaining.Length - TAG_BYTES)
                throw new InvalidDataException($"Invalid ASAN chunk at {offset}");
            var tag = Encoding.ASCII.GetString(remaining[..TAG_BYTES]);
            var payload = data.Slice(offset + HEADER_BYTES, size - SIZE_BYTES);
            offset += TAG_BYTES + size;
            return (true, new(tag, payload));
        }
    }
}
