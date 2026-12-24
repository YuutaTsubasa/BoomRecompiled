using static BitHelper;
using static Boom.Arm.ArmFields;

namespace Boom.Arm;

public sealed partial class ArmDiscovery
{
    private sealed class Walk(uint entry)
    {
        public Stack<uint> Entries { get; } = new([entry]);
        public HashSet<uint> Seen { get; } = new();
        public List<uint> Calls { get; } = new();
    }

    private const int MIN_PASS = 1;
    private const int MAX_PASSES = 16;
    private const int THUMB_PROXIMITY = 8;
    private const int MAX_LINEAR_WORDS = 64;
    private const int CALL_LOOKBACK = 5;
    private const int CLASS_PAIR_SHIFT = 26;
    private const int CLASS_PAIR_MASK = 3;
    private const uint ADR_MASK = 0xFFFF0000;
    private const uint ADD_PC = 0xE28F0000;
    private const uint SUB_PC = 0xE24F0000;
    private const uint OPERAND_MASK = 0xFFFFF000;
    private const uint BX_MASK = 0xFFFFFFF0;
    private const uint BX = 0xE12FFF10;
    private const uint MOV_LR_PC = 0xE1A0E00F;
    private const uint ADD_LR = 0xE28EE000;
    private const uint SUB_LR = 0xE24EE000;
    private const uint ADD_LR_PC = 0xE28FE000;
    private const uint NO_ADJUSTMENT = 0;
    private const string AFTER_RETURN_OPTION = "BOOM_AFTER_RETURN";
    private const string COMPUTED_CALL_OPTION = "BOOM_NO_COMPUTED_CALL";
    private const string ENABLED = "1";
    private static readonly bool NO_COMPUTED_CALLS =
        Environment.GetEnvironmentVariable(COMPUTED_CALL_OPTION) == ENABLED;

    public CodeImage Image { get; }
    public SortedSet<uint> Functions { get; } = new();
    public Dictionary<uint, Lifted> Insns { get; } = new();
    public List<uint> Conflicts { get; } = new();
    public int SwitchTargets { get; private set; }
    public int AdrTargets { get; private set; }
    public int AfterReturn { get; private set; }

    public ArmDiscovery(CodeImage image, IEnumerable<uint> seeds)
    {
        Image = image;
        var work = new Stack<uint>(seeds.Where(Functions.Add));
        _Discover(work, MAX_PASSES);
    }

    private void _Discover(Stack<uint> work, int remaining)
    {
        Pending(work).SelectMany(_Walk)
            .Where(call => Image.InText(Untag(call)) && Functions.Add(call))
            .Aggregate(work, _Schedule);
        if (Environment.GetEnvironmentVariable(AFTER_RETURN_OPTION) != ENABLED) return;

        Insns.Values.Where(_AfterReturn).Select(l => l.NextAddress).Where(Functions.Add).Aggregate(work, _Schedule);
        AfterReturn += work.Count;
        if (work.Count == 0 || remaining <= MIN_PASS) return;

        _Discover(work, remaining - 1);
    }

    private static Stack<uint> _Schedule(Stack<uint> pending, uint address)
    {
        pending.Push(address);
        return pending;
    }

    private static bool _Stops(Lifted l) =>
        !l.IsConditional && l.Flow is Flow.Return or Flow.Jump or Flow.IndirectJump;

    private bool _AfterReturn(Lifted l) =>
        !l.Thumb && _Stops(l) && !Insns.ContainsKey(l.NextAddress) && !Insns.ContainsKey(Thumb(l.NextAddress))
        && !_NearThumb(l.Address) && LooksLikeArmFunction(l.NextAddress) && !_RunsIntoThumb(l.NextAddress);

    private bool _NearThumb(uint address) =>
        Enumerable.Sequence(-THUMB_PROXIMITY, THUMB_PROXIMITY, THUMB_SIZE)
            .Any(delta => Insns.ContainsKey(Thumb((uint)(address + delta))));

    private bool _RunsIntoThumb(uint address) => _Scan(address, MAX_LINEAR_WORDS, findThumb: true);

    private bool _Scan(uint address, int remaining, bool findThumb)
    {
        if (remaining == 0) return !findThumb;

        if (!Image.InText(address)) return false;

        if (findThumb && _NearThumb(address)) return true;

        var l = ArmLifter.Lift(Image, address);
        if (!findThumb && l.Flow == Flow.Undefined) return false;

        if (_Stops(l)) return !findThumb;

        return _Scan(l.NextAddress, remaining - 1, findThumb);
    }

    public Lifted Lift(uint taggedAddress) => HasAny(taggedAddress, THUMB_TAG)
        ? ThumbLifter.Lift(Image, Untag(taggedAddress))
        : ArmLifter.Lift(Image, taggedAddress);

    private uint? _AdrTarget(uint a)
    {
        var word = Image.Read32(a);
        if (Extract(word, RD_SHIFT, REGISTER_MASK) == PC) return null;

        var target = _AdrValue(a, word);
        return target is { } value && LooksLikeArmFunction(value) ? value : null;
    }

    private static uint? _AdrValue(uint address, uint word) => Mask(word, ADR_MASK) switch
    {
        ADD_PC => address + ARM_PC_BIAS + RotatedImmediate(word),
        SUB_PC => address + ARM_PC_BIAS - RotatedImmediate(word),
        _ => null
    };

