using System.Buffers.Binary;
using Boom.Ctr;
using static Boom.Tests.Check;

namespace Boom.Tests;

internal static class MovieSkipTests
{
    private const int WORD_BYTES = sizeof(uint);
    private const uint START = Display.START, ACTION = Display.A, RELEASE = 0;
    private const uint SC_PLAY = 0x1169F8, SC_FADE = 0x116D94, SC_SLOT = 0x116454;
    private const uint FI_PLAY = 0x114E80, FI_FADE = 0x1151B8, FI_SLOT = 0x1148CC;

    private static byte[] _Table(uint slot, uint play, uint fade)
    {
        int index = (int)(slot - Ctr.Runtime.CODE_BASE);
        var code = new byte[index + WORD_BYTES + WORD_BYTES];
        BinaryPrimitives.WriteUInt32LittleEndian(code.AsSpan(index), play);
        BinaryPrimitives.WriteUInt32LittleEndian(code.AsSpan(index + WORD_BYTES), fade);
        return code;
    }

    internal static void Input()
    {
        void CheckMovie(bool fireAndIce, uint slot, uint play, uint fade)
        {
            var skip = MovieSkip.Create(fireAndIce, _Table(slot, play, fade), [play, fade]);
            Equal(START, skip.Filter(START, false));
            Equal(START, skip.Filter(START, true));
            Equal(play, skip.Route(play));
            Equal(RELEASE, skip.Filter(RELEASE, true));
            Equal(ACTION, skip.Filter(BitHelper.Combine(START, ACTION), true));
            Equal(ACTION, skip.Route(ACTION));
            Equal(fade, skip.Route(play));
            Equal(play, skip.Route(play));
            Equal(RELEASE, skip.Filter(START, false));
            Equal(RELEASE, skip.Filter(RELEASE, false));
            Equal(START, skip.Filter(START, false));
            Equal(RELEASE, skip.Filter(RELEASE, true));
            Equal(RELEASE, skip.Filter(START, true));
            Equal(RELEASE, skip.Filter(RELEASE, false));
            Equal(play, skip.Route(play));
        }

        CheckMovie(false, SC_SLOT, SC_PLAY, SC_FADE);
        CheckMovie(true, FI_SLOT, FI_PLAY, FI_FADE);
    }

    internal static void Guards()
    {
        uint[] functions = [SC_PLAY, SC_FADE];
        var code = _Table(SC_SLOT, SC_PLAY, SC_FADE);
        void Disabled(MovieSkip skip)
        {
            Equal(START, skip.Filter(START, true));
            Equal(SC_PLAY, skip.Route(SC_PLAY));
        }

        Disabled(MovieSkip.Create(true, code, functions));
        Disabled(MovieSkip.Create(false, [], functions));
        Disabled(MovieSkip.Create(false, code, [SC_PLAY]));
        Disabled(MovieSkip.Create(false, _Table(SC_SLOT, SC_PLAY, FI_FADE), functions));
    }
}
