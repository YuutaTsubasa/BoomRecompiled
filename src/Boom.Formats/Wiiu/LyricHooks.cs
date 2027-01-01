namespace Boom.Formats.Wiiu;

public static class LyricHooks
{
    private readonly record struct Site(string Name, uint Size, uint Pc);

    public const uint OFF = 0, UPDATE = 0x032135C8, HIT = 0x0321849C, THROW = 0x031D43F4;
    public const uint REACTION = 0x031D5C6C, SWITCH = 0x03328A1C, BUDDY = 0x0322C52C;
    public const uint LAUNCH = 0x03280358, HANG = 0x0328EA68, RAMP = 0x033241A8, DROP = 0x0328EBC0;
    public const uint ZIPWIRE = 0x0320F218, ZIPLINE = 0x0320996C;

    private const uint HIT_START = 0x03218444, THROW_START = 0x031D40EC;
    private const uint SWITCH_START = 0x03328910, BUDDY_START = 0x0322C4FC;
    private const uint PLAYER = 0x031F57A8, ROSTER = 0x031F57B0, STOMP = 0x031F6580;
    private const uint ENTITY = 0x020F9BE8, BUNGEE = 0x0328309C;
    private const uint ROAD = 0x032804DC, PAD = 0x032807BC, SCENE = 0x031F74C4, INPUT = 0x03263E10;
    private const string COMPANION = "__15CBrbAICompanionF";
    private static readonly Dictionary<uint, Site> SITES = new()
    {
        [UPDATE] = new("StateUpdate" + COMPANION + "f", 6028, UPDATE),
        [HIT_START] = new("HitDelivery" + COMPANION + "v", 428, HIT),
        [THROW_START] = new("Throw__14CAnimatedEnemyFUiT117Vec3_tpl__tm__2_f", 876, THROW),
        [REACTION] = new("HitReaction__14CAnimatedEnemyFv", 1808, REACTION),
        [SWITCH_START] = new("Trigger__16CBrbTargetSwitchFP15BrbDamageStruct", 784, SWITCH),
        [BUDDY_START] = new("CompleteTarget__12CBRBBuddyBotFv", 56, BUDDY),
        [LAUNCH] = new("ApplyInitialBouncePadVelocity" + COMPANION + "v", 388, LAUNCH),
        [ROAD] = new("StartJumpPadOnRoad" + COMPANION + "RC11JumpPadData", 456, OFF),
        [PAD] = new("StartJumpPadAnim" + COMPANION + "RC11JumpPadData", 1116, OFF),
        [SCENE] = new("OnBeginCutScene" + COMPANION + "i", 72, OFF),
        [INPUT] = new("Set_InputControlAvail_UI__14BrbPlayerInputSFUib", 24, OFF),
        [HANG] = new("StateUpdate_WallHang" + COMPANION + "f", 324, HANG),
        [DROP] = new("StateExit_WallHang" + COMPANION + "17BRBCharacterState", 120, DROP),
        [RAMP] = new("UpdatePlayerMovement__13CBrbSonicRampFP15CBrbAICompanionR17Vec3_tpl__tm__2_f", 1276, RAMP),
        [ZIPWIRE] = new("StateUpdate_Zipwire" + COMPANION + "v", 3796, ZIPWIRE),
        [ZIPLINE] = new("UpdateMovement_BungeeZipline" + COMPANION + "v", 164, ZIPLINE),
        [PLAYER] = new("IsPlayerControlled__15CBrbAICompanionCFv", 8, OFF),
        [ROSTER] = new("GetHumanCount__15CBrbAICompanionSFv", 76, OFF),
        [STOMP] = new("IsInStomp__15CBrbAICompanionCFv", 36, OFF),
        [ENTITY] = new("GetId__7CEntityCFv", 8, OFF),
        [BUNGEE] = new("ThrowCombatBungeeTarget__12BRBCharacterFv", 276, OFF)
    };

    public static bool Supported(IEnumerable<RplSymbol> symbols) =>
        symbols.Where(s => SITES.TryGetValue(s.Value, out var site) && site.Name == s.Name && site.Size == s.Size)
            .Select(s => s.Value).Distinct().Count() == SITES.Count;

    public static uint Find(uint start, uint size, string name) =>
        SITES.TryGetValue(start, out var site) && site.Size == size && site.Name == name ? site.Pc : OFF;
}
