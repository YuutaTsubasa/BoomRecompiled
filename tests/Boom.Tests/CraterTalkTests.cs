using System.Text;
using Boom.Formats.Wiiu;
using Boom.Wiiu;
using static Boom.Tests.Check;

namespace Boom.Tests;

internal static unsafe class CraterTalkTests
{
    private const uint PAGE = Runtime.DEFAULT_HEAP_START, SIZE = 65536, STACK = PAGE + SIZE;
    private const uint INFO = PAGE + 256, PORTS = PAGE + 512, ACTOR = PAGE + 1024, LABEL = PAGE + 1536;
    private const uint TEXT = PAGE + 2048, SYSTEM = PAGE + 3072, NODE = PAGE + 4096;
    private const uint INPUTS = 16, TRIGGER = 8, NAME = 180, VALUE = 4, SOUND = 52, POKEY = 668;
    private const uint NONE = 0, TRUE = 1, ONCE = 1, ACTIVATE = 1, ACTIVATED = 2, FINISHED = 2;
    private const string TALK = "JellyTalk_01\0", ATTACK = "S07_HP_attack_intro\0", NPC = "S07_NPC_Pokey\0";
    private const string LINE = "Sounds:vo_hub2:HB2_12122_1_Pokey_x_x_Take-the-Roa\0";
    private const string EVENT = "FQ2_9IFlowNode10EFlowEventPQ2_9IFlowNode15SActivationInfo";
    private static readonly RplSymbol[] SYMBOLS =
    [
        new("IsHidden__7CEntityCFv", 0x020FBFDC, 12, 0, 0),
        new("GetEntity__13CEntitySystemCFUi", 0x0210FC94, 4, 0, 0),
        new("ActivateOutput__tm__2_b__21CFlowBaseNodeInternalFPQ2_9IFlowNode15SActivationInfoiRCZ1Z_v", 0x0275EE30, 68, 0, 0),
        new("ProcessEvent__18CPlaySequence_Node" + EVENT, CraterTalk.SEQUENCE, 812, 0, 0),
        new("GetIEntitySystem__7CSystemFv", 0x02C795CC, 12, 0, 0),
        new("ProcessEvent__22CFlowRequestDialogLine" + EVENT, CraterTalk.DIALOG, 920, 0, 0)
    ];
    private static uint _hidden, _finished, _actor;

    private static void _System(Cpu c) => c.r3 = SYSTEM;
    private static void _Actor(Cpu c) => c.r3 = c.r3 == SYSTEM && c.r4 == POKEY ? _actor : NONE;
    private static void _Hidden(Cpu c) => c.r3 = c.r3 == ACTOR ? _hidden : NONE;
    private static void _Unexpected(Cpu c) => Equal(NONE, c.r3);

    private static void _Output(Cpu c)
    {
        Equal(NODE, c.r3);
        Equal(INFO, c.r4);
        Equal(FINISHED, c.r5);
        Equal(TRUE, (uint)M.R8(c.r6));
        _finished++;
    }

    internal static void Conversation()
    {
        M.Initialize();
        M.Map(PAGE, SIZE);
        M.W32(INFO + INPUTS, PORTS);
        M.W32(ACTOR + NAME, LABEL);
        M.W32(PORTS + TRIGGER, ACTIVATED);
        M.W32(PORTS + VALUE, TEXT);
        M.W32(PORTS + SOUND, TEXT);
        var cpu = new Cpu { r1 = STACK, r3 = NODE, r4 = ACTIVATE, r5 = INFO };
        Guest.SetFunctions(SYMBOLS.Select(symbol => symbol.Value).ToArray(),
            [&_Hidden, &_Actor, &_Output, &_Unexpected, &_System, &_Unexpected]);
        try
        {
            _finished = NONE;
            _hidden = TRUE;
            _Write(TEXT, TALK);
            _Write(LABEL, NPC);
            CraterTalk.Configure([]);
            Equal(false, CraterTalk.Intercept(cpu, CraterTalk.SEQUENCE));
            CraterTalk.Configure(SYMBOLS);
            _Guards(cpu);
            Equal(true, CraterTalk.Intercept(cpu, CraterTalk.SEQUENCE));
            Equal(ONCE, _finished);
            Equal(STACK, cpu.r1);
            Equal(NODE, cpu.r3);
            _hidden = NONE;
            Equal(false, CraterTalk.Intercept(cpu, CraterTalk.SEQUENCE));
            _hidden = TRUE;
            _Write(TEXT, ATTACK);
            Equal(false, CraterTalk.Intercept(cpu, CraterTalk.SEQUENCE));
            _Dialogue(cpu);
            Equal(ONCE, _finished);
        }
        finally
        {
            CraterTalk.Configure([]);
            Guest.SetFunctions([], []);
        }
    }

    private static void _Guards(Cpu cpu)
    {
        _actor = NONE;
        Equal(false, CraterTalk.Intercept(cpu, CraterTalk.SEQUENCE));
        _actor = ACTOR;
        cpu.r4 = NONE;
        Equal(false, CraterTalk.Intercept(cpu, CraterTalk.SEQUENCE));
        cpu.r4 = ACTIVATE;
        M.W32(PORTS + TRIGGER, NONE);
        Equal(false, CraterTalk.Intercept(cpu, CraterTalk.SEQUENCE));
        M.W32(PORTS + TRIGGER, ACTIVATED);
        Equal(NONE, _finished);
    }

    private static void _Write(uint address, string text) =>
        Encoding.ASCII.GetBytes(text).CopyTo(M.Span(address, text.Length));

    private static void _Dialogue(Cpu cpu)
    {
        M.W32(PORTS, ACTIVATED);
        M.W32(PORTS + VALUE, POKEY);
        _Write(TEXT, LINE);
        Equal(true, CraterTalk.Intercept(cpu, CraterTalk.DIALOG));
        M.W32(PORTS, NONE);
        Equal(false, CraterTalk.Intercept(cpu, CraterTalk.DIALOG));
        M.W32(PORTS, ACTIVATED);
        M.W32(PORTS + VALUE, NONE);
        Equal(false, CraterTalk.Intercept(cpu, CraterTalk.DIALOG));
        M.W32(PORTS + VALUE, POKEY);
        _hidden = NONE;
        Equal(false, CraterTalk.Intercept(cpu, CraterTalk.DIALOG));
        _hidden = TRUE;
        _Write(LABEL, ATTACK);
        Equal(false, CraterTalk.Intercept(cpu, CraterTalk.DIALOG));
        _Write(LABEL, NPC);
        _Write(TEXT, ATTACK);
        Equal(false, CraterTalk.Intercept(cpu, CraterTalk.DIALOG));
    }
}
