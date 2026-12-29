namespace Boom.Ctr;

internal static partial class ScreenComposition
{
    private static readonly Rect PREVIOUS_PAGE = new(46, 78, 82, 85), NEXT_PAGE = new(190, 78, 82, 85);
    private const int PAGE_ARROW_BLUE = 100;

    private static bool _ComicControls(uint[] bottom) =>
        Count(bottom, BOTTOM.W, SIGN, _Wood, COARSE) >= SIGN_THRESHOLD &&
        Count(bottom, BOTTOM.W, PREVIOUS_PAGE, _Blue, COARSE) >= PAGE_ARROW_BLUE &&
        Count(bottom, BOTTOM.W, NEXT_PAGE, _Blue, COARSE) >= PAGE_ARROW_BLUE;
}
