using static BitHelper;
using System.Text.RegularExpressions;

namespace Boom.Wiiu;

internal static class Printf
{
    private sealed class Args(Cpu c, int firstGpr)
    {
        private const int FIRST_FPR = 1, FPR2 = 2, FPR3 = 3, FPR4 = 4, FPR5 = 5, FPR6 = 6, FPR7 = 7, LAST_FPR = 8;
        private const int STACK_OFFSET = 8, GPR_COUNT = 8, ARG_BASE = 3, WORD_BYTES = 4, ODD = 1, PAIR_LIMIT = 7;
        private const int WORD_BITS = 32, PADDING = 7, PAIR_BYTES = 8;
        private const uint ALIGN_MASK = 7u;

        private int _gpr = firstGpr;
        private int _fpr = FIRST_FPR;
        private uint _stack = c.r1 + STACK_OFFSET;

        public uint Next()
        {
            if (_gpr < GPR_COUNT) return c.GetGpr(ARG_BASE + _gpr++);

            var v = M.R32(_stack);
            _stack += WORD_BYTES;
            return v;
        }

        public ulong Next64()
        {
            if (_gpr < GPR_COUNT && Mask(_gpr, ODD) == ODD) _gpr++;
            if (_gpr < PAIR_LIMIT)
            {
                var hi = c.GetGpr(ARG_BASE + _gpr++);
                var lo = c.GetGpr(ARG_BASE + _gpr++);
                return Combine(ShiftLeft((ulong)hi, WORD_BITS), lo);
            }

            _gpr = GPR_COUNT;
            _stack = Without(_stack + PADDING, ALIGN_MASK);
            var v = M.R64(_stack);
            _stack += PAIR_BYTES;
            return v;
        }

        public double NextDouble()
        {
            if (_fpr <= LAST_FPR)
            {
                return _fpr++ switch
                {
                    FIRST_FPR => c.f1, FPR2 => c.f2, FPR3 => c.f3, FPR4 => c.f4, FPR5 => c.f5, FPR6 => c.f6, FPR7 => c.f7, _ => c.f8,
                };
            }

            _stack = Without(_stack + PADDING, ALIGN_MASK);
            var v = M.RF64(_stack);
            _stack += PAIR_BYTES;
            return v;
        }
    }

    private const string PLACEHOLDER = @"%(?<flags>[-+ #0]*)(?<width>\*?\d*)(?:\.(?<precision>\*?\d*))?(?<length>[hlLqjzt]*)(?<specifier>[\s\S]?)";
    private const string FLAGS = "flags", WIDTH = "width", PRECISION = "precision", LENGTH = "length", SPECIFIER = "specifier";
    private const string LONG_LONG = "ll", LONG_ALIASES = "Lqj", PADDED = "diuxXp";
    private const char DYNAMIC = '*', LEFT = '-', ZERO_PAD = '0', SPACE = ' ';
    private const int UNSET = -1;

    public static string Format(Cpu c, uint formatAddress, int firstGpr)
    {
        var args = new Args(c, firstGpr);
        return Regex.Replace(M.ReadCString(formatAddress), PLACEHOLDER, match => _Render(match, args));
    }

    private static string _Number(string field, Args args)
    {
        if (!field.StartsWith(DYNAMIC)) return field;

        const int prefix = 1;
        return ((int)args.Next()).ToString() + field[prefix..];
    }

    private static string _Render(Match match, Args args)
    {
        const int emptyPrecision = 0;
        var fields = match.Groups;
        var flags = fields[FLAGS].Value;
        var width = _Number(fields[WIDTH].Value, args);
        var precision = UNSET;
        if (fields[PRECISION].Success)
        {
            var digits = _Number(fields[PRECISION].Value, args);
            precision = digits.Length == 0 ? emptyPrecision : int.Parse(digits);
        }

        var length = fields[LENGTH].Value;
        var spec = fields[SPECIFIER].Value;
        if (spec.Length == 0) return string.Empty;

        var wide = length.Contains(LONG_LONG) || length.Any(LONG_ALIASES.Contains);
        var text = _Value(args, spec[0], wide, precision);
        if (!int.TryParse(width, out var padded) || text.Length >= padded) return text;

        if (flags.Contains(LEFT)) return text.PadRight(padded);

        var fill = flags.StartsWith(ZERO_PAD) && PADDED.Contains(spec[0]) ? ZERO_PAD : SPACE;
        return text.PadLeft(padded, fill);
    }

    private static string _Value(Args args, char spec, bool wide, int precision)
    {
        const char signed = 'd', integer = 'i', unsigned = 'u', hex = 'x', upperHex = 'X';
        const char pointer = 'p', character = 'c', text = 's', fixedPoint = 'f', upperFixed = 'F';
        const char exponent = 'e', upperExponent = 'E', general = 'g', upperGeneral = 'G', escape = '%';
        const string lowerFormat = "x", upperFormat = "X", addressPrefix = "0x", addressFormat = "x8", fixedFormat = "F";
        const int defaultPrecision = 6;
        var culture = System.Globalization.CultureInfo.InvariantCulture;
        return spec switch
        {
            escape => escape.ToString(),
            signed or integer => wide ? ((long)args.Next64()).ToString() : ((int)args.Next()).ToString(),
            unsigned => wide ? args.Next64().ToString() : args.Next().ToString(),
            hex => wide ? args.Next64().ToString(lowerFormat) : args.Next().ToString(lowerFormat),
            upperHex => wide ? args.Next64().ToString(upperFormat) : args.Next().ToString(upperFormat),
            pointer => addressPrefix + args.Next().ToString(addressFormat),
            character => ((char)(byte)args.Next()).ToString(),
            text => _Text(args.Next(), precision),
            fixedPoint or upperFixed => args.NextDouble().ToString(fixedFormat + (precision < 0 ? defaultPrecision : precision), culture),
            exponent or upperExponent or general or upperGeneral => args.NextDouble().ToString(culture),
            _ => escape.ToString() + spec
        };
    }

    private static string _Text(uint address, int precision)
    {
        var value = M.ReadCString(address);
        return precision >= 0 && value.Length > precision ? value[..precision] : value;
    }
}
