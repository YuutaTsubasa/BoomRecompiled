namespace Boom.Ctr;

public static unsafe partial class DspMixer
{
    private sealed partial class Source
    {
        internal short[] Mono => _frameL;
        internal bool Playing(Buffer buffer) => Enabled && _cur == buffer;
        internal void MirrorMono() => _frameL.CopyTo(_frameR, EMPTY);
    }

    private readonly record struct Channel(Source Voice, Buffer Clip)
    {
        internal bool Active => Voice.Playing(Clip);
    }

    private sealed class TunnelPair(Channel left, Channel right)
    {
        private readonly TunnelCue _cue = new(Display.TopSwaps);

        internal bool Replay(Source voice) =>
            _cue.Replaying && (voice == left.Voice && left.Active || voice == right.Voice && right.Active);

        internal void Process()
        {
            if (!left.Active || !right.Active || _cue.Disconnected)
            {
                if (_cue.Replaying)
                {
                    if (left.Active) left.Voice.Generate();
                    if (right.Active) right.Voice.Generate();
                }

                _tunnelPair = null;
                return;
            }

            _cue.Process(Display.TopSwaps, left.Voice.Mono, right.Voice.Mono);
            if (!_cue.Adjusting) return;

            left.Voice.MirrorMono();
            right.Voice.MirrorMono();
        }
    }

    private static Channel? _firstChannel;
    private static TunnelPair? _tunnelPair;

    private static void _RegisterChannel(Source voice, Buffer clip)
    {
        var next = new Channel(voice, clip);
        if (_firstChannel is not { } first) _firstChannel = next;
        else if (_tunnelPair == null && first.Voice != voice && first.Clip.Address != clip.Address)
            _tunnelPair = new TunnelPair(first, next);
    }
}
