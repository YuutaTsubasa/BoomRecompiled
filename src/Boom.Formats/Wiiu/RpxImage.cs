using System.Buffers.Binary;

namespace Boom.Formats.Wiiu;

public readonly record struct RpxFunction(string Name, uint Address, uint Size);

public readonly record struct RpxImport(string Library, string Name, uint Address, bool IsData);

public sealed class RpxImage
{
    private const uint EXECUTABLE = 4, ALLOCATED = 2;
    private const uint DATA_BASE = 0x10000000, SYSTEM_BASE = 0xC0000000;
    private const uint ADDR32 = 1, ADDR16_LO = 4, ADDR16_HI = 5, ADDR16_HA = 6;
    private const uint REL24 = 10, REL14 = 11, REL14_TAKEN = 12, REL14_NOT_TAKEN = 13, REL32 = 26;
    private const uint GHS_REL16_HA = 251, GHS_REL16_HI = 252, GHS_REL16_LO = 253;
    private const uint BRANCH_24_MASK = 0x03FFFFFC, BRANCH_14_MASK = 0xFFFC;
    private const int WORD_BYTES = 4, HALF_WORD_BYTES = 2;
    private readonly Dictionary<uint, RpxImport> _importCalls = new();
    private readonly Dictionary<uint, RpxImport> _importPointers = new();
    private readonly HashSet<uint> _pointers = new();
    private readonly Dictionary<uint, int> _counts = new();

    public Rpl Rpl { get; }
    public uint CodeStart { get; }
    public uint CodeEnd { get; }
    public byte[] Code { get; }
    public uint DataStart { get; }
    public uint DataEnd { get; }
    public byte[] Data { get; }
    public IReadOnlyList<RpxFunction> Functions { get; }
    public IReadOnlyDictionary<uint, RpxImport> Imports { get; }
    public IReadOnlySet<uint> CodePointers => _pointers;
    public IReadOnlyDictionary<uint, int> RelocationTypeCounts => _counts;
    public IReadOnlyDictionary<uint, RpxImport> ImportCalls => _importCalls;
    public IReadOnlyDictionary<uint, RpxImport> ImportPointers => _importPointers;

    public RpxImage(Rpl rpl) : this(rpl, dataOnly: false) { }

    internal RpxImage(Rpl rpl, bool dataOnly)
    {
        Rpl = rpl;
        var code = rpl.Sections.Where(s => BitHelper.HasFlag(s.Flags, EXECUTABLE) && s.Type == Rpl.PROGBITS).ToList();
        var data = rpl.Sections.Where(s => !BitHelper.HasFlag(s.Flags, EXECUTABLE) && BitHelper.HasFlag(s.Flags, ALLOCATED)
            && s.Address is >= DATA_BASE and < SYSTEM_BASE && s.Type is Rpl.PROGBITS or Rpl.NOBITS).ToList();
        CodeStart = code.Min(s => s.Address);
        CodeEnd = code.Max(s => s.Address + s.Size);
        DataStart = data.Min(s => s.Address);
        DataEnd = data.Max(s => s.Address + s.Size);
        Code = dataOnly ? [] : new byte[CodeEnd - CodeStart];
        Data = new byte[DataEnd - DataStart];
        if (!dataOnly) code.ForEach(s => s.Data.CopyTo(Code, (int)(s.Address - CodeStart)));
        data.FindAll(s => s.Type == Rpl.PROGBITS).ForEach(s => s.Data.CopyTo(Data, (int)(s.Address - DataStart)));

        var symbols = rpl.Symbols();
        if (!dataOnly) symbols = symbols.ToList();
        Imports = symbols.Aggregate(new Dictionary<uint, RpxImport>(), (imports, symbol) =>
        {
            _AddImport(symbol, imports);
            return imports;
        });

        Functions = dataOnly ? [] : symbols
            .Where(s => BitHelper.IsFunction(s.Info) && InCode(s.Value))
            .GroupBy(s => s.Value)
            .Select(g => g.OrderByDescending(s => s.Size).First())
            .Select(s => new RpxFunction(s.Name, s.Value, s.Size))
            .OrderBy(f => f.Address)
            .ToList();

        rpl.Sections.Where(s => s.Type == Rpl.RELA).ToList().ForEach(_Relocate);
    }

