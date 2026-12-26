using static BitHelper;
using static System.String;

namespace Boom.Wiiu.Gpu;

internal static partial class ShaderDecompiler
{
    private sealed partial class Translator
    {
        private bool _needCube;

        private void _Tex(uint addr, int count)
        {
            _Line(ACTIVE_BLOCK);
            _indent++;
            Enumerable.Range(0, count).ToList().ForEach(n => _Texture((int)addr * SLOT_WORDS + n * VECTOR_SIZE));

            _indent--;
            _Line(CLOSE_BLOCK);
        }

        private void _Texture(int b)
        {
            uint w0 = code[b], w1 = code[b + 1], w2 = code[b + TEX_WORD_OFFSET];
            var inst = (int)Mask(w0, COMPACT_MASK);
            var res = (int)Extract(w0, RESOURCE_ID_SHIFT, BYTE_MASK);
            var srcGpr = (int)Extract(w0, SOURCE_REG_SHIFT, REG_MASK);
            var srcRel = HasAny(w0, Flag(RELATIVE_SRC_BIT));
            var dstGpr = (int)Mask(w1, REG_MASK);
            var dstSel = new[] { (int)Extract(w1, DEST_SELECT_X_SHIFT, SELECTOR_MASK), (int)Extract(w1, DEST_SELECT_Y_SHIFT, SELECTOR_MASK), (int)Extract(w1, DEST_SELECT_Z_SHIFT, SELECTOR_MASK), (int)Extract(w1, DEST_SELECT_W_SHIFT, SELECTOR_MASK) };
            var normalized = new[] { Extract(w1, NORMAL_X_SHIFT, BIT_MASK), Extract(w1, NORMAL_Y_SHIFT, BIT_MASK), Extract(w1, NORMAL_Z_SHIFT, BIT_MASK), Extract(w1, NORMAL_W_SHIFT, BIT_MASK) };
            var offX = ShiftRight(ShiftLeft((int)Mask(w2, COMPACT_MASK), OFFSET_SIGN), OFFSET_SIGN);
            var offY = ShiftRight(ShiftLeft((int)Extract(w2, TEX_OFFSET_Y_SHIFT, COMPACT_MASK), OFFSET_SIGN), OFFSET_SIGN);
            var srcSel = new[] { (int)Extract(w2, SOURCE_X_SHIFT, SELECTOR_MASK), (int)Extract(w2, SOURCE_Y_SHIFT, SELECTOR_MASK), (int)Extract(w2, SOURCE_Z_SHIFT, SELECTOR_MASK), (int)Extract(w2, SOURCE_W_SHIFT, SELECTOR_MASK) };
            var src = srcRel ? Format(RELATIVE_SOURCE, srcGpr) : Format(SOURCE, srcGpr);
            if (srcRel) _usesAr = true;
            string S(int i) => srcSel[i] switch { < VECTOR_SIZE => Format(TEXTURE_FLOAT, src, CHANNEL_NAMES[srcSel[i]]), SELECT_ZERO => FLOAT_ZERO, SELECT_ONE => FLOAT_ONE, _ => FLOAT_ZERO };

            if (_TextureFetch(inst, S, res, w0, w2, src, dstGpr, dstSel)) return;

            var unit = res;
            if (unit >= TEXTURE_LIMIT) { _unsupported.Add(Format(BAD_RESOURCE, unit)); return; }

            var kinds = isVertex ? pair.VsTex : pair.PsTex;
            var kind = unit < kinds.Length ? kinds[unit] : TexKind.Tex2D;
            if (inst is >= TEX_COMPARE and <= TEX_COMPARE_LAST)
                kind = kind is TexKind.Tex2DArray or TexKind.Shadow2DArray ? TexKind.Shadow2DArray : TexKind.Shadow2D;
            _texKinds[unit] = kind;
            var tname = Format(INDEXED_NAME, (isVertex ? VERTEX_TEXTURE : PIXEL_TEXTURE), unit);
            var coords = _Coordinates(kind, S, normalized, tname, offX, offY);
            if (inst == TEX_GET_INFO)
            {
                _TextureInfo(kind, tname, dstGpr, dstSel);
                return;
            }

            var call = _Sample(inst, kind, tname, coords, S, src, srcSel);
            _Line(Format(SAMPLE_RESULT, call));
            _WriteDst(dstGpr, dstSel, TEX_RESULT);
            _Line(CLOSE_BLOCK);
        }

