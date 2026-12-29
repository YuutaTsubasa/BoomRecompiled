using Boom.Formats;
using SDL;
using static SDL.SDL_Scancode;

namespace Boom.Launcher;

internal sealed unsafe partial class Picker
{
    internal ModBrowser? Mods { get; set; }
    private const string MODS_TAB = "MODS", MOD_LIST = "Mod list", MOD_ACTIONS = "Actions";
    private const string REMOVE_TITLE = "Remove mod?", REMOVE_MOD = "Remove";
    private const string REMOVE_NOTE = "The mod folder will move to .removed. You can restore it manually.";
    private const string ENABLE_MOD = "Enable", DISABLE_MOD = "Disable";
    private const string UP_MOD = "Move up", DOWN_MOD = "Move down", INSTALL_MOD = "Install mod";
    private const string MOD_FOLDER = "Open mods folder", MOD_REFRESH = "Refresh list";
    private const string VIEW_CONFLICTS = "View conflicts";
    private const string MOD_PRIORITY = "If files conflict, the highest enabled mod wins.";
    private const string MOD_ON = "ON", MOD_OFF = "OFF", MOD_ERROR = "ERROR";
    private const int MOD_X = 291, MOD_Y = 308, MOD_STEP = 49, MOD_HEIGHT = 43;
    private const int COMMAND_LEFT = 835, COMMAND_STEP = 35, COMMAND_HEIGHT = 31, COMMAND_TOP = 285;
    private const int MOD_SUMMARY = 274, PAGE_MID = 710, PAGE_OFFSET = 64;

    private static MenuAction _ConfirmRemoval(ModBrowser dialog, SDL_Scancode key, int delta, bool confirm)
    {
        if (confirm) return MenuAction.Mod;

        if (_Vertical(key) || _Horizontal(key)) dialog.Accept = delta < FIRST_ROW;
        else dialog.Cancel();
        return MenuAction.None;
    }

    private static SDL_Scancode _ClickRemoval(ModBrowser dialog, float x, float y)
    {
        if (_DialogAt(x, y) is not { } accept) return SDL_SCANCODE_UNKNOWN;

        dialog.Accept = accept;
        return SDL_SCANCODE_RETURN;
    }

    private static MenuAction _NavigateMods(ModBrowser mods, int delta, bool vertical, bool horizontal, bool confirm)
    {
        if (vertical) mods.Move(delta);
        if (horizontal) mods.FocusActions(delta > FIRST_ROW);
        return confirm ? MenuAction.Mod : MenuAction.None;
    }

    private static SDL_Scancode _ClickMods(ModBrowser mods, float x, float y)
    {
        const int hit = 16;
        if (mods.Items.Count > ModBrowser.PAGE_SIZE && y is >= MOD_SUMMARY and < MOD_Y &&
            Math.Abs(Math.Abs(x - PAGE_MID) - PAGE_OFFSET) <= hit) mods.CyclePage(x < PAGE_MID ? -STEP : STEP);

        var row = (int)((y - MOD_Y) / MOD_STEP);
        var index = mods.Start + row;
        if (x >= MOD_X && x < MOD_X + ROW_WIDTH && y >= MOD_Y && row < ModBrowser.PAGE_SIZE &&
            (y - MOD_Y) % MOD_STEP < MOD_HEIGHT && index < mods.Items.Count)
            mods.Select(index);

        if (x < COMMAND_LEFT || x >= COMMAND_LEFT + RULE_LENGTH) return SDL_SCANCODE_UNKNOWN;

        var command = Array.FindIndex(mods.Commands, c => y >= _CommandTop(c) && y < _CommandTop(c) + COMMAND_HEIGHT);
        if (command < ORIGIN || !mods.Available(mods.Commands[command])) return SDL_SCANCODE_UNKNOWN;

        mods.Choose(mods.Commands[command]);
        return SDL_SCANCODE_RETURN;
    }

    private static int _CommandTop(ModCommand command)
    {
        const int gap = 12;
        return COMMAND_TOP + (int)command * COMMAND_STEP + (command >= ModCommand.Install ? gap : ORIGIN);
    }

    private void _DrawMods(ModBrowser mods, uint accent)
    {
        if (mods.Conflict is { } conflict)
        {
            _DrawConflicts(mods, conflict, accent);
            return;
        }

        const int noteTop = 564, pageWidth = 95, arrowY = MOD_SUMMARY + 10;
        const string count = "{0} ENABLED   /   {1} INSTALLED", position = "{0} - {1}  /  {2}";
        _Plate(PREVIEW_X, PREVIEW_Y - PREVIEW_RISE, PREVIEW_WIDTH, PREVIEW_HEIGHT, INK, INK, opacity: PREVIEW_ALPHA);
        if (mods.Current is { } entry)
        {
            var entries = mods.Items;
            var summary = string.Format(count, entries.Count(item => item.Enabled), entries.Count);
            _Text(MOD_X, MOD_SUMMARY, NOTE_SIZE, summary, QUIET, PAGE_MID - PAGE_OFFSET - MOD_X, Face.ExtraBold, true);
            var visible = Math.Min(entries.Count - mods.Start, ModBrowser.PAGE_SIZE);
            if (entries.Count > ModBrowser.PAGE_SIZE)
            {
                _Chevron(PAGE_MID - PAGE_OFFSET, arrowY, -ADVANCE, accent);
                _Text(PAGE_MID, MOD_SUMMARY, NOTE_SIZE, string.Format(position, mods.Start + STEP, mods.Start + visible, entries.Count), WHITE, pageWidth);
                _Chevron(PAGE_MID + PAGE_OFFSET, arrowY, ADVANCE, accent);
            }

            Array.ForEach(Enumerable.Range(mods.Start, visible).ToArray(), i => _ModRow(mods, i, accent));
            _Text(MOD_X, noteTop, NOTE_SIZE, MOD_PRIORITY, QUIET, NOTE_LIMIT, alignLeft: true);
            _ModDetails(entry, accent);
        }
        else _NoMods(Game.All[mods.Game].WiiU, accent);

        Array.ForEach(mods.Commands, command => _ModButton(mods, command, accent));
    }

