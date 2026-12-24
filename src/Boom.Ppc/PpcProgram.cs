using Boom.Formats.Wiiu;

namespace Boom.Ppc;

public readonly record struct PpcFunction(uint Start, uint End, string Name, bool Secondary)
{
    internal bool Contains(uint address) => address >= Start && address < End;
}

public sealed class PpcProgram
{
    private const string ANONYMOUS_NAME = "anon_{0:X8}";
    private const string SECONDARY_NAME = "{0}+0x{1:X}";
    private const int FIRST_INSTRUCTION = 0;

    public RpxImage Image { get; }
    public IReadOnlyList<PpcFunction> Functions { get; }
    public IReadOnlyDictionary<uint, PpcFunction> ByStart { get; }
    public PpcLifted[] Insns { get; }

    public PpcLifted At(uint address) => Insns[(address - Image.CodeStart) / PpcLifted.INSTRUCTION_SIZE];

    public PpcProgram(RpxImage image)
    {
        Image = image;
        _pointers = image.CodePointers.Order().ToArray();
        var count = (int)((image.CodeEnd - image.CodeStart) / PpcLifted.INSTRUCTION_SIZE);
        Insns = new PpcLifted[count];
        Parallel.For(FIRST_INSTRUCTION, count, i =>
            Insns[i] = PpcLifter.Lift(image, image.CodeStart + (uint)i * PpcLifted.INSTRUCTION_SIZE));

        var primary = image.Functions.OrderBy(f => f.Address)
            .Select(f => new PpcFunction(f.Address, f.Address + f.Size, f.Name, false)).ToArray();
        var starts = primary.Select(f => f.Start).ToArray();
        var calls = primary.SelectMany(f => _ExternalTargets(f));
        var pointers = image.CodePointers.Where(p => _Owner(primary, starts, p) is null);
        var extra = calls.Concat(pointers).Distinct().Where(image.InCode)
            .Where(target => Array.BinarySearch(starts, target) < 0)
            .Select(target => _Secondary(primary, starts, target));

        Functions = primary.Concat(extra).OrderBy(f => f.Start).ToList();
        ByStart = Functions.ToDictionary(f => f.Start);
    }

    private static PpcFunction? _Owner(PpcFunction[] functions, uint[] starts, uint target)
    {
        var i = Array.BinarySearch(starts, target);
        if (i < 0) i = BitHelper.InsertionIndex(i) - 1;
        return i >= 0 && target < functions[i].End ? functions[i] : null;
    }

    private PpcFunction _Secondary(PpcFunction[] functions, uint[] starts, uint target)
    {
        if (_Owner(functions, starts, target) is { } owner)
        {
            var name = string.Format(SECONDARY_NAME, owner.Name, target - owner.Start);
            return new(target, owner.End, name, true);
        }

        var i = BitHelper.InsertionIndex(Array.BinarySearch(starts, target));
        var end = i < starts.Length ? starts[i] : Image.CodeEnd;
        return new(target, end, string.Format(ANONYMOUS_NAME, target), true);
    }

    internal IEnumerable<PpcLifted> Instructions(PpcFunction function) =>
        _Instructions(function.Start, function.End);

    private IEnumerable<PpcLifted> _Instructions(uint start, uint end) =>
        start >= end ? [] : Enumerable.Range(0, (int)((end - start + PpcLifted.INSTRUCTION_SIZE - 1) / PpcLifted.INSTRUCTION_SIZE))
            .Select(i => At(start + (uint)i * PpcLifted.INSTRUCTION_SIZE));

    private IEnumerable<uint> _ExternalTargets(PpcFunction f) =>
        Instructions(f).Where(l => l.Flow == PpcFlow.Call || l.Flow == PpcFlow.Jump && !f.Contains(l.Target))
            .Select(l => l.Target);

    public SortedSet<uint> Labels(PpcFunction f) =>
        new(Instructions(f).Where(l => l.Flow == PpcFlow.Jump && f.Contains(l.Target))
            .Select(l => l.Target).Concat(JumpTableTargets(f)));

    private readonly uint[] _pointers;

    public IEnumerable<uint> JumpTableTargets(PpcFunction f)
    {

        var i = Array.BinarySearch(_pointers, f.Start + 1);
        if (i < 0) i = BitHelper.InsertionIndex(i);
        var pointers = _pointers.Skip(i).TakeWhile(p => p < f.End);
        var slots = Instructions(f).Where(l => l.Flow == PpcFlow.IndirectJump && l.Condition is null)
            .SelectMany(l => _Instructions(l.Next, f.End)
                .TakeWhile(s => s.Flow == PpcFlow.Jump && s.Condition is null && s.Code.Length == 0)
                .Select(s => s.Address));
        return pointers.Concat(slots);
    }
}
