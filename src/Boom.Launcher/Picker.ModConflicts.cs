using Boom.Formats;
using SDL;
using static SDL.SDL_Scancode;

namespace Boom.Launcher;

internal sealed unsafe partial class Picker
{
    private const string SHARED_FILES = "Shared files", MOD_PROVIDERS = "Providers";
    private const int CONFLICT_MID = 1100, CONFLICT_OFFSET = 96, SHARED_FILE_TOP = 154, PROVIDERS_TOP = 283;
    private const int CONFLICT_X = 312, CONFLICT_WIDTH = 901, CONFLICT_INSET = 12;

    private static MenuAction _NavigateConflicts(ModBrowser mods, SDL_Scancode key, int delta, bool confirm)
    {
        if (_Vertical(key)) mods.CycleFile(delta);
        else if (_Horizontal(key)) mods.CycleProviders(delta);
        else if (confirm || key is SDL_SCANCODE_ESCAPE or SDL_SCANCODE_AC_BACK) mods.CloseConflicts();
        return MenuAction.None;
    }

    private static SDL_Scancode _ConflictFooter(float x)
    {
        if (x >= BACK_LEFT) return SDL_SCANCODE_ESCAPE;

        if (x is >= NAV_LEFT and < NAV_RIGHT) return SDL_SCANCODE_DOWN;

        if (x is >= SETTING_LEFT and < SETTING_RIGHT) return x < SETTING_SPLIT ? SDL_SCANCODE_LEFT : SDL_SCANCODE_RIGHT;

        return SDL_SCANCODE_UNKNOWN;
    }

    private static SDL_Scancode _ClickConflicts(float x, float y)
    {
        const int hit = 20;
        if (y >= FOOTER) return _ConflictFooter(x);

        if (Math.Abs(Math.Abs(x - CONFLICT_MID) - CONFLICT_OFFSET) > hit) return SDL_SCANCODE_UNKNOWN;

        if (Math.Abs(y - SHARED_FILE_TOP - CONFLICT_INSET) <= hit) return x < CONFLICT_MID ? SDL_SCANCODE_UP : SDL_SCANCODE_DOWN;

        if (Math.Abs(y - PROVIDERS_TOP - CONFLICT_INSET) <= hit) return x < CONFLICT_MID ? SDL_SCANCODE_LEFT : SDL_SCANCODE_RIGHT;

        return SDL_SCANCODE_UNKNOWN;
    }

    private void _DrawConflicts(ModBrowser mods, ModConflict file, uint accent)
    {
        const int title = 22, labelWidth = 657, pathTop = 195, pathHeight = 24, columns = 82, lines = 3;
        const int rowTop = 324, rowGap = 48;
        const string heading = "Shared files   /   {0}", winner = "Winner   /   {0}", none = "No enabled provider";
        const string fileCount = "File {0} / {1}", pageCount = "Page {0} / {1}";
        if (mods.Current is not { } entry) return;

        _Plate(MOD_X, PREVIEW_Y - PREVIEW_RISE, PREVIEW_X + PREVIEW_WIDTH - MOD_X, PREVIEW_HEIGHT,
            INK, INK, opacity: PREVIEW_ALPHA);
        _Text(CONFLICT_X, SHARED_FILE_TOP, title, string.Format(heading, entry.Name), accent, labelWidth, Face.ExtraBold, true);
        _ConflictPage(SHARED_FILE_TOP, fileCount, mods.FileIndex, entry.Conflicts, accent);
        var chunk = Math.Max(columns, (file.Path.Length + lines - STEP) / lines);
        Array.ForEach(file.Path.Chunk(chunk).Index().ToArray(), line =>
            _Text(CONFLICT_X, pathTop + line.Index * pathHeight, NAME_SIZE, new string(line.Item), WHITE, CONFLICT_WIDTH, alignLeft: true));

        var active = file.Winner;
        var status = active == null ? none : string.Format(winner, active.Name);
        _Text(CONFLICT_X, PROVIDERS_TOP, NAME_SIZE, status, accent, labelWidth, Face.ExtraBold, true);
        if (mods.ProviderPages > STEP) _ConflictPage(PROVIDERS_TOP, pageCount, mods.ProviderPage, mods.ProviderPages, accent);

        var start = mods.ProviderPage * ModBrowser.PAGE_SIZE;
        var visible = Math.Min(file.Providers.Count - start, ModBrowser.PAGE_SIZE);
        Array.ForEach(Enumerable.Range(ORIGIN, visible).ToArray(), i =>
            _ProviderRow(file.Providers[start + i], active, rowTop + rowGap * i, accent));
    }

    private void _ConflictPage(int y, string format, int index, int count, uint accent)
    {
        const int limit = 150;
        _Text(CONFLICT_MID, y, NAME_SIZE, string.Format(format, index + STEP, count), WHITE, limit);
        if (count <= STEP) return;

        _Chevron(CONFLICT_MID - CONFLICT_OFFSET, y + CONFLICT_INSET, -ADVANCE, accent);
        _Chevron(CONFLICT_MID + CONFLICT_OFFSET, y + CONFLICT_INSET, ADVANCE, accent);
    }

    private void _ProviderRow(ModProvider provider, ModProvider? active, int y, uint accent)
    {
        const int statusWidth = 153, statusCenter = CONFLICT_X + CONFLICT_WIDTH - statusWidth / HALVES;
        const byte idle = 24;
        const string winner = "WINNER", overridden = "OVERRIDDEN";
        var wins = provider == active;
        var idleColor = provider.Enabled ? WHITE : QUIET;
        var color = wins ? INK : idleColor;
        var inactive = provider.Enabled ? overridden : MOD_OFF;
        var status = wins ? winner : inactive;
        if (wins) _Brush(CONFLICT_X, y, CONFLICT_WIDTH, MOD_HEIGHT, accent);
        else _Box(CONFLICT_X, y, CONFLICT_WIDTH, MOD_HEIGHT, WHITE, idle);
        _Text(CONFLICT_X + CONFLICT_INSET, y + CONFLICT_INSET, NOTE_SIZE, provider.Name, color,
            CONFLICT_WIDTH - statusWidth - CONFLICT_INSET, Face.ExtraBold, true);
        _Text(statusCenter, y + CONFLICT_INSET, NOTE_SIZE, status, color, statusWidth, Face.ExtraBold);
    }
}
