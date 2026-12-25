namespace Boom.Ctr;

internal static partial class PauseRows
{
    private const int WIDTH = 320, HEIGHT = 240, CENTER = WIDTH / 2;
    private const int SC_TOP = 50, FI_TOP = 65, SOURCE_HEIGHT = 39, ROW_HEIGHT = 31;
    private const int ROWS = 5, SETTINGS = 1, FIRST = 0, SECOND = 1;
    private const int HALVES = 2, SELECT_X = 52, SELECT_Y = 183;
    private static int _Top(bool fire) => fire ? FI_TOP : SC_TOP;

    internal static bool Hit(bool fire, int x, int y, out int row)
    {
        var local = y - _Top(fire);
        row = local / ROW_HEIGHT;
        return x >= SELECT_X && x < WIDTH - SELECT_X && local >= FIRST && local < ROWS * ROW_HEIGHT;
    }

    internal static bool Touch(bool fire, int x, ref ushort y, bool focused)
    {
        if (x < SELECT_X && y >= SELECT_Y) return focused;

        if (!Hit(fire, x, y, out var row)) return false;

        if (row == SETTINGS) return true;

        y = (ushort)(_Top(fire) + (row > SETTINGS ? row - SECOND : row) * SOURCE_HEIGHT + SOURCE_HEIGHT / HALVES);
        return false;
    }
}
