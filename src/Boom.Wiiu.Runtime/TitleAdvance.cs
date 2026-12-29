namespace Boom.Wiiu;

internal enum TitleStep { Wait, PressPlus, Reveal }

internal static class TitleAdvance
{
    internal const int READY = 144;
    private const int PULSE = 6, PERIOD = 18, FILE_SELECT_ATTEMPTS = 4;
    private const int MOD_MENU_READY = READY + FILE_SELECT_ATTEMPTS * PERIOD;
    private const int FAST_PULSE = 2, FAST_PERIOD = 4, FAST_READY = 12;

    internal static TitleStep Next(int age, bool fast, bool firstLoadMod)
    {
        if (firstLoadMod && age >= MOD_MENU_READY) return TitleStep.Reveal;

        var press = fast ? age >= FAST_READY && age % FAST_PERIOD < FAST_PULSE
            : age >= READY && age % PERIOD < PULSE;
        return press ? TitleStep.PressPlus : TitleStep.Wait;
    }
}
