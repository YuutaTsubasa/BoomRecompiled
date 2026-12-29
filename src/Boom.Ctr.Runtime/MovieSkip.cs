using System.Buffers.Binary;
using static BitHelper;

namespace Boom.Ctr;

internal sealed class MovieSkip
{
    private readonly record struct States(uint Table, uint Play, uint Fade)
    {
        internal bool Matches(ReadOnlySpan<byte> code, uint[] addresses)
        {
            if (Table == DISABLED) return false;

            int offset = (int)(Table - Runtime.CODE_BASE) + PLAYING * WORD_BYTES;
            int next = offset + WORD_BYTES;
            return code.Length >= next + WORD_BYTES
                && BinaryPrimitives.ReadUInt32LittleEndian(code[offset..]) == Play
                && BinaryPrimitives.ReadUInt32LittleEndian(code[next..]) == Fade
                && Array.BinarySearch(addresses, Play) >= 0 && Array.BinarySearch(addresses, Fade) >= 0;
        }
    }

    private const int WORD_BYTES = sizeof(uint);
    private const uint DISABLED = 0;
    private const int PLAYING = 5;
    private const int IDLE = 0, REQUESTED = 1;
    private static readonly States CRYSTAL = new(0x116440, 0x1169F8, 0x116D94);
    private static readonly States FIRE = new(0x1148B8, 0x114E80, 0x1151B8);

    internal static MovieSkip Current { get; set; } = new(default);
    private readonly States _states;
    private bool _down, _consume;
    private int _request;

    private MovieSkip(States states) => _states = states;

    internal static MovieSkip Create(bool fireAndIce, ReadOnlySpan<byte> code, uint[] addresses)
    {
        var states = fireAndIce ? FIRE : CRYSTAL;
        return new(states.Matches(code, addresses) ? states : default);
    }

    internal uint Filter(uint buttons, bool movie)
    {
        if (_states.Play == DISABLED) return buttons;

        bool pressed = HasAny(buttons, Display.START);
        if (!movie && Volatile.Read(ref _request) != IDLE) Interlocked.Exchange(ref _request, IDLE);
        if (!pressed) _consume = false;
        else if (!_down && movie)
        {
            _consume = true;
            Interlocked.Exchange(ref _request, REQUESTED);
        }

        _down = pressed;
        return _consume ? Without(buttons, Display.START) : buttons;
    }

    internal uint Route(uint target) =>
        target == _states.Play && target != DISABLED && Interlocked.Exchange(ref _request, IDLE) == REQUESTED
            ? _states.Fade : target;
}
