namespace Boom.Ctr.Gpu;

internal static partial class Surfaces
{
    public sealed class Surface
    {
        public uint Address, Format, Tex;
        public int Scale;
        public uint Native, NativeFbo, LargeFbo;
        public int Width, Height, Bpp;
        public bool Depth, GpuDirty, CpuDirty = true;
        public uint Size => (uint)(Width * Height * Bpp);
    }

    internal readonly record struct Target(uint Address, int Width, int Height, uint Format, bool Depth, int Scale)
    {
        internal const int HALF_HEIGHT = 512, FULL_HEIGHT = 1024, OFFSCREEN_WIDTH = 256;
        internal const uint RGBA = 0, DEPTH_STENCIL = 3;

        internal bool Matches(Surface surface) => Height == surface.Height && _SameLayout(surface);

        internal bool AlternatesWith(Surface surface) =>
            Width == OFFSCREEN_WIDTH && Format == (Depth ? DEPTH_STENCIL : RGBA) &&
            (Height, surface.Height) is (HALF_HEIGHT, FULL_HEIGHT) or (FULL_HEIGHT, HALF_HEIGHT) &&
            _SameLayout(surface);

        private bool _SameLayout(Surface surface) => Address == surface.Address && Width == surface.Width &&
            Depth == surface.Depth && Format == surface.Format && Scale == surface.Scale;
    }

    internal sealed class TargetPair(Action<Surface> release)
    {
        private Surface? _spare;

        internal Surface? Retire(Surface current, Target next)
        {
            if (!next.AlternatesWith(current))
            {
                if (_spare?.Address == current.Address)
                {
                    release(_spare);
                    _spare = null;
                }

                release(current);
                return null;
            }

            var previous = _spare;
            _spare = current;
            if (previous == null) return null;

            if (!next.Matches(previous))
            {
                release(previous);
                return null;
            }

            previous.CpuDirty = true;
            previous.GpuDirty = false;
            return previous;
        }
    }
}
