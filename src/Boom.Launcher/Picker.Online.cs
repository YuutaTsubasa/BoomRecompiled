using SDL;
using static SDL.SDL_Scancode;

namespace Boom.Launcher;

internal sealed unsafe partial class Picker
{
    private const string ONLINE_LABEL = "LAN Play", LOCAL_PLAY = "Local Play", CREATE_ROOM = "Host LAN Game", JOIN_ROOM = "Join LAN Game";
    private const string LOCAL_INFO = "Play here with up to two players in Story Mode or four in Team Challenges.";
    private const string HOST_INFO = "The game copies an invite to your clipboard at the main menu. Share it privately.";
    private const string GUEST_INFO = "Copy the host's invitation, then select Join LAN Game within two minutes.";
    private const string LOCAL_TAG = "OFFLINE", HOST_TAG = "HOST", GUEST_TAG = "GUEST";
    private const string ROOM_SETUP = "Choose and prepare Rise of Lyric in Games first.";
    private const string LAN_NOTE = "Use a trusted LAN. Both players need the same release and matching US game versions.";
    private const string LAN_WARNING = "Experimental LAN play starts a new game. Progress is lost on exit. Players may fall out of sync.";
    private const int ROOM_TOP = 231, ROOM_HEIGHT = 102, ROOM_STEP = 116, ROOM_LABEL_Y = 16;
    private const int ROOM_INFO_Y = 56, ROOM_LABEL_SIZE = 25, ROOM_TAG_X = 1140, ROOM_TAG_WIDTH = 130;
    private const int ROOM_TAG_Y = 39, ROOM_TEXT_WIDTH = 780, ROOM_WARNING_Y = 573;

    private static MenuAction _OnlineAction(ExtraPages extra) => extra.Actionable ? MenuAction.Play : MenuAction.None;

    private static SDL_Scancode _ClickOnline(ExtraPages extra, float x, float y)
    {
        if (x >= GUIDE_X + GUIDE_WIDTH || y < ROOM_TOP) return SDL_SCANCODE_UNKNOWN;

        int row = (int)(y - ROOM_TOP) / ROOM_STEP;
        if (row >= ExtraPages.ROOM_ACTIONS.Length || (y - ROOM_TOP) % ROOM_STEP >= ROOM_HEIGHT) return SDL_SCANCODE_UNKNOWN;

        extra.SelectRow(row);
        return SDL_SCANCODE_RETURN;
    }

    private void _DrawOnline(ExtraPages extra, uint accent)
    {
        Array.ForEach(ExtraPages.ROOM_ACTIONS, room =>
        {
            var (label, info, tag) = room switch
            {
                RoomAction.Create => (CREATE_ROOM, HOST_INFO, HOST_TAG),
                RoomAction.Join => (JOIN_ROOM, GUEST_INFO, GUEST_TAG),
                _ => (LOCAL_PLAY, LOCAL_INFO, LOCAL_TAG)
            };
            bool active = room == extra.Room;
            int y = ROOM_TOP + (int)room * ROOM_STEP;
            uint title = active ? INK : WHITE;
            uint text = active ? LOCK_FOCUSED : QUIET;
            _Box(GUIDE_X, y, GUIDE_WIDTH, ROOM_HEIGHT, active ? PAPER : INK, PANEL_ALPHA);
            if (active) _Box(GUIDE_X, y, SECTION_GAP, ROOM_HEIGHT, accent);
            _Text(GUIDE_X + LIST_INSET, y + ROOM_LABEL_Y, ROOM_LABEL_SIZE, label,
                extra.CanPlay(room) ? title : text, ROOM_TEXT_WIDTH, Face.ExtraBold, true);
            _Text(GUIDE_X + LIST_INSET, y + ROOM_INFO_Y, DATA_SIZE, info, text, ROOM_TEXT_WIDTH, alignLeft: true);
            _Text(ROOM_TAG_X, y + ROOM_TAG_Y, SECTION_SIZE, tag, active ? INK : accent, ROOM_TAG_WIDTH, Face.ExtraBold);
        });
        _Text(GUIDE_X, ROOM_WARNING_Y, NOTE_SIZE, LAN_WARNING, accent, GUIDE_WIDTH, Face.ExtraBold, true);
        var note = extra.CanPlay(RoomAction.Create) ? LAN_NOTE : ROOM_SETUP;
        _Text(GUIDE_X, NOTE_TOP, NOTE_SIZE, note, QUIET, GUIDE_WIDTH, alignLeft: true);
    }
}
