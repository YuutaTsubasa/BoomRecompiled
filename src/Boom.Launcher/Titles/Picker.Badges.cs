using SDL;

namespace Boom.Launcher;

internal sealed unsafe partial class Picker
{
    private const int ICON_EDGE = 54, ICON_LEFT = 23, LABEL_LEFT = 86, LABEL_WIDTH = 125;
    private const int SUBTITLE_WIDTH = 401, SUBTITLE_TOP = 184, SUBTITLE_HEIGHT = 74;

    private bool _DrawSideArt(int index, int y, GameFiles? files, bool selected)
    {
        var scene = _scenes[index];
        var linked = files != null && scene?.Files == files;
        var icon = new SDL_FRect { x = ICON_LEFT, y = y + (SIDE_HEIGHT - ICON_EDGE) / (float)HALVES, w = ICON_EDGE, h = ICON_EDGE };
        if (!linked || !scene!.DrawIcon(_r, icon)) _Crest(index, CREST_X, y + CREST_Y, CREST_SCALE, selected);

        var label = new SDL_FRect { x = LABEL_LEFT, y = y, w = LABEL_WIDTH, h = SIDE_HEIGHT };
        return linked && scene!.DrawSubtitle(_r, label, centered: true);
    }

    private void _Heading(int selected, GameFiles? files)
    {
        string name = Game.All[selected].Name;
        var heading = Page == Page.Settings ? SETTINGS_HEADING : CONTROLS_HEADING;
        if (Page == Page.Mods) _Text(CATEGORY_X, CATEGORY_Y, CATEGORY_SIZE, MODS_TAB, _Accent(selected), CATEGORY_LIMIT, Face.ExtraBold, true);
        else _GameHeading(selected, CATEGORY_X, CATEGORY_Y, CATEGORY_SIZE, CATEGORY_LIMIT, heading, _Accent(selected), false);
        var area = new SDL_FRect { x = HEADING_X, y = SUBTITLE_TOP, w = SUBTITLE_WIDTH, h = SUBTITLE_HEIGHT };
        if (_DrawHeadingArt(selected, files, area)) return;

        _Text(SHADOW_X, SHADOW_Y, GAME_TITLE_SIZE, name, SHADOW_COLOR, HEADING_LIMIT, Face.BlackItalic, true);
        _Text(HEADING_X, GAME_TITLE_Y, GAME_TITLE_SIZE, name, WHITE, HEADING_LIMIT, Face.BlackItalic, true);
    }

    private void _GameHeading(int index, float x, float y, float size, float limit, string text, uint color, bool layout)
    {
        var area = new SDL_FRect { x = x, y = y, w = limit, h = size };
        if (_scenes[index]?.DrawHeading(_r, area, layout, Page == Page.Settings,
                BitHelper.Red(color), BitHelper.Green(color), (byte)color) == true) return;

        _Text(x, y, size, text, color, limit, Face.ExtraBold, true);
    }

    private void _ExtrasHeading(int selected, GameFiles? files)
    {
        const int top = SECTION_Y + SECTION_H + SECTION_PAD, height = LIST_TOP - top - SECTION_PAD;
        var area = new SDL_FRect { x = GUIDE_X, y = top, w = SUBTITLE_WIDTH, h = height };
        if (_DrawHeadingArt(selected, files, area)) return;

        _Text(GUIDE_X, SUBTITLE_Y, SUBTITLE_SIZE, Game.All[selected].Name, WHITE, GUIDE_WIDTH, Face.BlackItalic, true);
    }

    private bool _DrawHeadingArt(int index, GameFiles? files, SDL_FRect area, bool centered = false) =>
        files != null && _scenes[index] is { } scene && scene.Files == files && scene.DrawSubtitle(_r, area, centered);
}