        private string _Coordinates(TexKind kind, Func<int, string> S, uint[] normalized, string tname, int offX, int offY)
        {
            string coords;
            var allNorm = normalized[0] != 0 && normalized[Y] != 0;
            string Coord2() => allNorm ? Format(UV, S(X), S(Y)) : Format(UV_NORMALIZE, S(X), S(Y), tname);
            switch (kind)
            {
                case TexKind.Tex1D: coords = S(X); break;
                case TexKind.Tex2DArray or TexKind.Shadow2DArray: coords = Format(LAYER_COORDS, Coord2(), S(Z)); break;
                case TexKind.Tex3D: coords = Format(UVW, S(X), S(Y), S(Z)); break;
                case TexKind.Cube: _needCube = true; coords = Format(CUBE_COORDS, S(X), S(Y), S(Z)); break;
                default: coords = Coord2(); break;
            }

            if ((offX != 0 || offY != 0) && kind is TexKind.Tex2D or TexKind.Tex2DArray or TexKind.Shadow2D or TexKind.Shadow2DArray)
            {
                var off = Format(NORMALIZE_OFFSET, offX / SUBTEXELS, offY / SUBTEXELS, tname);
                coords = kind is TexKind.Tex2D or TexKind.Shadow2D ? Format(ADD, coords, off) : Format(OFFSET_ARRAY, coords, off, coords);
            }

            return coords;
        }

        private void _TextureInfo(TexKind kind, string tname, int dstGpr, int[] dstSel)
        {
            var extra = kind is TexKind.Tex2D or TexKind.Shadow2D or TexKind.Cube ? EXTRA_DIMENSION : string.Empty;
            _Line(Format(QUERY, tname, extra, tname));
            _WriteDst(dstGpr, dstSel, TEX_RESULT);
            _Line(CLOSE_BLOCK);
        }

        private string _Sample(int inst, TexKind kind, string tname, string coords, Func<int, string> S, string src, int[] srcSel)
        {
            string call;
            var shadow = kind is TexKind.Shadow2D or TexKind.Shadow2DArray;
            switch (inst)
            {
                case TEX_GATHER: call = kind is TexKind.Tex2D or TexKind.Tex2DArray or TexKind.Cube ? Format(GATHER, tname, coords) : Format(SAMPLE, tname, coords); break;
                case TEX_SAMPLE when !isVertex && kind == TexKind.Tex2D:
                    _usesSurfaceFilter = true;
                    call = Format(FILTERED_SAMPLE, tname, coords);
                    break;
                case TEX_SAMPLE: call = shadow ? Format(TO_VECTOR, _ShadowSample(tname, kind, coords, FLOAT_ZERO, null)) : Format(SAMPLE, tname, coords); break;
                case TEX_SAMPLE_L: call = Format(SAMPLE_LOD, tname, coords, S(W)); break;
                case TEX_SAMPLE_LB: call = Format(SAMPLE_BIAS, tname, coords, S(W)); break;
                case TEX_SAMPLE_LZ: call = shadow ? Format(TO_VECTOR, _ShadowSample(tname, kind, coords, FLOAT_ZERO, FLOAT_ZERO)) : Format(SAMPLE_BASE, tname, coords); break;
                case TEX_SAMPLE_G: _usesGrad = true; call = kind == TexKind.Tex2D ? Format(SAMPLE_GRADIENT, tname, coords) : Format(SAMPLE, tname, coords); break;
                case TEX_COMPARE: call = Format(TO_VECTOR, _ShadowSample(tname, kind, coords, S(W), null)); break;
                case TEX_COMPARE_L or TEX_COMPARE_LZ: call = Format(TO_VECTOR, _ShadowSample(tname, kind, coords, S(W), FLOAT_ZERO)); break;
                case TEX_LOAD:
                {
                    var ic = kind switch
                    {
                        TexKind.Tex2D => Format(XY_INDEX, src, CHANNEL_NAMES[Mask(srcSel[0], CHANNEL_MASK)], src, CHANNEL_NAMES[Mask(srcSel[Y], CHANNEL_MASK)]),
                        _ => Format(XYZ_INDEX, src, CHANNEL_NAMES[Mask(srcSel[0], CHANNEL_MASK)], src, CHANNEL_NAMES[Mask(srcSel[Y], CHANNEL_MASK)], src, CHANNEL_NAMES[Mask(srcSel[Z], CHANNEL_MASK)]),
                    };
                    call = Format(FETCH, tname, ic, src);
                    break;
                }
                default:
                    _unsupported.Add(Format(BAD_TEX, inst));
                    call = EMPTY_SAMPLE;
                    break;
            }

            return call;
        }