    public bool LooksLikeArmFunction(uint v) =>
        !HasAny(v, WORD_ALIGNMENT) && Image.InText(v) && ShiftRight(Image.Read32(v), CONDITION_SHIFT) == Lifted.ALWAYS
        && _LooksLikeArmCode(v);

    private bool _LooksLikeArmCode(uint address) =>
        !HasAny(address, WORD_ALIGNMENT) && _Scan(address, MAX_LINEAR_WORDS, findThumb: false);

    private uint? _ArmVeneer(uint a)
    {
        if (!Image.InText(a - ARM_SIZE)) return null;

        var bx = Image.Read32(a);
        if (Mask(bx, BX_MASK) != BX) return null;

        var rx = Mask(bx, REGISTER_MASK);
        var add = Image.Read32(a - ARM_SIZE);
        if (Mask(add, OPERAND_MASK) != Combine(ADD_PC, ShiftLeft(rx, RD_SHIFT))) return null;

        var target = a + ARM_SIZE + RotatedImmediate(add);
        return Image.InText(Untag(target)) ? target : null;
    }

    private IEnumerable<uint> _Before(uint a, int count) =>
        Enumerable.Range(0, count).Select(i => a - (uint)(i + 1) * ARM_SIZE)
            .TakeWhile(p => p >= a - count * (uint)ARM_SIZE && Image.InText(p));

    public uint? ComputedCallReturn(Lifted l)
    {
        if (l.Thumb || l.Flow is not (Flow.IndirectJump or Flow.Jump) || NO_COMPUTED_CALLS) return null;

        var adjust = NO_ADJUSTMENT;
        bool Adjust(uint p)
        {
            var word = Image.Read32(p);
            switch (Mask(word, OPERAND_MASK))
            {
                case ADD_LR: adjust += RotatedImmediate(word); return true;
                case SUB_LR: adjust -= RotatedImmediate(word); return true;
                default: return !_WritesLink(word);
            }
        }

        var source = _Before(l.Address, CALL_LOOKBACK).SkipWhile(Adjust).Cast<uint?>().FirstOrDefault();
        if (source is not { } position) return null;

        var instruction = Image.Read32(position);
        if (instruction == MOV_LR_PC)
            return position + ARM_PC_BIAS == l.Address + ARM_SIZE && adjust == 0 ? l.Address + ARM_SIZE : null;

        if (Mask(instruction, OPERAND_MASK) != ADD_LR_PC) return null;

        var ret = position + ARM_PC_BIAS + RotatedImmediate(instruction) + adjust;
        return ret > l.Address && Image.InText(ret) ? ret : null;
    }

    private static bool _WritesLink(uint word)
    {
        var group = Extract(word, CLASS_SHIFT, CLASS_MASK);
        var pair = Extract(word, CLASS_PAIR_SHIFT, CLASS_PAIR_MASK);
        var load = Extract(word, LOAD_BIT, SET_BIT) == SET_BIT;
        return group == BRANCH_CLASS && Extract(word, LINK_BIT, SET_BIT) == SET_BIT
            || ShiftRight(word, CONDITION_SHIFT) == EXTENDED_CONDITION
            || Extract(word, RD_SHIFT, REGISTER_MASK) == LR && (pair == 0 || pair == SET_BIT && load)
            || group == MULTIPLE_CLASS && load && HasAny(word, LR_MASK);
    }

    private List<uint> _Walk(uint entry)
    {
        var walk = new Walk(entry);
        Pending(walk.Entries).Aggregate(walk, _Visit);
        return walk.Calls;
    }

    private Walk _Visit(Walk walk, uint at)
    {
        if (!Image.InText(Untag(at)) || !walk.Seen.Add(at)) return walk;

        if (!Insns.TryGetValue(at, out var l))
        {
            l = Lift(at);
            Insns[at] = l;
            if (Insns.ContainsKey(Xor(at, THUMB_TAG))) Conflicts.Add(at);
        }

        if (_Follow(walk, l) || l.IsConditional) walk.Entries.Push(Successor(l));
        return walk;
    }

    private bool _Follow(Walk walk, Lifted l)
    {
        switch (l.Flow)
        {
            case Flow.Next:
                if (!l.Thumb && _AdrTarget(l.Address) is { } adr)
                {
                    walk.Calls.Add(adr);
                    AdrTargets++;
                }

                return true;
            case Flow.Jump when ComputedCallReturn(l) is { } callReturn:
                walk.Calls.Add(l.Target);
                walk.Entries.Push(callReturn);
                return false;
            case Flow.Jump:
                if (!Functions.Contains(l.Target)) walk.Entries.Push(l.Target);
                return false;
            case Flow.Call:
                walk.Calls.Add(l.Target);
                return true;
            case Flow.IndirectCall:
                return true;
            case Flow.IndirectJump:
                _Indirect(walk, l);
                return false;
            default:
                return false;
        }
    }

    private void _Indirect(Walk walk, Lifted l)
    {
        if (ComputedCallReturn(l) is { } ret) walk.Entries.Push(ret);
        if (!l.Thumb && _ArmVeneer(l.Address) is { } veneer)
        {
            walk.Calls.Add(veneer);
            return;
        }

        var count = walk.Calls.Count;
        walk.Calls.AddRange(l.Thumb ? _ThumbSwitch(l.Address) : _ArmRelativeTable(l.Address));
        SwitchTargets += walk.Calls.Count - count;
    }
}
