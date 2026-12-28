namespace Boom.Launcher;

internal sealed unsafe partial class Picker
{
    private const string ACHIEVEMENTS_LABEL = "Achievements", CONSTRUCTION_LABEL = "UNDER CONSTRUCTION";
    private const int SIGN_Y = 308, SIGN_HEIGHT = 176, SIGN_TITLE_Y = 375, SIGN_SIZE = 36;
    private const int STRIPE_WIDTH = 14, STRIPE_GAP = 11, STRIPE_HEIGHT = 10, STRIPE_COUNT = 7, STRIPE_LEAN = -7;
    private const int STRIPE_TOP = 340, STRIPE_BOTTOM = 443;

    private void _DrawAchievements(uint accent)
    {
        const int center = GUIDE_X + GUIDE_WIDTH / HALVES;
        const int pitch = STRIPE_WIDTH + STRIPE_GAP;
        const int start = center - (STRIPE_COUNT * pitch - STRIPE_GAP) / HALVES;
        _Box(GUIDE_X, SIGN_Y, GUIDE_WIDTH, SIGN_HEIGHT, INK, PANEL_ALPHA);
        Array.ForEach(Enumerable.Range(ORIGIN, STRIPE_COUNT).ToArray(), i =>
        {
            int x = start + pitch * i;
            _Plate(x, STRIPE_TOP, STRIPE_WIDTH, STRIPE_HEIGHT, accent, accent, STRIPE_LEAN);
            _Plate(x, STRIPE_BOTTOM, STRIPE_WIDTH, STRIPE_HEIGHT, accent, accent, STRIPE_LEAN);
        });
        _Text(center, SIGN_TITLE_Y, SIGN_SIZE, CONSTRUCTION_LABEL, PAPER, GUIDE_WIDTH, Face.BlackItalic);
    }
}
