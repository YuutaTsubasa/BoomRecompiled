using static System.String;

namespace Boom.Ppc;

public static partial class PpcLifter
{
    private readonly record struct MemoryAccess(string Address, string WriteBack, int Destination)
    {
        public string Load(string read) => WriteBack.Length > 0
            ? Format(LOAD_AND_UPDATE, Address, read, WriteBack, _R(Destination))
            : Format(ASSIGN, _R(Destination), read.Replace(READ_ARGUMENT, Format(ARGUMENT, Address)));

        public string Store(string write) => WriteBack.Length > 0
            ? Format(STORE_AND_UPDATE, Address, write, WriteBack)
            : Format(STATEMENT, write.Replace(WRITE_ARGUMENT, Format(FIRST_ARGUMENT, Address)));
    }

    private static PpcLifted _LoadStoreD(Ctx x)
    {
        var d = x.D;
        var a = x.A;
        var op = x.Op;
        var update = op is LWZU or LBZU or STWU or STBU or LHZU or LHAU or STHU or LFSU or LFDU or STFSU or STFDU;
        if (update && a == 0) throw _No("update form with rA=0");

        var ea = a == 0 ? _Hex((uint)x.Simm) : Format(SUM, _R(a), _Hex((uint)x.Simm));
        var wb = update ? Format(WRITE_BACK, _R(a)) : string.Empty;
        var memory = new MemoryAccess(ea, wb, d);
        switch (op)
        {
            case LWZ: case LWZU: return x.Make(memory.Load(READ_WORD));
            case LBZ: case LBZU: return x.Make(memory.Load(READ_BYTE));
            case LHZ: case LHZU: return x.Make(memory.Load(READ_HALF));
            case LHA: case LHAU: return x.Make(memory.Load(READ_SIGNED_HALF));
            case STW: case STWU: return x.Make(memory.Store(Format(WRITE_WORD, _R(d))));
            case STB: case STBU: return x.Make(memory.Store(Format(WRITE_BYTE, _R(d))));
            case STH: case STHU: return x.Make(memory.Store(Format(WRITE_HALF, _R(d))));
            case LMW: return _TransferMultiple(x, ea, load: true);
            case STMW: return _TransferMultiple(x, ea, load: false);
            case LFS: case LFSU: return x.Make(Format(READ_SINGLE, ea, wb, _F(d), _P(d)));
            case LFD: case LFDU: return x.Make(Format(READ_DOUBLE, ea, wb, _F(d)));
            case STFS: case STFSU: return x.Make(memory.Store(Format(WRITE_SINGLE, _F(d))));
            default: return x.Make(memory.Store(Format(WRITE_DOUBLE, _F(d))));
        }
    }

    private static bool _UpdatesBase(int xo) => xo is
        LWZUX or LBZUX or STWUX or STBUX or LHZUX or LHAUX or STHUX or LFSUX or LFDUX or STFSUX or STFDUX;

    private static PpcLifted _IndexedLoadStore(Ctx x)
    {
        var d = x.D;
        var a = x.A;
        var b = x.B;
        var xo = x.Xo10;
        var update = _UpdatesBase(xo);
        if (update && a == 0) throw _No("indexed update with rA=0");

        var ea = Format(SUM, _Base(a), _R(b));
        var wb = update ? Format(WRITE_BACK, _R(a)) : string.Empty;
        var memory = new MemoryAccess(ea, wb, d);
        return xo switch
        {
            LWZX or LWZUX => x.Make(memory.Load(READ_WORD)),
            LBZX or LBZUX => x.Make(memory.Load(READ_BYTE)),
            LHZX or LHZUX => x.Make(memory.Load(READ_HALF)),
            LHAX or LHAUX => x.Make(memory.Load(READ_SIGNED_HALF)),
            LWBRX => x.Make(memory.Load(READ_REVERSED_WORD)),
            LHBRX => x.Make(memory.Load(READ_REVERSED_HALF)),
            STWX or STWUX => x.Make(memory.Store(Format(WRITE_WORD, _R(d)))),
            STBX or STBUX => x.Make(memory.Store(Format(WRITE_BYTE, _R(d)))),
            STHX or STHUX => x.Make(memory.Store(Format(WRITE_HALF, _R(d)))),
            STWBRX => x.Make(memory.Store(Format(WRITE_REVERSED_WORD, _R(d)))),
            STHBRX => x.Make(memory.Store(Format(WRITE_REVERSED_HALF, _R(d)))),
            LFSX or LFSUX => x.Make(Format(READ_SINGLE, ea, wb, _F(d), _P(d))),
            LFDX or LFDUX => x.Make(Format(READ_DOUBLE, ea, wb, _F(d))),
            STFSX or STFSUX => x.Make(memory.Store(Format(WRITE_SINGLE, _F(d)))),
            STFDX or STFDUX => x.Make(memory.Store(Format(WRITE_DOUBLE, _F(d)))),
            STFIWX => x.Make(memory.Store(Format(WRITE_INTEGER_FLOAT, _F(d)))),
            LSWI => _LoadStringImmediate(x, load: true),
            STSWI => _LoadStringImmediate(x, load: false),
            _ => throw _No($"op31 xo {xo}"),
        };
    }

    private static PpcLifted _TransferMultiple(Ctx x, string ea, bool load)
    {
        string Transfer(int r)
        {
            var offset = _Hex((uint)(r - x.D) * WORD_SIZE);
            return load ? Format(LOAD_MULTIPLE, _R(r), offset) : Format(STORE_MULTIPLE, offset, _R(r));
        }

        var code = string.Concat(Enumerable.Range(x.D, REGISTER_COUNT - x.D).Select(Transfer));
        return x.Make(Format(TRANSFER_BLOCK, ea, code));
    }

    private static PpcLifted _LoadStringImmediate(Ctx x, bool load)
    {
        var count = x.B == 0 ? MAX_STRING_BYTES : x.B;
        var words = (count + WORD_SIZE - 1) / WORD_SIZE;
        string TransferWord(int word)
        {
            var register = _R((x.D + word) % REGISTER_COUNT);
            var offset = word * WORD_SIZE;
            var bytes = Enumerable.Range(0, Math.Min(WORD_SIZE, count - offset));
            string Address(int k) => _Hex((uint)(offset + k));
            int Shift(int k) => (WORD_SIZE - 1 - k) * BITS_PER_BYTE;
            if (!load)
                return string.Concat(bytes.Select(k => Format(WRITE_STRING_BYTE, Address(k), register, Shift(k))));

            var parts = bytes.Select(k => Format(READ_STRING_BYTE, Address(k), Shift(k)));
            var expr = string.Join(COMBINE_BYTES, parts);
            return Format(SET_STRING_REGISTER, register, expr);
        }

        var code = string.Concat(Enumerable.Range(0, words).Select(TransferWord));
        return x.Make(Format(TRANSFER_BLOCK, _Base(x.A), code));
    }
}
