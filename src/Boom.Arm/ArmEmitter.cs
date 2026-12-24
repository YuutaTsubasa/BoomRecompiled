using System.Text;
using static BitHelper;
using static Boom.Arm.ArmFields;
using static System.String;

namespace Boom.Arm;

public sealed partial class ArmEmitter(ArmDiscovery discovery)
{
    private const string ARM_NAME = "F_{0:X8}A";
    private const string THUMB_NAME = "F_{0:X8}T";
    private const string HEADER = "    public static void {0}(Cpu c)\n    {{\n";
    private const string TRACE = "        if (Guest.Tracing) Guest.Trace(c, 0x{0:X}u);\n";
    private const string PREEMPT = "        if (AppCore.PreemptPending) Kernel.Preempt();\n";
    private const string JUMP_LINE = "        goto L_{0:X8};\n";
    private const string TAIL_LINE = "        {0}\n";
    private const string LABEL = "    L_{0:X8}:\n";
    private const string INDENT = "        ";
    private const string SPACE = " ";
    private const string CONDITIONAL = "if ({0}) {{ {1}{2} }}";
    private const string END = "    }\n";
    private const string CHECK_RETURN = "c.PushReturn(0x{0:X}u); {1} c.PopReturn(); if (c.Npc != 0x{0:X}u) {{ if (Guest.Unwind(c, 0x{0:X}u)) return; Guest.Dispatch(c, c.Npc); return; }}";
    private const string RETURN = "return;";
    private const string TAIL_RETURN = " return;";
    private const string DIRECT = "{0}(c);";
    private const string DISPATCH = "Guest.Dispatch(c, 0x{0:X}u);";
    private const string INDIRECT = "Guest.Dispatch(c, c.Npc);";
    private const string JUMP = "goto L_{0:X8};";
    private const char NEW_LINE = '\n';

    public static string Name(uint tagged) =>
        Format(HasAny(tagged, THUMB_TAG) ? THUMB_NAME : ARM_NAME, Untag(tagged));

    private List<Lifted> _Body(uint entry)
    {
        var seen = new Dictionary<uint, Lifted>();
        var pending = new Stack<uint>([entry]);
        Stack<uint> Visit(Stack<uint> work, uint at)
        {
            if (!discovery.Insns.TryGetValue(at, out var l) || !seen.TryAdd(Untag(at), l)) return work;

            var callReturn = discovery.ComputedCallReturn(l);
            if (l.Flow == Flow.Jump && callReturn is null && !discovery.Functions.Contains(l.Target)) work.Push(l.Target);
            if (callReturn is { } ret) work.Push(ret);
            if (_FallsThrough(l)) work.Push(Successor(l));
            return work;
        }

        Pending(pending).Aggregate(pending, Visit);
        return seen.Values.OrderBy(l => l.Address).ToList();
    }

    private static bool _FallsThrough(Lifted l) =>
        l.IsConditional || l.Flow is Flow.Next or Flow.Call or Flow.IndirectCall;

    private uint? _LocalTarget(Lifted l)
    {
        if (discovery.ComputedCallReturn(l) is { } ret) return ret;

        return l.Flow == Flow.Jump && !discovery.Functions.Contains(l.Target) ? Untag(l.Target) : null;
    }

    public string EmitFunction(uint entry)
    {
        var body = _Body(entry);
        var addresses = body.Select(l => l.Address).ToHashSet();
        var labels = body.Select(_LocalTarget).OfType<uint>().Where(addresses.Contains).ToHashSet();
        var gaps = body.Where((l, i) => _FallsThrough(l)
            && (i + 1 >= body.Count || body[i + 1].Address != l.NextAddress)).ToHashSet();
        labels.UnionWith(gaps.Select(l => l.NextAddress).Where(addresses.Contains));

        var sb = new StringBuilder().AppendFormat(HEADER, Name(entry)).AppendFormat(TRACE, entry).Append(PREEMPT);
        var start = Untag(entry);
        if (start != body.FirstOrDefault().Address)
        {
            sb.AppendFormat(JUMP_LINE, start);
            labels.Add(start);
        }

        body.ForEach(l =>
        {
            if (labels.Contains(l.Address)) sb.AppendFormat(LABEL, l.Address);
            _Append(sb, l, addresses);
            if (gaps.Contains(l)) _Continue(sb, l, addresses);
        });

        return sb.Append(END).ToString();
    }

    private void _Append(StringBuilder sb, Lifted l, HashSet<uint> addresses)
    {
        var transfer = _Transfer(l, addresses);
        var code = l.Code.Length > 0 ? l.Code + SPACE : string.Empty;
        sb.Append(INDENT);
        if (l.IsConditional) sb.AppendFormat(CONDITIONAL, Emit.Cond(l.Cond), code, transfer);
        else sb.Append(code).Append(transfer);
        sb.Append(NEW_LINE);
    }

    private void _Continue(StringBuilder sb, Lifted l, HashSet<uint> addresses)
    {
        if (addresses.Contains(l.NextAddress)) sb.AppendFormat(JUMP_LINE, l.NextAddress);
        else sb.AppendFormat(TAIL_LINE, _TailCall(Successor(l)));
    }

    private string _Call(uint target) => discovery.Functions.Contains(target)
        ? Format(DIRECT, Name(target))
        : Format(DISPATCH, target);

    private string _TailCall(uint target) => _Call(target) + TAIL_RETURN;

    private string _Computed(uint ret, string call, HashSet<uint> addresses) =>
        Format(CHECK_RETURN, ret, call) + SPACE + (addresses.Contains(ret) ? Format(JUMP, ret) : _TailCall(ret));

    private string _Transfer(Lifted l, HashSet<uint> addresses) => l.Flow switch
    {
        Flow.Jump when discovery.ComputedCallReturn(l) is { } ret => _Computed(ret, _Call(l.Target), addresses),
        Flow.Jump when addresses.Contains(Untag(l.Target)) && !discovery.Functions.Contains(l.Target) =>
            Format(JUMP, Untag(l.Target)),
        Flow.Jump => _TailCall(l.Target),
        Flow.Call => Format(CHECK_RETURN, Successor(l), _Call(l.Target)),
        Flow.IndirectCall => Format(CHECK_RETURN, Successor(l), INDIRECT),
        Flow.IndirectJump when discovery.ComputedCallReturn(l) is { } ret => _Computed(ret, INDIRECT, addresses),
        Flow.IndirectJump => INDIRECT + TAIL_RETURN,
        Flow.Return => RETURN,
        _ => string.Empty,
    };
}
