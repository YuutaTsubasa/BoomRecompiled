using static BitHelper;
using System.Diagnostics;

namespace Boom.Ctr;

public static partial class Kernel
{
    private static uint _Reserve(bool linear, uint requested, uint size)
    {
        lock (SCHED)
        {
            ref var next = ref (linear ? ref _linearNext : ref _heapNext);
            var address = requested == 0 ? next : requested;
            next = Math.Max(next, address + size);
            return address;
        }
    }

    private static void _ControlMemory(Cpu c)
    {
        var op = Mask(c.R0, OP_MASK);
        var linear = HasAny(c.R0, LINEAR_FLAG);
        var size = Without(c.R3 + PAGE_MASK, PAGE_OFFSET);
        switch (op)
        {
            case MEM_COMMIT:
                {
                    var addr = _Reserve(linear, c.R1, size);
                    M.Map(addr, size);
                    Interlocked.Add(ref Committed, size);
                    Runtime.Log(string.Format(COMMIT_TRACE, addr, size, (linear ? LINEAR_LABEL : string.Empty)));
                    c.R1 = addr;
                    c.R0 = OK;
                    break;
                }
            case MEM_FREE: c.R0 = OK; break;
            case MEM_MAP:

                if (M.Region(c.R1).Size == 0) M.Map(c.R1, size);
                M.Span(c.R2, (int)size).CopyTo(M.Span(c.R1, (int)size));
                Runtime.Log(string.Format(MAP_TRACE, c.R1, c.R2, size));
                c.R0 = OK;
                break;
            case UNMAP:
                if (M.Region(c.R1).Size != 0) M.Span(c.R1, (int)size).CopyTo(M.Span(c.R2, (int)size));
                c.R0 = OK;
                break;
            case PROTECT: c.R0 = OK; break;
            default: throw new GuestException($"ControlMemory op 0x{c.R0:X}", c);
        }
    }

    private static void _QueryMemory(Cpu c)
    {
        var (start, size) = M.Region(c.R2);
        c.R1 = start;
        c.R2 = size;
        c.R3 = size == 0 ? NULL_ADDRESS : PRIVATE_STATE;
        c.R4 = size == 0 ? NULL_ADDRESS : SHARED_STATE;
        c.R5 = EMPTY;
        c.R0 = OK;
    }

    private static void _CreateMemoryBlock(Cpu c)
    {
        var block = new KSharedMemory { Address = c.R1, Size = c.R2 };
        c.R1 = Add(block);
        c.R0 = OK;
    }

    private static void _MapMemoryBlock(Cpu c)
    {
        var block = Get<KSharedMemory>(c.R0);
        if (block is null) { c.R0 = INVALID_HANDLE; return; }

        var addr = c.R1;
        lock (SCHED)
        {
            if (block.Address != 0 && addr != block.Address)
                Runtime.Log(string.Format(ALIAS_TRACE, block.Name, block.Address, addr));
            if (addr == 0) { addr = _mapNext; _mapNext += Without(block.Size + PAGE_MASK, PAGE_OFFSET); }

            if (block.Address == 0)
            {
                block.Address = addr;
                M.Map(addr, Without(block.Size + PAGE_MASK, PAGE_OFFSET));
                Runtime.Log(string.Format(SHARED_TRACE, block.Name, addr, block.Size));
                Services.OnMapped(block);
            }
        }

        c.R0 = OK;
    }

    private static void _GetProcessInfo(Cpu c)
    {
        ulong v = c.R2 switch
        {
            0 or PROCESS_PRIVATE => Committed,
            LINEAR_TRANSLATION => PHYSICAL_BASE - Runtime.LINEAR_HEAP_BASE,
            _ => EMPTY,
        };
        c.R1 = (uint)v;
        c.R2 = (uint)ShiftRight(v, WORD_BITS);
        c.R0 = OK;
    }

    private static void _ResourceLimitValues(Cpu c, bool limit)
    {
        var output = c.R0;
        void Write(uint i)
        {
            var name = M.R32(c.R2 + i * WORD_BYTES);
            ulong v = name switch
            {
                0 => PRIORITY_LIMIT,
                INITIAL_COUNT => limit ? MEMORY_CAPACITY : Committed,
                THREAD_RESOURCE => limit ? THREAD_LIMIT : ACTIVE_THREADS,
                _ => limit ? OTHER_LIMIT : NULL_ADDRESS,
            };
            M.W64(output + i * DOUBLEWORD_BYTES, v);
        }

        IndexRange.Apply(checked((int)c.R3), i => Write((uint)i));

        c.R0 = OK;
    }
}
