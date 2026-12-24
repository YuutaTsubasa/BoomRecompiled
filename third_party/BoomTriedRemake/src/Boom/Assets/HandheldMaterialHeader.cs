using System.Buffers.Binary;
using System.Numerics;
using System.Text;
using FreeRiders.Core.IO;

namespace Boom.Remake.Assets;

public readonly record struct HandheldMaterialHeader(uint Id, uint DiffuseId, Vector4 Tint, bool Hidden, bool Lit, byte BlendMode, byte CullMode)
{
    private const int DIFFUSE_ID = 1, MATERIAL_ID = 65, NAME = MATERIAL_ID + sizeof(uint), NAME_BYTES = 32;
    private const int BLEND = NAME + NAME_BYTES, CULL = BLEND + sizeof(byte), FLAGS = CULL + sizeof(byte), COLOR = BLEND + sizeof(uint);
    private const int RED = COLOR, GREEN = RED + 1, BLUE = GREEN + 1, ALPHA = BLUE + 1;
    private const int WRITE_START = 0, WRITE_BITS = 2, NO_WRITE = 0, VOLUME_WRITE = 1, LIGHTING_BIT = 4;
    private const byte UNBLENDED = 0, DEFAULT_CULL = 0, TRANSLUCENT = 2, ADDITIVE = 3;
    private const uint NO_TEXTURE = 0;
    private const byte NAME_TERMINATOR = 0;
    private const int NOT_FOUND = -1;
    private const string INVISIBLE = "Invis", MISSPELLED_INVISIBLE = "Invsible", NODES = "Nodes";

    public bool UsesOpaquePass => BlendMode == UNBLENDED && CullMode == DEFAULT_CULL;
    public bool Additive => BlendMode == ADDITIVE;
    public bool AlphaBlend => BlendMode is TRANSLUCENT or ADDITIVE;

    public static HandheldMaterialHeader Read(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length <= ALPHA)
            throw new InvalidDataException("Truncated handheld material header.");

        var id = BinaryPrimitives.ReadUInt32LittleEndian(bytes[MATERIAL_ID..]);
        var diffuse = BinaryPrimitives.ReadUInt32LittleEndian(bytes[DIFFUSE_ID..]);
        var flags = bytes[FLAGS];
        var write = BitHelper.GetBits(flags, WRITE_START, WRITE_BITS);
        var field = bytes.Slice(NAME, NAME_BYTES);
        var end = field.IndexOf(NAME_TERMINATOR);
        var name = Encoding.ASCII.GetString(end == NOT_FOUND ? field : field[..end]);
        var hidden = write == NO_WRITE || write == VOLUME_WRITE && (name.Contains(INVISIBLE, StringComparison.OrdinalIgnoreCase)
            || name.Contains(MISSPELLED_INVISIBLE, StringComparison.OrdinalIgnoreCase)) || diffuse == NO_TEXTURE && name.EndsWith(NODES, StringComparison.OrdinalIgnoreCase);
        var tint = new Vector4(bytes[RED], bytes[GREEN], bytes[BLUE], bytes[ALPHA]) / byte.MaxValue;
        return new(id, diffuse, tint, hidden, BitHelper.GetBit(flags, LIGHTING_BIT), bytes[BLEND], bytes[CULL]);
    }
}
