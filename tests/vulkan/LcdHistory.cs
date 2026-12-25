namespace Boom.Ctr;

internal sealed class LcdHistory
{
    internal enum Status { Missing, Writing, Replaced, Changed, Matched }
    internal readonly record struct Snapshot(LcdTransfer Kind, byte[] Pixels, long Frame);
    internal readonly record struct Write(long Ticket, byte[] Pixels);
    private sealed class Slot(long ticket, LcdTransfer kind, int columns, byte[] pixels, byte[] packed)
    {
        internal readonly long Ticket = ticket;
        internal readonly LcdTransfer Kind = kind;
        internal readonly int Columns = columns;
        internal readonly byte[] Pixels = pixels, Packed = packed;
        internal long? Frame;
    }

    internal const long NONE = 0;
    private const int SLOT_LIMIT = 8, CHANNELS = 4;
    private readonly Dictionary<uint, Slot> _slots = [];
    private readonly Lock _gate = new();
    private long _next;

    internal void Invalidate(uint address)
    {
        lock (_gate) _slots.Remove(address);
    }

    internal Write Begin(uint address, LcdTransfer kind, int columns, int length)
    {
        lock (_gate)
        {
            _slots.Remove(address, out var old);
            if (_slots.Count >= SLOT_LIMIT) _slots.Clear();

            var size = kind.Width * kind.Height * CHANNELS;
            var reuse = old?.Frame != null && old.Kind == kind && old.Packed.Length == length;
            var pixels = reuse ? old!.Pixels : new byte[size];
            var packed = reuse ? old!.Packed : new byte[length];
            var slot = new Slot(++_next, kind, columns, pixels, packed);
            _slots.Add(address, slot);
            return new(slot.Ticket, pixels);
        }
    }

    internal void Complete(uint address, long ticket, ReadOnlySpan<byte> packed, long frame)
    {
        lock (_gate)
        {
            if (!_slots.TryGetValue(address, out var slot) || slot.Ticket != ticket || slot.Frame != null ||
                slot.Packed.Length != packed.Length) return;

            packed.CopyTo(slot.Packed);
            slot.Frame = frame;
        }
    }

    internal long BeforeRead(uint address)
    {
        lock (_gate)
            return _slots.TryGetValue(address, out var slot) && slot.Frame != null ? slot.Ticket : NONE;
    }

    internal Status AfterRead(uint address, long ticket, int columns, int format, ReadOnlySpan<byte> current, out Snapshot? snapshot)
    {
        snapshot = null;
        lock (_gate)
        {
            if (!_slots.TryGetValue(address, out var slot) || slot.Columns != columns || slot.Kind.Format != format)
                return Status.Missing;

            if (slot.Frame is not { } frame) return Status.Writing;

            if (ticket != slot.Ticket) return Status.Replaced;

            if (!current.SequenceEqual(slot.Packed)) return Status.Changed;

            snapshot = new(slot.Kind, (byte[])slot.Pixels.Clone(), frame);
            return Status.Matched;
        }
    }
}
