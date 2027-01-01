using System.Text;
using Boom.Formats.Wiiu;
using static System.String;

namespace Boom.Ppc;

public sealed partial class PpcEmitter(PpcProgram program, bool splitBuild = false, bool mobile = false)
{
    private const string FUNCTION_NAME = "F_{0:X8}";
    private const string FUNCTION_HEADER = "    /// <summary>{0}</summary>\n    public static void {1}(Cpu c)\n    {{\n";
    private const string FUNCTION_END = "    }\n";
    private const string SAVE_PREFIX = "_save";
    private const string RESTORE_PREFIX = "_rest";
    private const string CURRENT_FUNCTION = "        c.Fn = 0x{0:X}u;\n";
    private const string TRACE_ENTRY = "        if (FunctionTrace.On) FunctionTrace.Enter(0x{0:X}u);\n";
    private const string LYRIC_EVENT = "        Runtime.ObserveLyric(c, 0x{0:X}u);\n";
    private const string LABEL = "    L_{0:X8}:\n";
    private const string INDENT = "        ";
    private const char SPACE = ' ';
    private const char NEW_LINE = '\n';
    private const string GUARDED_TRANSFER = "if ({0}) {{ {1} }}";
    private const string DIRECT_CALL = "{0}(c);";
    private const string HUD_CONTROLS = "HUD_Enable_GameplayControls__14BRB_HUDManagerFb";
    private const string FORCE_IDLE = "ForceIdle__15CBrbAICompanionFv";
    private const string RESET_ATTACK = "!Runtime.KeepKnucklesAttack(c.r3, c.lr)";
    private const string INDEXED_CALL = "Guest.InvokeCompiled(c, {0});";
    private const string LOCAL_CALL = "F{0:D3}.{1}(c);";
    private const string DISPATCH = "Guest.Dispatch(c, 0x{0:X}u);";
    private const string TAIL_RETURN = " return;";
    private const string JUMP = "goto L_{0:X8};";
    private const string IMPORT_CALL = "Hle.Import(c, {0}); /* {1} */";
    private const string INDIRECT_CALL = "Guest.Dispatch(c, c.npc);";
    private const string RETURN = "return;";
    private const string SET_JUMP = "setjmp", LONG_JUMP = "longjmp";
    private const string UNWIND = "throw new GuestLongJump(c);";
    private const string SAVED_STACK = "        uint? stack_{0:X8} = null;\n";
    private const string SAVE_STACK = "stack_{0:X8} = c.r1; ";
    private const string RETRY = "        uint resume = 0;\n    retry:\n        try\n        {\n";
    private const string RESUME = "            if (resume == 0x{0:X}u) goto L_{0:X8};\n";
    private const string HANDLER = "        catch (GuestLongJump jump) when (jump.Targets(c, stack_{0:X8}, 0x{0:X}u))\n" +
                                   "        {{ resume = 0x{0:X}u; goto retry; }}\n";
    private const string TABLE_START = "switch (c.npc) { ";
    private const string TABLE_CASE = "case 0x{0:X}u: goto L_{0:X8}; ";
    private const string TABLE_END = "default: Guest.Dispatch(c, c.npc); return; }";

    private readonly Dictionary<string, int> _importIds = new();
    private readonly Dictionary<uint, int>? _slots = splitBuild || mobile
        ? program.Functions.Select((f, i) => (f.Start, i)).ToDictionary(pair => pair.Start, pair => pair.i)
        : null;
    public IReadOnlyDictionary<string, int> ImportIds => _importIds;
    public static string Name(uint address) => Format(FUNCTION_NAME, address);

    private int _ImportId(string name)
    {
        lock (_importIds)
        {
            if (!_importIds.TryGetValue(name, out var id)) _importIds[name] = id = _importIds.Count;
            return id;
        }
    }

