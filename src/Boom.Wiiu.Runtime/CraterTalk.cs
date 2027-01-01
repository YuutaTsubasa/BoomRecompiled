using Boom.Formats.Wiiu;
using static BitHelper;

namespace Boom.Wiiu;

internal static class CraterTalk
{
    internal const uint SEQUENCE = 0x027BA578, DIALOG = 0x034917C4;
    private const uint SYSTEM = 0x02C795CC, ENTITY = 0x0210FC94, HIDDEN = 0x020FBFDC, OUTPUT = 0x0275EE30;
    private const string EVENT = "FQ2_9IFlowNode10EFlowEventPQ2_9IFlowNode15SActivationInfo";
    private const string SEQUENCE_NAME = "ProcessEvent__18CPlaySequence_Node" + EVENT;
    private const string DIALOG_NAME = "ProcessEvent__22CFlowRequestDialogLine" + EVENT;
    private const string SYSTEM_NAME = "GetIEntitySystem__7CSystemFv", ENTITY_NAME = "GetEntity__13CEntitySystemCFUi";
    private const string HIDDEN_NAME = "IsHidden__7CEntityCFv";
    private const string OUTPUT_NAME = "ActivateOutput__tm__2_b__21CFlowBaseNodeInternalFPQ2_9IFlowNode15SActivationInfoiRCZ1Z_v";
    private const uint SEQUENCE_SIZE = 812, DIALOG_SIZE = 920, GETTER_SIZE = 12, ENTITY_SIZE = 4, OUTPUT_SIZE = 68;
    private const uint INPUTS = 16, PORT = 8, VALUE = 4, LINE = 6 * PORT + VALUE, ACTIVATED = 2;
    private const uint POKEY = 668, NAME = 180, ACTIVATE = 1, FINISHED = 2, FRAME = 32, RESULT = 8, NONE = 0;
    private const byte TRUE = 1;
    private static readonly byte[] TALK = "JellyTalk_01\0"u8.ToArray();
    private static readonly byte[] FIRST_LINE = "Sounds:vo_hub2:HB2_12122_1_Pokey_x_x_Take-the-Roa\0"u8.ToArray();
    private static readonly byte[] ACTOR = "S07_NPC_Pokey\0"u8.ToArray();
    private static bool _supported;

    internal static void Configure(IReadOnlyList<RplSymbol> symbols)
    {
        bool Matches(uint address, uint size, string name) =>
            Guest.HasFunction(address) && symbols.Any(s => s.Value == address && s.Size == size && s.Name == name);
        _supported = Matches(SEQUENCE, SEQUENCE_SIZE, SEQUENCE_NAME) && Matches(DIALOG, DIALOG_SIZE, DIALOG_NAME)
            && Matches(SYSTEM, GETTER_SIZE, SYSTEM_NAME) && Matches(ENTITY, ENTITY_SIZE, ENTITY_NAME)
            && Matches(HIDDEN, GETTER_SIZE, HIDDEN_NAME) && Matches(OUTPUT, OUTPUT_SIZE, OUTPUT_NAME);
    }

    private static bool _Matches(uint address, byte[] name) =>
        M.IsMapped(address, (uint)name.Length) && M.Span(address, name.Length).SequenceEqual(name);

    private static bool _Request(uint target, uint info)
    {
        if (!M.IsMapped(info, INPUTS + VALUE)) return false;

        var ports = M.R32(info + INPUTS);
        if (target == SEQUENCE)
            return M.IsMapped(ports, PORT + VALUE) && HasAny(M.R32(ports + PORT), ACTIVATED)
                && _Matches(M.R32(ports + VALUE), TALK);

        return M.IsMapped(ports, LINE + VALUE) && HasAny(M.R32(ports), ACTIVATED) &&
            M.R32(ports + VALUE) == POKEY && _Matches(M.R32(ports + LINE), FIRST_LINE);
    }

    internal static bool Intercept(Cpu cpu, uint target)
    {
        if (!_supported || cpu.r4 != ACTIVATE || !_Request(target, cpu.r5) || cpu.r1 < FRAME ||
            !M.IsMapped(cpu.r1 - FRAME, FRAME)) return false;

        var call = new Cpu { r1 = cpu.r1 - FRAME, r2 = cpu.r2, r13 = cpu.r13, Thread = cpu.Thread, Core = cpu.Core };
        var system = Guest.Call(call, SYSTEM);
        if (system == NONE) return false;

        var actor = Guest.Call(call, ENTITY, system, POKEY);
        if (!M.IsMapped(actor, NAME + VALUE) || !_Matches(M.R32(actor + NAME), ACTOR) ||
            Guest.Call(call, HIDDEN, actor) == NONE) return false;

        if (target == SEQUENCE)
        {
            var result = call.r1 + RESULT;
            M.W8(result, TRUE);
            Guest.Call(call, OUTPUT, cpu.r3, cpu.r5, FINISHED, result);
        }

        return true;
    }
}