    private void _AddImport(RplSymbol symbol, Dictionary<uint, RpxImport> imports)
    {
        const char internalPrefix = '.', separator = '_';
        const string extension = ".rpl", dataPrefix = ".dimport";
        if (symbol.Section <= 0 || symbol.Section >= Rpl.Sections.Count) return;

        var section = Rpl.Sections[symbol.Section];
        if (section.Type != Rpl.SHT_RPL_IMPORTS || symbol.Name.StartsWith(internalPrefix)) return;

        var library = section.Name[(section.Name.IndexOf(separator) + 1)..];
        if (library.EndsWith(extension, StringComparison.Ordinal)) library = library[..^extension.Length];
        var isData = section.Name.StartsWith(dataPrefix, StringComparison.Ordinal);
        imports[symbol.Value] = new RpxImport(library, symbol.Name, symbol.Value, isData);
    }

    private void _Relocate(RplSection relocations)
    {
        const int entrySize = 12, infoField = 4, addendField = 8;
        var symbols = Rpl.Sections[(int)relocations.Link].Data;
        Enumerable.Range(0, relocations.Data.Length / entrySize).Aggregate(this, (image, index) =>
        {
            var entry = relocations.Data.AsSpan(index * entrySize);
            var offset = BinaryPrimitives.ReadUInt32BigEndian(entry);
            var info = BinaryPrimitives.ReadUInt32BigEndian(entry[infoField..]);
            var addend = BinaryPrimitives.ReadInt32BigEndian(entry[addendField..]);
            var symbolOffset = BitHelper.SymbolIndex(info) * Rpl.SYMBOL_BYTES + Rpl.SYMBOL_VALUE;
            var symbol = BinaryPrimitives.ReadUInt32BigEndian(symbols.AsSpan(symbolOffset));
            image._RelocateEntry((byte)info, offset, symbol, addend);
            return image;
        });
    }

    private void _RelocateEntry(uint type, uint offset, uint symbol, int addend)
    {
        var address = (uint)(symbol + addend);
        if (Code.Length == 0)
        {
            if (offset >= DataStart && offset < DataEnd) _Apply(type, offset, address);
            return;
        }

        _counts[type] = _counts.GetValueOrDefault(type) + 1;
        if (InCode(address) && type is ADDR32 or ADDR16_LO or ADDR16_HA or ADDR16_HI)
            _pointers.Add(address);
        if (Imports.TryGetValue(symbol, out var import))
        {
            if (type == REL24) _importCalls[offset] = import;
            else if (type == ADDR32) _importPointers[offset] = import;
        }

        _Apply(type, offset, address);
    }

    private Span<byte> _At(uint address, int size)
    {
        if (address >= CodeStart && address + size <= CodeEnd) return Code.AsSpan((int)(address - CodeStart), size);

        if (address >= DataStart && address + size <= DataEnd) return Data.AsSpan((int)(address - DataStart), size);

        return default;
    }

    private void _Apply(uint type, uint offset, uint address)
    {
        var delta = address - offset;
        switch (type)
        {
            case ADDR32: _Write32(offset, address); break;
            case REL32: _Write32(offset, delta); break;
            case ADDR16_LO: _Write16(offset, (ushort)address); break;
            case ADDR16_HI: _Write16(offset, BitHelper.HighHalf(address)); break;
            case ADDR16_HA: _Write16(offset, BitHelper.AdjustedHighHalf(address)); break;
            case REL24: _Write32(offset, BitHelper.Replace(Read32(offset), delta, BRANCH_24_MASK)); break;
            case REL14:
            case REL14_TAKEN:
            case REL14_NOT_TAKEN:
                _Write32(offset, BitHelper.Replace(Read32(offset), delta, BRANCH_14_MASK));
                break;
            case GHS_REL16_HA: _Write16(offset, BitHelper.AdjustedHighHalf(delta)); break;
            case GHS_REL16_HI: _Write16(offset, BitHelper.HighHalf(delta)); break;
            case GHS_REL16_LO: _Write16(offset, (ushort)delta); break;
        }
    }

    public uint Read32(uint a)
    {
        const uint unmapped = 0;
        var bytes = _At(a, WORD_BYTES);
        return bytes.IsEmpty ? unmapped : BinaryPrimitives.ReadUInt32BigEndian(bytes);
    }

    private void _Write32(uint address, uint value)
    {
        var bytes = _At(address, WORD_BYTES);
        if (bytes.IsEmpty) return;

        BinaryPrimitives.WriteUInt32BigEndian(bytes, value);
    }

    private void _Write16(uint address, ushort value)
    {
        var bytes = _At(address, HALF_WORD_BYTES);
        if (bytes.IsEmpty) return;

        BinaryPrimitives.WriteUInt16BigEndian(bytes, value);
    }

    public bool InCode(uint a) => a >= CodeStart && a < CodeEnd;
}