        private bool _TextureFetch(int inst, Func<int, string> S, int res, uint w0, uint w2, string src, int dstGpr, int[] dstSel)
        {
            if (inst is TEX_SET_GRAD_H or TEX_SET_GRAD_V)
            {
                _usesGrad = true;
                _Line(Format(WRITE_GRADIENT, (inst == TEX_SET_GRAD_H ? GRADIENT_X : GRADIENT_Y), S(X), S(Y), S(Z), S(W)));
                return true;
            }

            if (inst is TEX_GET_GRAD_H or TEX_GET_GRAD_V)
            {
                var fn = inst == TEX_GET_GRAD_H ? DERIVATIVE_X : DERIVATIVE_Y;
                _Line(Format(READ_GRADIENT, fn, S(X), S(Y), S(Z), S(W)));
                _WriteDst(dstGpr, dstSel, TEX_RESULT);
                _Line(CLOSE_BLOCK);
                return true;
            }

            if (inst != TEX_VTX_FETCH) return false;

            if (res < UNIFORM_START || res >= UNIFORM_START + UNIFORM_BANKS)
            {
                _unsupported.Add(Format(BAD_FETCH, res));
                return true;
            }

            var bank = res - UNIFORM_START;
            _uniformBanks.Add(bank);
            var name = Format(INDEXED_NAME, isVertex ? VERTEX_UNIFORM : PIXEL_UNIFORM, bank);
            var selX = (int)Extract(w0, FETCH_CHANNEL_SHIFT, CHANNEL_MASK);
            var offset = (int)Mask(w2, TEX_OFFSET_MASK);
            _Line(Format(FETCH_UNIFORM, name, src, CHANNEL_NAMES[selX], offset / UNIFORM_BYTES));
            _WriteDst(dstGpr, dstSel, TEX_RESULT);
            _Line(CLOSE_BLOCK);
            return true;
        }

        private string _ShadowSample(string tname, TexKind kind, string coords, string reference, string? lod)
        {
            if (kind == TexKind.Shadow2D)
                return lod is null ? Format(SHADOW, tname, coords, reference) : Format(SHADOW_LOD, tname, coords, reference, lod);

            if (kind == TexKind.Shadow2DArray)
                return lod is null ? Format(SHADOW_ARRAY, tname, coords, reference) : Format(SHADOW_GRADIENT, tname, coords, reference);

            _unsupported.Add(Format(BAD_SHADOW, kind));
            return Format(SAMPLE_RED, tname, coords);
        }

        private void _WriteDst(int gpr, int[] sel, string value)
        {
            Array.ForEach(CHANNELS, i =>
            {
                var s = sel[i];
                if (s == UNUSED_CHANNEL) return;

                var v = s switch { < VECTOR_SIZE => Format(COMPONENT, value, CHANNEL_NAMES[s]), SELECT_ZERO => ZERO_LITERAL, SELECT_ONE => FLOAT_ONE_BITS, _ => ZERO_LITERAL };
                _Line(Format(WRITE_COMPONENT, gpr, CHANNEL_NAMES[i], v));
            });
        }

        private void _Vtx(uint addr, int count) => _unsupported.Add(Format(BAD_VERTEX, count));
    }
}