    private void _ModRow(ModBrowser mods, int index, uint accent)
    {
        const int inset = 19, top = 9, size = 20, limit = 341, badge = 435, badgeLimit = 69;
        const int conflict = 385, marker = 5;
        const string warning = "!";
        int y = MOD_Y + (index - mods.Start) * MOD_STEP;
        bool selected = index == mods.Index, active = selected && !mods.Actions;
        var item = mods.Items[index];
        if (active) _Brush(MOD_X, y, ROW_WIDTH, MOD_HEIGHT, PAPER);
        else _Plate(MOD_X, y, ROW_WIDTH, MOD_HEIGHT, INK, INK, opacity: ROW_ALPHA);
        if (selected) _Box(MOD_X, y, marker, MOD_HEIGHT, accent);

        var text = active ? INK : WHITE;
        var status = item.Error != null
            ? MOD_ERROR
            : item.Enabled
                ? MOD_ON
                : MOD_OFF;
        var color = item.Enabled || item.Error != null ? accent : QUIET;
        _Text(MOD_X + inset, y + top, size, item.Name, text, limit, Face.ExtraBold, true);
        if (item.Conflicts > ORIGIN) _Text(MOD_X + conflict, y + top, size, warning, active ? ERROR_RED : accent);
        _Text(MOD_X + badge, y + top, size, status, active ? INK : color, badgeLimit, Face.ExtraBold);
    }

    private void _NoMods(bool wii, uint accent)
    {
        const int title = 166, size = 24, description = 214, hint = 252, tip = 333;
        const string empty = "No mods installed", add = "Choose Install mod to get started.";
        const string formats = "Supported files", zip = "Mod ZIP", stream = "Mod ZIP, first_load stream or music 7z";
        const string manual = "Or copy a mod into the folder, then refresh.";
        const string safety = "New mods start disabled.";
        _Text(MOD_X, MOD_Y, size, empty, WHITE, ROW_WIDTH, Face.ExtraBold, true);
        _Text(MOD_X, MOD_Y + MOD_STEP, NAME_SIZE, add, QUIET, ROW_WIDTH, alignLeft: true);
        _Text(COMMAND_LEFT, title, size, formats, accent, RULE_LENGTH, Face.ExtraBold, true);
        _Text(COMMAND_LEFT, description, NAME_SIZE, wii ? stream : zip, WHITE, RULE_LENGTH, alignLeft: true);
        _Text(COMMAND_LEFT, hint, NOTE_SIZE, manual, QUIET, RULE_LENGTH, alignLeft: true);
        _Text(COMMAND_LEFT, tip, NOTE_SIZE, safety, QUIET, RULE_LENGTH, alignLeft: true);
    }

    private void _ModDetails(ModEntry entry, uint accent)
    {
        const int title = 150, size = 22, credit = 184, summary = 216, conflicts = 250, length = 49;
        const string counts = "Files    {0}    /    Conflicts    {1}", author = "{0}   {1}", dots = "...";
        string note = entry.Description.Length > length ? entry.Description[..length] + dots : entry.Description;
        _Text(COMMAND_LEFT, title, size, entry.Name, WHITE, RULE_LENGTH, Face.ExtraBold, true);
        _Text(COMMAND_LEFT, credit, NOTE_SIZE, string.Format(author, entry.Author, entry.Version), accent, RULE_LENGTH, alignLeft: true);
        _Text(COMMAND_LEFT, summary, NOTE_SIZE, note, QUIET, RULE_LENGTH, alignLeft: true);
        var status = entry.Error ?? string.Format(counts, entry.FileCount, entry.Conflicts);
        var color = entry.Conflicts > ORIGIN || entry.Error != null ? accent : WHITE;
        _Text(COMMAND_LEFT, conflicts, NOTE_SIZE, status, color, RULE_LENGTH, Face.ExtraBold, true);
    }

    private void _ModButton(ModBrowser mods, ModCommand command, uint accent)
    {
        const int size = 18, top = 4, inset = 17, arrow = 355;
        const byte idle = 24;
        var label = command switch
        {
            ModCommand.Toggle => mods.Current is { Enabled: true } ? DISABLE_MOD : ENABLE_MOD,
            ModCommand.Raise => UP_MOD,
            ModCommand.Lower => DOWN_MOD,
            ModCommand.Conflicts => VIEW_CONFLICTS,
            ModCommand.Remove => REMOVE_MOD,
            ModCommand.Install => INSTALL_MOD,
            ModCommand.Folder => MOD_FOLDER,
            _ => MOD_REFRESH
        };
        var y = _CommandTop(command);
        bool selected = mods.Actions && mods.Command == command;
        bool available = mods.Available(command);
        uint text = available ? WHITE : QUIET;
        if (selected) _Brush(COMMAND_LEFT, y, RULE_LENGTH, COMMAND_HEIGHT, available ? accent : QUIET);
        else _Box(COMMAND_LEFT, y, RULE_LENGTH, COMMAND_HEIGHT, WHITE, idle);
        _Text(COMMAND_LEFT + inset, y + top, size, label, selected ? INK : text, RULE_LENGTH, Face.ExtraBold, true);
        if (!selected || !available) return;

        _Chevron(COMMAND_LEFT + arrow, y + COMMAND_HEIGHT / HALVES, ADVANCE, INK);
    }
}
