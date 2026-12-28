using Boom.Formats.Ctr;

namespace Boom.Ctr;

internal static class WiiUConnect
{
    private const uint SLOT_BYTES = sizeof(uint);
    private const uint NETWORK = 0x46F4E0, ERROR = 1, CANCEL = 0x24, SLOT = 0x108;
    private const uint US_MANAGER = 0x3A0A4C, EU_MANAGER = 0x3A0A48, MANAGER_POINTER = 0x185DB0;
    private const uint MENUS = 0x43F920, COUNT = 8, ENTRY_BYTES = 16, LINK_MENU = 12;
    private const uint SEARCH = 2, NONE = 0, LAST_INDEX = 1;
    private const byte CLEANUP = 5, OK = 0, FAILED = 3;
    private const string LINKED = "[link] Selected Shattered Crystal save for Rise of Lyric.";
    private const string FAILURE = "[link] Could not store Shattered Crystal slot.";
    private static uint _manager;

    internal static void Configure(ulong id, uint end)
    {
        _manager = id switch
        {
            Guest.CRYSTAL_ID => US_MANAGER,
            Guest.CRYSTAL_EU_ID => EU_MANAGER,
            _ => NONE
        };
        if (_manager == NONE || end > NETWORK + CANCEL && M.R32(MANAGER_POINTER) == _manager) return;

        _manager = NONE;
    }

    private static bool _Active()
    {
        uint count = M.R16(MENUS + COUNT);
        if (count == NONE) return false;

        uint entries = M.R32(MENUS);
        uint offset = ENTRY_BYTES * (count - LAST_INDEX);
        return entries <= uint.MaxValue - offset && M.Region(entries + offset).Size != NONE
            && M.R8(entries + offset) == LINK_MENU;
    }

    internal static void Update()
    {
        if (_manager == NONE || M.R8(NETWORK) != SEARCH || M.R8(NETWORK + CANCEL) != NONE || !_Active()) return;

        uint address = M.R32(_manager);
        if (address < Runtime.HEAP_BASE || address > uint.MaxValue - SLOT - SLOT_BYTES
            || M.Region(address + SLOT).Size == NONE || M.Region(address + SLOT + SLOT_BYTES - LAST_INDEX).Size == NONE) return;

        uint slot = M.R32(address + SLOT);
        bool linked = CrystalSlot.Select(Environment.CurrentDirectory, slot);
        M.W8(NETWORK + ERROR, linked ? OK : FAILED);
        M.W8(NETWORK, CLEANUP);
        Runtime.Log(linked ? LINKED : FAILURE);
    }
}
