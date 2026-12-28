using static BitHelper;
using static System.String;
using System.Text;

namespace Boom.Wiiu.Gpu;

internal enum TexKind : byte { Tex2D, Tex2DArray, Tex3D, Cube, Tex1D, Shadow2D, Shadow2DArray }

internal readonly record struct Attrib(uint Location, uint Buffer, uint Offset, uint Format, uint Type, uint Divisor, uint Mask, uint Endian);

internal sealed class ShaderPair
{
    public bool DoublePixels;
    public required uint[] VsCode;
    public required uint[] PsCode;
    public required uint[] VsRegs;
    public required uint[] PsRegs;
    public required Attrib[] Attribs;
    public required TexKind[] VsTex;
    public required TexKind[] PsTex;
}

internal static partial class ShaderDecompiler
{

    public sealed class StageInfo
    {
        public int[] UniformBanks = [];
        public bool UsesRegs;
        public (int Unit, TexKind Kind)[] Textures = [];
        public int[] VertexBuffers = [];
        public int[] ColorOutputs = [];
        public string[] Unsupported = [];
    }

    private sealed partial class Translator(uint[] code, bool isVertex, ShaderPair pair, Dictionary<int, int> paramToPsInput, bool[] psFlat, HashSet<int> fed)
    {
        private readonly record struct Kcache(int Bank0, int Bank1, int Mode0, int Mode1, int Addr0, int Addr1);

        private struct AluIns
        {
            public uint W0, W1;
            public bool Op3;
            public int Inst;
            public int Unit;
        }
        private readonly StringBuilder _body = new();
        private readonly HashSet<int> _uniformBanks = new();
        private readonly Dictionary<int, TexKind> _texKinds = new();

        public StageInfo Info() => new()
        {
            UniformBanks = _uniformBanks.Order().ToArray(),
            UsesRegs = _usesRegs,
            Textures = _texKinds.OrderBy(k => k.Key).Select(k => (k.Key, k.Value)).ToArray(),
            VertexBuffers = _vertexBuffers.Order().ToArray(),
            ColorOutputs = _colorOutputs.Order().ToArray(),
            Unsupported = _unsupported.Distinct().ToArray(),
        };
        private bool _usesRegs, _usesAr, _usesStack, _usesPred, _usesGrad, _usesSurfaceFilter;
        private readonly HashSet<int> _colorOutputs = new();
        private int _indent = INITIAL_INDENT;
        private readonly List<string> _unsupported = new();

        private void _Line(string s) => _body.Append(SPACE, _indent * INDENT_WIDTH).Append(s).Append(NEW_LINE);

        public string Run()
        {
            var ended = Enumerable.Range(0, code.Length / SLOT_WORDS).Any(_Clause);
            if (!ended) _unsupported.Add(END_OF_PROGRAM);
            return _Assemble();
        }

        private bool _Clause(int i)
        {
            var w0 = code[SLOT_WORDS * i];
            var w1 = code[SLOT_WORDS * i + 1];
            var cf7 = Extract(w1, CF_INST_SHIFT, REG_MASK);
            if (cf7 >= ALU_CLAUSE)
            {
                _AluClause(w0, w1);
                return false;
            }

            var eop = HasAny(w1, Flag(END_FLAG));
            var popCount = (int)Mask(w1, SELECTOR_MASK);
            var cfCount = (int)Combine(Extract(w1, CF_COUNT_SHIFT, SELECTOR_MASK), ShiftLeft(Extract(w1, CF_HIGH_SHIFT, BIT_MASK), COUNT_HIGH_SHIFT)) + 1;
            switch (cf7)
            {
                case CF_NOP: break;
                case CF_TEX: _Tex(w0, cfCount); break;
                case CF_VTX or CF_VTX_TC: _Vtx(w0, cfCount); break;
                case CF_JUMP: break;
                case CF_PUSH: _Push(); break;
                case CF_PUSH_ELSE: _Push(); _Else(); break;
                case CF_ELSE: _Else(); break;
                case CF_POP: _Pop(popCount); break;
                case CF_POP_JUMP: _Pop(popCount); break;
                case CF_LOOP_START or CF_LOOP_DX10 or CF_LOOP_NO_AL: _LoopStart(); break;
                case CF_LOOP_END: _LoopEnd(); break;
                case CF_CONTINUE: _Line(ACTIVE_CONTINUE); break;
                case CF_BREAK: _Line(ACTIVE_BREAK); break;
                case CF_FETCH: if (isVertex) _FetchAttributes(); break;
                case CF_RETURN: break;
                case CF_EXPORT or CF_EXPORT_DONE: _Export(w0, w1); break;
                default: _unsupported.Add(Format(BAD_CF, cf7)); break;
            }

            return eop;
        }

