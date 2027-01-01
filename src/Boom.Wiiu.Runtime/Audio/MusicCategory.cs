using Boom.Formats.Wiiu;
using Boom.Launcher;

namespace Boom.Wiiu.Audio;

internal sealed class MusicCategory
{
    private const uint CONFIG = 0x106910F4, CATEGORIES = 0x1068FF38, REGISTERED = 0x44, LIST = 12;
    private const uint LOOKUP = 0x041131D4, PLAYING = 0x0408BA94, VOLUME = 0x0408C9B0, SET = 0x0408CA08;
    private const string LOOKUP_NAME = "criAtomConfig_GetCategoryIndexByName", COUNT_NAME = "criAtomExCategory_GetNumPlaybackCues";
    private const string GET_NAME = "criAtomExCategory_GetVolume", SET_NAME = "criAtomExCategory_SetVolume";
    private const string MUSIC = "volume_music_master", DIALOGUE = "volume_dialogue_master";
    private const uint NAME_SIZE = 32, MUSIC_INDEX = 7, DIALOGUE_INDEX = 9;
    private const int INTERVAL = 4, FIRST = 0;
    private const uint NONE = 0, WORD = sizeof(uint);
    private uint _names, _current;
    private int _ticks;
    private MusicLevel _level;

    internal static MusicCategory? Create(IReadOnlyList<RplSymbol> symbols)
    {
        bool Matches(string name, uint address) =>
            Guest.HasFunction(address) && symbols.Any(s => s.Value == address && s.Name == name);
        if (!Matches(LOOKUP_NAME, LOOKUP) || !Matches(COUNT_NAME, PLAYING) ||
            !Matches(GET_NAME, VOLUME) || !Matches(SET_NAME, SET)) return null;

        return new();
    }

    internal void Update(Cpu cpu)
    {
        if (++_ticks < INTERVAL) return;

        _ticks = FIRST;
        if (!GameOverlay.MusicEnabled && !_level.Reduced) return;

        var config = M.R32(CONFIG);
        var table = M.R32(CATEGORIES);
        if (!M.IsMapped(config, REGISTERED + WORD) || M.R32(config + REGISTERED) == NONE ||
            !M.IsMapped(table, LIST + WORD) || M.R32(table + LIST) == NONE)
        {
            _current = NONE;
            _level = default;
            return;
        }

        var list = M.R32(table + LIST);
        if (_current != list && !_Bind(cpu, list)) return;

        var speaking = GameOverlay.DialogueEnabled && Guest.Call(cpu, PLAYING, DIALOGUE_INDEX) != NONE;
        var gain = GameOverlay.MusicGain(speaking);
        if (gain == MusicOptions.UNITY && !_level.Reduced) return;

        Guest.Call(cpu, VOLUME, MUSIC_INDEX);
        var volume = (float)cpu.f1;
        var target = _level.Apply(volume, gain);
        if (target == volume) return;

        cpu.f1 = target;
        Guest.Call(cpu, SET, MUSIC_INDEX);
    }

    private bool _Bind(Cpu cpu, uint list)
    {
        if (_names == NONE)
        {
            _names = SystemHeap.Alloc(NAME_SIZE + NAME_SIZE);
            M.WriteCString(_names, MUSIC);
            M.WriteCString(_names + NAME_SIZE, DIALOGUE);
        }

        if (Guest.Call(cpu, LOOKUP, _names) != MUSIC_INDEX ||
            Guest.Call(cpu, LOOKUP, _names + NAME_SIZE) != DIALOGUE_INDEX) return false;

        _current = list;
        _level = default;
        return true;
    }
}