    public string EmitFunction(PpcFunction f)
    {
        var sb = new StringBuilder();
        var labels = program.Labels(f);
        var tableTargets = program.JumpTableTargets(f).Distinct().ToArray();
        sb.AppendFormat(FUNCTION_HEADER, System.Security.SecurityElement.Escape(f.Name), Name(f.Start));
        if (!_IsRegisterHelper(f.Name)) sb.AppendFormat(CURRENT_FUNCTION, f.Start);
        sb.AppendFormat(TRACE_ENTRY, f.Start);

        var sites = program.Instructions(f).Where(i => i.Flow == PpcFlow.Call && _IsSetJump(i.Target))
            .Select(i => i.Next).ToArray();
        if (sites.Length > 0)
        {
            labels.UnionWith(sites);
            Array.ForEach(sites, pc => sb.AppendFormat(SAVED_STACK, pc));
            sb.Append(RETRY);
            Array.ForEach(sites, pc => sb.AppendFormat(RESUME, pc));
        }

        var observer = mobile ? LyricHooks.OFF : LyricHooks.Find(f.Start, f.End - f.Start, f.Name);
        var terminated = false;
        StringBuilder Emit(StringBuilder builder, PpcLifted instruction)
        {
            if (labels.Contains(instruction.Address)) builder.AppendFormat(LABEL, instruction.Address);
            if (observer == instruction.Address) builder.AppendFormat(LYRIC_EVENT, observer);
            builder.Append(INDENT);
            if (instruction.Code.Length > 0) builder.Append(instruction.Code).Append(SPACE);
            var transfer = _Transfer(f, instruction, tableTargets);
            terminated = _Terminates(instruction);
            return builder.Append(transfer).Append(NEW_LINE);
        }

        program.Instructions(f).Aggregate(sb, Emit);

        if (sites.Contains(f.End)) sb.AppendFormat(LABEL, f.End);
        if (!terminated) sb.Append(INDENT).Append(_TailCall(f, f.End)).Append(NEW_LINE);
        if (sites.Length > 0)
        {
            sb.Append(INDENT).Append(FUNCTION_END);
            Array.ForEach(sites, pc => sb.AppendFormat(HANDLER, pc));
        }

        return sb.Append(FUNCTION_END).ToString();
    }

    private bool _IsSetJump(uint target) =>
        program.ByStart.TryGetValue(target, out var function) && function.Name == SET_JUMP;

    private static bool _IsRegisterHelper(string name) =>
        name.StartsWith(SAVE_PREFIX) || name.StartsWith(RESTORE_PREFIX);

    private static bool _Terminates(PpcLifted instruction) =>
        instruction.Condition is null && instruction.Flow is
            PpcFlow.Jump or PpcFlow.Return or PpcFlow.IndirectJump or PpcFlow.Undefined ||
        instruction.Flow == PpcFlow.ImportCall && instruction.Note == PpcLifter.TAIL_CALL;

    private string _TailCall(PpcFunction from, uint target) => _Call(from, target) + TAIL_RETURN;

    private string _Call(PpcFunction from, uint target)
    {
        if (!program.ByStart.TryGetValue(target, out var callee)) return Format(DISPATCH, target);

        var call = _CompiledCall(from, target);
        return from.Name == HUD_CONTROLS && callee.Name == FORCE_IDLE
            ? Format(GUARDED_TRANSFER, RESET_ATTACK, call) : call;
    }

    private string _CompiledCall(PpcFunction from, uint target)
    {
        if (_slots == null) return Format(DIRECT_CALL, Name(target));

        var index = _slots[target];
        var chunk = index / DEFAULT_CHUNK_SIZE;
        return chunk / CHUNKS_PER_PROJECT == _slots[from.Start] / DEFAULT_CHUNK_SIZE / CHUNKS_PER_PROJECT
            ? Format(LOCAL_CALL, chunk, Name(target))
            : Format(mobile ? MOBILE_CALL : INDEXED_CALL, index);
    }

    private string _Transfer(PpcFunction f, PpcLifted instruction, uint[] tableTargets)
    {
        var target = instruction.Target;
        var transfer = instruction.Flow switch
        {
            PpcFlow.Jump => f.Contains(target) ? Format(JUMP, target) : _TailCall(f, target),
            PpcFlow.Call when _IsSetJump(target) => Format(SAVE_STACK, instruction.Next) + _Call(f, target),
            PpcFlow.Call => _Call(f, target),
            PpcFlow.ImportCall => _Import(instruction),
            PpcFlow.IndirectCall => INDIRECT_CALL,
            PpcFlow.Return => f.Name == LONG_JUMP ? UNWIND : RETURN,
            PpcFlow.IndirectJump => _IndirectJump(tableTargets),
            _ => string.Empty
        };
        if (instruction.Condition is null || transfer.Length == 0) return transfer;

        return Format(GUARDED_TRANSFER, instruction.Condition, transfer);
    }

    private string _Import(PpcLifted instruction)
    {
        var call = Format(IMPORT_CALL, _ImportId(instruction.Import!), instruction.Import);
        return instruction.Note == PpcLifter.TAIL_CALL ? call + TAIL_RETURN : call;
    }

    private static string _IndirectJump(uint[] tableTargets)
    {
        if (tableTargets.Length == 0) return INDIRECT_CALL + TAIL_RETURN;

        var result = new StringBuilder(TABLE_START);
        Array.ForEach(tableTargets, target => result.AppendFormat(TABLE_CASE, target));
        return result.Append(TABLE_END).ToString();
    }
}