        private void _AluClause(uint w0, uint w1)
        {
            var aluInst = Extract(w1, ALU_INST_SHIFT, NIBBLE_MASK);
            var addr = Mask(w0, ALU_ADDRESS_MASK);
            var count = Extract(w1, ALU_COUNT_SHIFT, REG_MASK) + 1;
            var kc = new Kcache(
                (int)Extract(w0, BANK_FIRST_SHIFT, NIBBLE_MASK), (int)Extract(w0, BANK_SECOND_SHIFT, NIBBLE_MASK), (int)Extract(w0, MODE_FIRST_SHIFT, CHANNEL_MASK), (int)Mask(w1, CHANNEL_MASK),
                (int)Extract(w1, ADDRESS_FIRST_SHIFT, BYTE_MASK), (int)Extract(w1, ADDRESS_SECOND_SHIFT, BYTE_MASK));
            if (aluInst == ALU_PUSH) _Push();
            _Alu(addr, count, kc);
            switch (aluInst)
            {
                case ALU_NORMAL or ALU_PUSH: break;
                case ALU_POP: _Pop(POP_SINGLE); break;
                case ALU_POP_TWO: _Pop(POP_DOUBLE); break;
                case ALU_ELSE: _Else(); break;
                case ALU_CONTINUE: _Line(Format(INACTIVE_CONTINUE, _loopDepth - 1)); break;
                case ALU_BREAK: _Line(INACTIVE_BREAK); break;
                default: _unsupported.Add(Format(BAD_ALU_CF, aluInst)); break;
            }
        }

        private int _loopDepth;

        private void _LoopStart()
        {
            _usesAr = true;
            _Line(Format(SAVE_ACTIVE, _loopDepth));
            _Line(Format(LOOP_HEADER, _loopDepth, _loopDepth, _loopDepth));
            _indent++;
            _Line(Format(LOOP_INDEX, _loopDepth));
            _loopDepth++;
        }

        private void _LoopEnd()
        {
            if (_loopDepth == 0) { _unsupported.Add(UNMATCHED_LOOP); return; }

            _loopDepth--;
            _Line(INACTIVE_BREAK);
            _indent--;
            _Line(CLOSE_BLOCK);
            _Line(Format(RESTORE_ACTIVE, _loopDepth));
        }

        private void _Push()
        {
            _usesStack = true;
            _Line(PUSH_MASK);
        }

        private void _Pop(int n)
        {
            if (n <= 0) return;

            _usesStack = true;
            _Line(Format(POP_MASK, n));
        }

        private void _Else()
        {
            _usesStack = true;
            _Line(ELSE_MASK);
        }
    }
    private const int MAX_SEMANTICS = 32;
    private const int INPUT_COUNT = 4;
    private const int FIRST_INPUT = 5;
    private const int BYTE_MASK = 0xFF;
    private const int FLAT_BIT = 10;
    private const int MAX_OUTPUT_WORDS = 10;
    private const int OUTPUT_COUNT = 3;
    private const int FIRST_OUTPUT = 4;
    private const int VECTOR_SIZE = 4;
    private const int BYTE_BITS = 8;

    public const int VS_UNIFORM_BASE = 0, PS_UNIFORM_BASE = 16, VS_REG_BINDING = 32, PS_REG_BINDING = 33, VERTEX_BUFFER_BASE = 40;
    public const int VS_TEXTURE_BASE = 18;
    internal const int VIEW_SLOT = 15;

    public static (string Vs, string Ps, StageInfo VsInfo, StageInfo PsInfo) Translate(ShaderPair p)
    {
        var psInputs = (int)Math.Min(MAX_SEMANTICS, p.PsRegs[INPUT_COUNT]);
        var controls = Enumerable.Range(0, psInputs).Select(k => p.PsRegs[FIRST_INPUT + k]).ToArray();
        var psSemantic = controls.Select(c => (int)Mask(c, BYTE_MASK)).ToArray();
        var psFlat = controls.Select(c => HasAny(c, Flag(FLAT_BIT))).ToArray();
        var vsOutIds = (int)Math.Min(MAX_OUTPUT_WORDS, p.VsRegs[OUTPUT_COUNT]);
        var paramToPsInput = new Dictionary<int, int>();
        Enumerable.Range(0, vsOutIds * VECTOR_SIZE).ToList().ForEach(i =>
        {
            var semantic = (int)Extract(p.VsRegs[FIRST_OUTPUT + i / VECTOR_SIZE], BYTE_BITS * (i % VECTOR_SIZE), BYTE_MASK);
            if (semantic == BYTE_MASK) return;

            var k = Array.IndexOf(psSemantic, semantic);
            if (k >= 0) paramToPsInput[i] = k;
        });

        var fed = new HashSet<int>(paramToPsInput.Values);

        var vt = new Translator(p.VsCode, isVertex: true, p, paramToPsInput, psFlat, fed);
        var pt = new Translator(p.PsCode, isVertex: false, p, paramToPsInput, psFlat, fed);
        var vs = vt.Run();
        var ps = pt.Run();
        return (vs, ps, vt.Info(), pt.Info());
    }
}
