using SDL;
using static SDL.SDL_Scancode;

namespace Boom.Launcher;

internal sealed unsafe partial class Picker
{
    private const string ONLINE_LABEL = "Online Play", LOCAL_PLAY = "Local Play", CREATE_ROOM = "Create Room", JOIN_ROOM = "Join Room";
    private const string LOCAL_INFO = "Play on this computer with your usual controllers.";
    private const string HOST_INFO = "Start the game and invite friends from your browser.";
    private const string GUEST_INFO = "Open the guest page in your browser. No local game required.";
    private const string LOCAL_TAG = "OFFLINE", HOST_TAG = "HOST", GUEST_TAG = "GUEST";
    private const string ROOM_SETUP = "Choose and prepare Rise of Lyric in Games before playing locally or hosting.";
    private const string HOST_NOTE = "Leave guest slots Disabled in Controls. Hosting ends when the game closes.";
    private const string GUEST_NOTE = "Ask the host for an invitation. Use a keyboard or a standard controller.";
    private const string LOCAL_NOTE = "Story Mode supports two players. Team Challenges supports up to four.";
    private const int ROOM_TOP = 231, ROOM_HEIGHT = 102, ROOM_STEP = 116, ROOM_LABEL_Y = 16;
    private const int ROOM_INFO_Y = 56, ROOM_LABEL_SIZE = 25, ROOM_TAG_X = 1140, ROOM_TAG_WIDTH = 130;
    private const int ROOM_TAG_Y = 39, ROOM_TEXT_WIDTH = 730;

    internal void CacheRoomLogo(string path)
    {
#if BOOM_DESKTOP
        const string suffix = ".tmp";
        if (_scenes[LYRIC_INDEX] is not { Ready: true } scene) return;

        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            const string backdrop = "Boom-Scene.png";
            var scenery = Path.Combine(Path.GetDirectoryName(path)!, backdrop);
            if (scene.SaveRoomImage(_r, path + suffix, false)) File.Move(path + suffix, path, true);
            if (scene.SaveRoomImage(_r, scenery + suffix, true)) File.Move(scenery + suffix, scenery, true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException or InvalidOperationException) { }
#endif
    }

    private static MenuAction _OnlineAction(ExtraPages extra)
    {
        if (!extra.Actionable) return MenuAction.None;

        return extra.Room == RoomAction.Join ? MenuAction.JoinRoom : MenuAction.Play;
    }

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
        _Text(GUIDE_X, NOTE_TOP, NOTE_SIZE, _RoomNote(extra), QUIET, GUIDE_WIDTH, alignLeft: true);
    }

    private string _RoomNote(ExtraPages extra) => extra.Room switch
    {
        RoomAction.Join => GUEST_NOTE,
        _ when !extra.Bound || NeedsBuild[extra.GameIndex] => ROOM_SETUP,
        RoomAction.Create => HOST_NOTE,
        _ => LOCAL_NOTE
    };
}
