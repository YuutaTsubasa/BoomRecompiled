using static BitHelper;
using static System.String;
using System.Text;

namespace Boom.Wiiu.Gpu;

internal static partial class ShaderDecompiler
{
    private sealed partial class Translator
    {
        private static string _Scale(int omod) => omod switch { DOUBLE_SCALE => SCALE_DOUBLE, QUAD_SCALE => SCALE_QUAD, _ => FLOAT_HALF };
        private static string _Default(uint def) => def switch { BLACK_DEFAULT => BLACK, INVERSE_DEFAULT => WHITE_INVERSE, WHITE_DEFAULT => FLOAT_ONE, _ => FLOAT_ZERO };

        private void _Uniforms(StringBuilder sb)
        {
            var prefix = isVertex ? VERTEX_UNIFORM : PIXEL_UNIFORM;
            var ubBase = isVertex ? VS_UNIFORM_BASE : PS_UNIFORM_BASE;
            _uniformBanks.Order().ToList().ForEach(b => sb.AppendFormat(UNIFORM_BLOCK, ubBase + b, prefix, b, prefix, b));
            if (!_usesRegs) return;

            sb.AppendFormat(REG_BLOCK, isVertex ? VS_REG_BINDING : PS_REG_BINDING,
                isVertex ? VERTEX_BLOCK : PIXEL_BLOCK, isVertex ? VERTEX_REGS : PIXEL_REGS);
        }

        private void _Textures(StringBuilder sb)
        {
            _texKinds.OrderBy(k => k.Key).ToList().ForEach(binding =>
            {
                var (t, kind) = binding;
                var samplerType = kind switch
                {
                    TexKind.Tex1D => SAMPLER_1D, TexKind.Tex2DArray => SAMPLER_ARRAY, TexKind.Tex3D => SAMPLER_3D,
                    TexKind.Cube => SAMPLER_CUBE, TexKind.Shadow2D => SAMPLER_SHADOW, TexKind.Shadow2DArray => SAMPLER_ARRAY_SHADOW,
                    _ => SAMPLER_2D,
                };
                sb.Append(Format(TEXTURE_BINDING, (isVertex ? VS_TEXTURE_BASE : PS_TEXTURE_BASE) + t, samplerType, (isVertex ? VERTEX_TEXTURE : PIXEL_TEXTURE), t));
            });
        }

        private void _Interface(StringBuilder sb)
        {
            if (isVertex)
            {
                _vertexBuffers.Order().ToList().ForEach(vb =>
                {
                    sb.Append(Format(VERTEX_BUFFER, VERTEX_BUFFER_BASE + vb, vb, vb));
                    sb.Append(Format(BUFFER_READ, vb, vb, vb, vb));
                });

                sb.Append(STRIDES);
                paramToPsInput.Values.ToList().ForEach(loc =>
                    sb.AppendFormat(VERTEX_OUTPUT, loc, psFlat[loc] ? FLAT : string.Empty, loc));
            }
            else
            {
                var inputs = (int)Math.Min(MAX_SEMANTICS, pair.PsRegs[INPUT_COUNT]);
                Enumerable.Range(0, inputs).Where(fed.Contains).ToList().ForEach(k =>
                    sb.AppendFormat(PIXEL_INPUT, k, psFlat[k] ? FLAT : string.Empty, k));
                _colorOutputs.Order().ToList().ForEach(o => sb.AppendFormat(PIXEL_OUTPUT, o, o));
                sb.Append(ALPHA_PARAMS);
                sb.Append(GLSL_ALPHA_TEST);
            }
        }

        private void _Inputs(StringBuilder sb)
        {
            if (isVertex)
            {
                sb.Append(VERTEX_INIT);
            }
            else
            {
                var inputs = (int)Math.Min(MAX_SEMANTICS, pair.PsRegs[INPUT_COUNT]);
                Enumerable.Range(0, inputs).ToList().ForEach(k =>
                {
                    if (fed.Contains(k)) sb.Append(Format(VARYING_INIT, k, k));
                    else
                    {
                        var def = Extract(pair.PsRegs[FIRST_INPUT + k], DEFAULT_VALUE_SHIFT, CHANNEL_MASK);
                        sb.Append(Format(DEFAULT_INIT, k, _Default(def)));
                    }
                });

                var ctl0 = pair.PsRegs[COORD_CONTROL];
                var coords = pair.DoublePixels ? DOUBLE_COORD_INIT : COORD_INIT;
                if (HasAny(ctl0, Flag(INPUT_ENABLE))) sb.Append(Format(coords, Extract(ctl0, COORD_REG_SHIFT, COMPACT_MASK)));
                var ctl1 = pair.PsRegs[FACE_CONTROL];
                if (HasAny(ctl1, Flag(INPUT_ENABLE)))
                {
                    var chan = CHANNEL_NAMES[(int)Extract(ctl1, FACE_CHANNEL_SHIFT, CHANNEL_MASK)];
                    var allBits = HasAny(ctl1, Flag(FACE_ALL_BITS));
                    sb.Append(Format(FACE_INIT, Extract(ctl1, FACE_REG_SHIFT, COMPACT_MASK), chan, (allBits ? FACE_BITS : FACE_FLOAT)));
                }
            }
        }

        private string _Assemble()
        {
            var sb = new StringBuilder();
            sb.Append(VERSION);
            if (_usesSurfaceFilter) sb.Append(Graphics.ShaderPrelude.SURFACE_FILTER);
            _unsupported.Distinct().Aggregate(sb, (builder, u) => builder.Append(UNSUPPORTED).Append(u).Append(NEW_LINE));
            sb.Append(GLSL_BUILTINS);
            if (_needCube)
                sb.Append(GLSL_CUBE);
            _Uniforms(sb);
            _Textures(sb);
            _Interface(sb);
            sb.Append(MAIN);
            sb.Append(REGISTERS);
            if (_usesStack) sb.Append(MASK_STACK);
            if (_usesPred) sb.Append(PREDICATE_INIT);
            if (_usesAr) sb.Append(ADDRESS_INIT);
            if (_usesGrad) sb.Append(GRADIENT_INIT);
            _Inputs(sb);
            sb.Append(_body);
            if (isVertex && VideoOptions.Widescreen && !_vertexBuffers.Contains(VIEW_SLOT)) sb.Append(VIEW_TRANSFORM);
            if (isVertex) sb.Append(VULKAN_DEPTH);

            sb.Append(MAIN_END);
            return sb.ToString();
        }
    }
}
