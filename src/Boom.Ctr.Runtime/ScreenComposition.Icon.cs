using Boom.Launcher;
using static BitHelper;

namespace Boom.Ctr;

internal static partial class ScreenComposition
{
    private static bool _Colored(uint p)
    {
        const uint contrast = 48, light = 96;
        var high = Math.Max(_Red(p), Math.Max(_Green(p), _BlueChannel(p)));
        var low = Math.Min(_Red(p), Math.Min(_Green(p), _BlueChannel(p)));
        return high > light && high - low > contrast;
    }

    private struct PortraitSearch(uint[] bottom, bool fire) : IPixelVisitor
    {
        public Rect Face;
        private int _best;

        public void Visit(int slot)
        {
            const int minimum = 26, half = 2, native = 1;
            var card = (fire ? FIRE : CRYSTAL)[slot].Source;
            int size = WindowIcon.SIDE * (fire ? PORTRAIT_SCALE : native);
            var face = new Rect(card.X + (card.W - size) / half, card.Y + (card.H - size) / half, size, size);
            var color = Count(bottom, BOTTOM.W, face, _Colored, COARSE * size / WindowIcon.SIDE);
            if (color < minimum || color <= _best) return;

            Face = face;
            _best = color;
        }
    }

    private readonly record struct Crop(uint[] Bottom, Rect Face)
    {
        internal uint Pixel(int x, int y)
        {
            const uint alpha = 0xff000000;
            int scale = Face.W / WindowIcon.SIDE;
            return Combine(alpha, Bottom[(Face.Y + y * scale) * BOTTOM.W + Face.X + x * scale]);
        }

        internal bool Matches(WindowIcon? icon)
        {
            if (icon == null || icon == WindowIcon.LAUNCHER) return false;

            const int samples = 25, tolerance = 4;
            var check = new Compare(this, icon);
            PixelTraversal.Apply(ref check, FIRST_SAMPLE, samples);
            return check.Changed <= tolerance;
        }
    }

    private struct Compare(Crop crop, WindowIcon icon) : IPixelVisitor
    {
        public int Changed;

        public void Visit(int index)
        {
            const int columns = 5, margin = 16, step = 8, difference = 64;
            int x = margin + index % columns * step, y = margin + index / columns * step;
            var a = crop.Pixel(x, y);
            var b = icon.Pixels[y * WindowIcon.SIDE + x];
            if (Math.Abs((int)_Red(a) - _Red(b)) + Math.Abs((int)_Green(a) - _Green(b)) +
                Math.Abs((int)_BlueChannel(a) - _BlueChannel(b)) <= difference) return;

            Changed++;
        }
    }

    internal sealed class PortraitTracker
    {
        internal volatile WindowIcon Icon = WindowIcon.LAUNCHER;
        private WindowIcon? _candidate;

        internal void Sample(uint[] bottom, bool fire, bool playing)
        {
            const int centralPortrait = 1;
            var search = new PortraitSearch(bottom, fire);
            if (playing)
                PixelTraversal.Apply(ref search, FIRST_SLOT, fire ? centralPortrait : CRYSTAL_SLOTS);

            if (search.Face == default)
            {
                _candidate = null;
                Icon = WindowIcon.LAUNCHER;
                return;
            }

            var crop = new Crop(bottom, search.Face);
            if (crop.Matches(Icon)) _candidate = null;
            else if (crop.Matches(_candidate))
            {
                Icon = _candidate!;
                _candidate = null;
            }
            else _candidate = WindowIcon.Round(crop.Pixel);
        }
    }

    private static readonly PortraitTracker PORTRAITS = new();
    internal static WindowIcon Icon => PORTRAITS.Icon;

    internal static void Observe(uint[] top, uint[] bottom, long frame)
    {
        const int interval = 3;
        _ObserveScene(top, bottom, frame);
        if (OperatingSystem.IsAndroid() || OperatingSystem.IsIOS() || frame % interval != EMPTY) return;

        PORTRAITS.Sample(bottom, FireAndIce, !Linked && _scene == _hud && _ControlsVisible(bottom));
    }
}
