namespace Boom.Wiiu.Gpu;

internal static partial class ShaderDecompiler
{
    private sealed partial class Translator
    {
        private const string END_OF_PROGRAM = "ran off the end of the program";
        private const string INACTIVE_CONTINUE = "if (!act) {{ act = la{0}; continue; }}";
        private const string INACTIVE_BREAK = "if (!act) break;";
        private const string BAD_ALU_CF = "ALU CF {0}";
        private const string ACTIVE_CONTINUE = "if (act) continue;";
        private const string ACTIVE_BREAK = "if (act) break;";
        private const string BAD_CF = "CF 0x{0:X2}";
        private const string SAVE_ACTIVE = "bool la{0} = act;";
        private const string LOOP_HEADER = "for (int li{0} = 0; li{1} < 1024; li{2}++) {{";
        private const string LOOP_INDEX = "AL = li{0};";
        private const string UNMATCHED_LOOP = "LOOP_END without LOOP_START";
        private const string CLOSE_BLOCK = "}";
        private const string RESTORE_ACTIVE = "act = la{0};";
        private const string PUSH_MASK = "stk[sp++] = act;";
        private const string POP_MASK = "sp -= {0}; act = stk[sp];";
        private const string ELSE_MASK = "act = stk[sp - 1] && !act;";
        private const string ACTIVE_BLOCK = "if (act) {";
        private const string NEXT_MASK = "bool actNext = act;";
        private const string APPLY_MASK = "act = actNext;";
        private const string CHANNEL_NAMES = "xyzw";
        private const string ADDRESS_REGISTER = "AR.{0}";
        private const string LOOP_REGISTER = "AL";
        private const string RELATIVE_REG = "R[{0} + {1}].{2}";
        private const string REGISTER = "R[{0}].{1}";
        private const string VERTEX_UNIFORM = "vu";
        private const string PIXEL_UNIFORM = "pu";
        private const string INDEXED_NAME = "{0}{1}";
        private const string RELATIVE_UNIFORM = "{0}[{1} + {2}].{3}";
        private const string UNIFORM = "{0}[{1}].{2}";
        private const string VERTEX_REGS = "vregs";
        private const string PIXEL_REGS = "pregs";
        private const string ZERO_LITERAL = "0";
        private const string FLOAT_ONE_BITS = "0x3F800000";
        private const string INTEGER_ONE = "1";
        private const string INTEGER_NEGATIVE = "-1";
        private const string FLOAT_HALF_BITS = "0x3F000000";
        private const string LITERAL = "int(0x{0:X8}u)";
        private const string PREVIOUS_VECTOR = "PV.{0}";
        private const string PREVIOUS_SCALAR = "PS";
        private const string BAD_SOURCE = "ALU src sel {0}";
        private const string FLOAT_ZERO = "0.0";
        private const string FLOAT_ONE = "1.0";
        private const string FLOAT_HALF = "0.5";
        private const string AS_FLOAT = "intBitsToFloat({0})";
        private const string ABSOLUTE = "abs({0})";
        private const string NEGATE = "(-{0})";
        private const string OPEN_BLOCK = "{";
        private const string TO_UINT = "uint({0})";
        private const string MAC = "mul_nonieee({0}, {1}) + {2}";
        private const string MAC_DOUBLE = "(mul_nonieee({0}, {1}) + {2}) * 2.0";
        private const string MAC_QUAD = "(mul_nonieee({0}, {1}) + {2}) * 4.0";
        private const string MAC_HALF = "(mul_nonieee({0}, {1}) + {2}) * 0.5";
        private const string IEEE_MAC = "{0} * {1} + {2}";
        private const string IEEE_MAC_DOUBLE = "({0} * {1} + {2}) * 2.0";
        private const string IEEE_MAC_QUAD = "({0} * {1} + {2}) * 4.0";
        private const string IEEE_MAC_HALF = "({0} * {1} + {2}) * 0.5";
        private const string CHOOSE_ZERO = "({0} == 0.0 ? {1} : {2})";
        private const string CHOOSE_POSITIVE = "({0} > 0.0 ? {1} : {2})";
        private const string CHOOSE_NONNEGATIVE = "({0} >= 0.0 ? {1} : {2})";
        private const string INTEGER_ZERO_SELECT = "({0} == 0 ? {1} : {2})";
        private const string INTEGER_POSITIVE_SELECT = "({0} > 0 ? {1} : {2})";
        private const string INTEGER_NONNEGATIVE_SELECT = "({0} >= 0 ? {1} : {2})";
        private const string BAD_OP3 = "OP3 0x{0:X}";
        private const string SUM = "{0} + {1}";
        private const string MULTIPLY = "mul_nonieee({0}, {1})";
        private const string IEEE_MULTIPLY = "{0} * {1}";
        private const string MAXIMUM = "max({0}, {1})";
        private const string MINIMUM = "min({0}, {1})";
        private const string SET_EQUAL = "({0} == {1} ? 1.0 : 0.0)";
        private const string SET_GREATER = "({0} > {1} ? 1.0 : 0.0)";
        private const string SET_NOT_LESS = "({0} >= {1} ? 1.0 : 0.0)";
        private const string SET_DIFFERENT = "({0} != {1} ? 1.0 : 0.0)";
        private const string MASK_EQUAL = "({0} == {1} ? -1 : 0)";
        private const string MASK_GREATER = "({0} > {1} ? -1 : 0)";
        private const string MASK_NOT_LESS = "({0} >= {1} ? -1 : 0)";
        private const string MASK_DIFFERENT = "({0} != {1} ? -1 : 0)";
        private const string FRACTION = "fract({0})";
        private const string TRUNCATE = "trunc({0})";
        private const string CEILING = "ceil({0})";
        private const string ROUND = "roundEven({0})";
        private const string FLOOR = "floor({0})";
        private const string MOVE_ADDRESS = "AR.{0} = clamp(int(floor({1})), -256, 255);";
        private const string MOVE_INT_ADDRESS = "AR.{0} = {1};";
        private const string ABOVE = "uint({0}) > uint({1})";
        private const string AT_LEAST = "uint({0}) >= uint({1})";
        private const string EQUAL = "{0} == {1}";
        private const string GREATER = "{0} > {1}";
        private const string NOT_LESS = "{0} >= {1}";
        private const string DIFFERENT = "{0} != {1}";
        private const string KILL_EQUAL = "if ({0} == {1}) discard;";
        private const string KILL_GREATER = "if ({0} > {1}) discard;";
        private const string KILL_NOT_LESS = "if ({0} >= {1}) discard;";
        private const string KILL_DIFFERENT = "if ({0} != {1}) discard;";
        private const string BIT_AND = "({0} & {1})";
        private const string BIT_OR = "({0} | {1})";
        private const string BIT_XOR = "({0} ^ {1})";
        private const string BIT_NOT = "(~{0})";
        private const string ADD = "({0} + {1})";
        private const string SUBTRACT = "({0} - {1})";
        private const string UNSIGNED_MAX = "int(max({0}, {1}))";
        private const string UNSIGNED_MIN = "int(min({0}, {1}))";
        private const string MUL_PREFIX = "mul_nonieee(";
        private const string PAREN = "(";
        private const string SEPARATOR = ", ";
        private const string PRODUCT = " * ";
        private const string DOT_TERM = "{0}{1}{2}{3})";
        private const string PLUS = " + ";
        private const string DOT_DECL = "float dot4 = {0};";
        private const string DOT_RESULT = "dot4";
        private const string CUBE_DECL = "vec4 cubeR = cube_face(vec3({0}, {1}, {2}));";
        private const string BAD_CUBE = "CUBE with fewer than 4 slots";
        private const string CUBE_RESULT = "cubeR";
        private const string CUBE_CHANNEL = "cubeR.{0}";
        private const string MAX_DECL = "float max4 = {0};";
        private const string MAX_RESULT = "max4";
        private const string EXPONENT = "exp2({0})";
        private const string CLAMP_LOG = "max(log2({0}), -3.402823466e+38)";
        private const string LOGARITHM = "log2({0})";
        private const string RECIPROCAL = "recip_ff({0})";
        private const string IEEE_RECIPROCAL = "(1.0 / {0})";
        private const string RSQ = "rsq_ff({0})";
        private const string IEEE_RSQ = "inversesqrt({0})";
        private const string SQRT = "sqrt({0})";
        private const string TO_INT = "int({0})";
        private const string TO_FLOAT = "float({0})";
        private const string SINE = "sin({0} * 6.2831853)";
        private const string COSINE = "cos({0} * 6.2831853)";
        private const string SIGNED_SHIFT = "({0} >> ({1} & 31))";
        private const string UNSIGNED_SHIFT = "int({0} >> uint({1} & 31))";
        private const string LEFT_SHIFT = "({0} << ({1} & 31))";
        private const string INTEGER_PRODUCT = "({0} * {1})";
        private const string SIGNED_HIGH = "mulhi_i({0}, {1})";
        private const string UNSIGNED_PRODUCT = "int({0} * {1})";
        private const string UNSIGNED_HIGH = "mulhi_u({0}, {1})";
        private const string UNSIGNED_CAST = "int(uint(max({0}, 0.0)))";
        private const string BAD_OP2 = "OP2 0x{0:X}";
        private const string TEST = "bool p{0} = {1};";
        private const string PREDICATE = "(p{0} ? 1.0 : 0.0)";
        private const string WRITE_PRED = "pred = p{0};";
        private const string WRITE_EXEC = "actNext = p{0};";
        private const string SCALE = "({0}) * {1}";
        private const string CLAMP = "clamp({0}, 0.0, 1.0)";
        private const string AS_INT = "floatBitsToInt({0})";
        private const string UNITS = "xyzwt";
        private const string RESULT_DECL = "int r{0} = {1};";
        private const string RESULT = "r{0}";
        private const string RELATIVE_DST = "R[{0} + AR.x].{1}";
        private const string IF_PRED = "if (pred) ";
        private const string IF_NOT_PRED = "if (!pred) ";
        private const string GUARDED_WRITE = "{0}{1} = {2};";
        private const string WRITE_VECTOR = "PV.{0} = {1};";
        private const string WRITE_SCALAR = "PS = {0};";
        private const string RELATIVE_SOURCE = "R[{0} + AR.x]";
        private const string SOURCE = "R[{0}]";
        private const string TEXTURE_FLOAT = "intBitsToFloat({0}.{1})";
        private const string GRADIENT_X = "gradH";
        private const string GRADIENT_Y = "gradV";
        private const string WRITE_GRADIENT = "{0} = vec4({1}, {2}, {3}, {4});";
        private const string DERIVATIVE_X = "dFdx";
        private const string DERIVATIVE_Y = "dFdy";
        private const string READ_GRADIENT = "{{ vec4 g = {0}(vec4({1}, {2}, {3}, {4})); ivec4 gi = floatBitsToInt(g);";
        private const string TEX_RESULT = "gi";
        private const string FETCH_UNIFORM = "{{ ivec4 gi = {0}[{1}.{2} + {3}];";
        private const string BAD_FETCH = "vertex fetch from resource {0} in a TEX clause";
        private const string BAD_RESOURCE = "texture resource {0}";
        private const string VERTEX_TEXTURE = "vt";
        private const string PIXEL_TEXTURE = "pt";
        private const string UV = "vec2({0}, {1})";
        private const string UV_NORMALIZE = "vec2({0}, {1}) / vec2(textureSize({2}, 0).xy)";
        private const string LAYER_COORDS = "vec3({0}, round({1}))";
        private const string UVW = "vec3({0}, {1}, {2})";
        private const string CUBE_COORDS = "cube_dir(vec3({0}, {1}, {2}))";
        private const string NORMALIZE_OFFSET = "vec2({0:0.0###}, {1:0.0###}) / vec2(textureSize({2}, 0).xy)";
        private const string OFFSET_ARRAY = "vec3(({0}).xy + {1}, ({2}).z)";
        private const string GATHER = "textureGather({0}, {1})";
        private const string FILTERED_SAMPLE = "sampleSurface({0}, {1})";
        private const string SAMPLE = "texture({0}, {1})";
        private const string TO_VECTOR = "vec4({0})";
        private const string SAMPLE_LOD = "textureLod({0}, {1}, {2})";
        private const string SAMPLE_BIAS = "texture({0}, {1}, {2})";
        private const string SAMPLE_BASE = "textureLod({0}, {1}, 0.0)";
        private const string SAMPLE_GRADIENT = "textureGrad({0}, {1}, gradH.xy, gradV.xy)";
        private const string XY_INDEX = "ivec2({0}.{1}, {2}.{3})";
        private const string XYZ_INDEX = "ivec3({0}.{1}, {2}.{3}, {4}.{5})";
        private const string FETCH = "texelFetch({0}, {1}, {2}.w)";
        private const string EXTRA_DIMENSION = ", 1";
        private const string QUERY = "{{ ivec4 gi = ivec4(textureSize({0}, 0){1}, textureQueryLevels({2}));";
        private const string BAD_TEX = "TEX inst 0x{0:X}";
        private const string EMPTY_SAMPLE = "vec4(0.0)";
        private const string SAMPLE_RESULT = "{{ ivec4 gi = floatBitsToInt({0});";
        private const string SHADOW = "texture({0}, vec3({1}, {2}))";
        private const string SHADOW_LOD = "textureLod({0}, vec3({1}, {2}), {3})";
        private const string SHADOW_ARRAY = "texture({0}, vec4({1}, {2}))";
        private const string SHADOW_GRADIENT = "textureGrad({0}, vec4({1}, {2}), vec2(0.0), vec2(0.0))";
        private const string BAD_SHADOW = "shadow sample on {0}";
        private const string SAMPLE_RED = "texture({0}, {1}).x";
        private const string COMPONENT = "{0}.{1}";
        private const string WRITE_COMPONENT = "R[{0}].{1} = {2};";
        private const string BAD_VERTEX = "VTX clause ({0})";
        private const string INSTANCE_DIVISOR = "(BOOM_INSTANCE / {0})";
        private const string INSTANCE_ID = "BOOM_INSTANCE";
        private const string VERTEX_ID = "BOOM_VERTEX";
        private const string ATTRIBUTE_ADDRESS = "{{ int va = {0} * vbStride[{1}] + {2} - vbBase[{3}];";
        private const string ATTRIBUTE_VALUE = "  ivec4 v = {0};";
        private const string SWIZZLE = "v.{0}";
        private const string ATTRIBUTE_WRITE = "  R[{0}].{1} = {2};";
        private const string BAD_FORMAT = "attrib format 0x{0:X}";
        private const string DEFAULT_ATTRIBUTE = "ivec4(0, 0, 0, 0x3F800000)";
        private const string SWAP_HALF = "swap16(vbr{0}(va + {1}))";
        private const string SWAP_WORD = "swap32(vbr{0}(va + {1}))";
        private const string READ_VERTEX = "vbr{0}(va + {1})";
        private const string MASK_COMPONENT = "(({0} >> {1}) & 0x{2:X}u)";
        private const string UNPACK_HALF = "floatBitsToInt(unpackHalf2x16({0}).x)";
        private const string SIGN_EXTEND = "(int({0} << {1}) >> {2})";
        private const string FLOAT_BITS = "floatBitsToInt(float({0}))";
        private const string NORMALIZE_SIGNED = "floatBitsToInt(max(float({0}) / {1}.0, -1.0))";
        private const string NORMALIZE_UNSIGNED = "floatBitsToInt(float({0}) / {1}.0)";
        private const string INT_VECTOR = "ivec4({0})";
        private const string RELATIVE_EXPORT = "relative export";
        private const string EXPORT_COMPONENT = "intBitsToFloat(R[{0}].{1})";
        private const string VECTOR = "vec4({0}, {1}, {2}, {3})";
        private const string POSITION = "gl_Position = {0};";
        private const string POINT_SIZE = "gl_PointSize = {0};";
        private const string VARYING = "v{0} = {1};";
        private const string ALPHA_TEST = "{{ vec4 c = {0}; if (!alpha_test(c.a)) discard; o0 = c; }}";
        private const string COLOR = "o{0} = {1};";
        private const string DEPTH = "gl_FragDepth = {0};";
        private const string SCALE_DOUBLE = "2.0";
        private const string SCALE_QUAD = "4.0";
        private const string BLACK = "0.0, 0.0, 0.0, 1.0";
        private const string WHITE_INVERSE = "1.0, 1.0, 1.0, 0.0";
        private const string VERSION = "#version 450 core\n" + Graphics.ShaderPrelude.GLSL;
        private const string UNSUPPORTED = "// UNSUPPORTED: ";
        private const string UNIFORM_BLOCK = "layout(std430, binding = {0}) readonly buffer UB{1}{2} {{ ivec4 {3}{4}[]; }};\n";
        private const string VERTEX_BLOCK = "VRegs";
        private const string PIXEL_BLOCK = "PRegs";
        private const string REG_BLOCK = "layout(std430, binding = {0}) readonly buffer {1} {{ ivec4 {2}[]; }};\n";
        private const string SAMPLER_1D = "sampler1D";
        private const string SAMPLER_ARRAY = "sampler2DArray";
        private const string SAMPLER_3D = "sampler3D";
        private const string SAMPLER_CUBE = "samplerCube";
        private const string SAMPLER_SHADOW = "sampler2DShadow";
        private const string SAMPLER_ARRAY_SHADOW = "sampler2DArrayShadow";
        private const string SAMPLER_2D = "sampler2D";
        private const string TEXTURE_BINDING = "BOOM_SAMPLER({0}) uniform {1} {2}{3};\n";
        private const string VERTEX_BUFFER = "layout(std430, binding = {0}) readonly buffer VB{1} {{ uint vb{2}[]; }};\n";
        private const string BUFFER_READ = "uint vbr{0}(int a) {{ int w = a >> 2, s = (a & 3) * 8; return s == 0 ? vb{1}[w] : (vb{2}[w] >> s) | (vb{3}[w + 1] << (32 - s)); }}\n";
        private const string STRIDES = """
            #ifdef VULKAN
            layout(std430, set = 2, binding = 0) readonly buffer VertexFetch {
                int vbStride[16];
                int vbBase[16];
            };
            #else
            uniform int vbStride[16];
            uniform int vbBase[16];
            #endif

            """;
        private const string FLAT = "flat ";
        private const string VERTEX_OUTPUT = "layout(location = {0}) {1}out vec4 v{2};\n";
        private const string PIXEL_INPUT = "layout(location = {0}) {1}in vec4 v{2};\n";
        private const string PIXEL_OUTPUT = "layout(location = {0}) out vec4 o{1};\n";
        private const string ALPHA_PARAMS = """
            #ifdef VULKAN
            layout(std140, set = 2, binding = 1) uniform AlphaTest {
                int alphaFunc;
                float alphaRef;
            };
            #else
            uniform int alphaFunc;
            uniform float alphaRef;
            #endif

            """;
        private const string MAIN = "\nvoid main() {\n";
        private const string REGISTERS = "    ivec4 R[128];\n    ivec4 PV = ivec4(0); int PS = 0;\n    bool act = true;\n";
        private const string MASK_STACK = "    bool stk[16]; int sp = 0;\n";
        private const string PREDICATE_INIT = "    bool pred = false;\n";
        private const string ADDRESS_INIT = "    ivec4 AR = ivec4(0); int AL = 0;\n";
        private const string GRADIENT_INIT = "    vec4 gradH = vec4(0.0), gradV = vec4(0.0);\n";
        private const string VERTEX_INIT = """
            #ifdef VULKAN
                gl_PointSize = 1.0;
            #endif
                R[0] = ivec4(BOOM_VERTEX, 0, 0, BOOM_INSTANCE);

            """;
        private const string VARYING_INIT = "    R[{0}] = floatBitsToInt(v{1});\n";
        private const string DEFAULT_INIT = "    R[{0}] = floatBitsToInt(vec4({1}));\n";
        private const string COORD_INIT = "    R[{0}] = floatBitsToInt(gl_FragCoord);\n";
        private const string DOUBLE_COORD_INIT = "    R[{0}] = floatBitsToInt(gl_FragCoord * vec4(0.5, 0.5, 1.0, 1.0));\n";
        private const string FACE_BITS = "gl_FrontFacing ? -1 : 0";
        private const string FACE_FLOAT = "floatBitsToInt(gl_FrontFacing ? 1.0 : -1.0)";
        private const string FACE_INIT = "    R[{0}].{1} = {2};\n";
        private const string VIEW_TRANSFORM = """
                gl_Position.x = gl_Position.x * intBitsToFloat(vbStride[15]) + gl_Position.w * intBitsToFloat(vbBase[15]);

            """;
        private const string VULKAN_DEPTH = """
            #ifdef VULKAN
                gl_Position.z = (gl_Position.z + gl_Position.w) * 0.5;
            #endif

            """;
        private const string MAIN_END = "}\n";
        private const string GLSL_BUILTINS = """
                float mul_nonieee(float a, float b) {
                    const uint magnitudeMask = 0x7FFFFFFFu;
                    bool zeroA = (floatBitsToUint(a) & magnitudeMask) == 0u;
                    bool zeroB = (floatBitsToUint(b) & magnitudeMask) == 0u;
                    return (zeroA || zeroB) ? 0.0 : a * b;
                }
                float recip_ff(float a) { return a == 0.0 ? 3.402823466e+38 : 1.0 / a; }
                float rsq_ff(float a) { return a == 0.0 ? 3.402823466e+38 : inversesqrt(a); }
                int mulhi_i(int a, int b) { int hi, lo; imulExtended(a, b, hi, lo); return hi; }
                int mulhi_u(uint a, uint b) { uint hi, lo; umulExtended(a, b, hi, lo); return int(hi); }
                uint swap32(uint v) { return (v >> 24) | ((v >> 8) & 0xFF00u) | ((v << 8) & 0xFF0000u) | (v << 24); }
                uint swap16(uint v) { return ((v >> 8) & 0x00FF00FFu) | ((v << 8) & 0xFF00FF00u); }

                """;

        private const string GLSL_CUBE = """
                    // CUBE: returns (t, s, 2*major, face) like the hardware; cube_dir turns (s', t', face) back into a direction.
                    vec4 cube_face(vec3 d) {
                        vec3 a = abs(d);
                        if (a.x >= a.y && a.x >= a.z) return d.x >= 0.0 ? vec4(-d.y, -d.z, 2.0 * a.x, 0.0) : vec4(-d.y, d.z, 2.0 * a.x, 1.0);
                        if (a.y >= a.z) return d.y >= 0.0 ? vec4(d.z, d.x, 2.0 * a.y, 2.0) : vec4(-d.z, d.x, 2.0 * a.y, 3.0);
                        return d.z >= 0.0 ? vec4(-d.y, d.x, 2.0 * a.z, 4.0) : vec4(-d.y, -d.x, 2.0 * a.z, 5.0);
                    }
                    vec3 cube_dir(vec3 c) {
                        float s = c.x * 2.0 - 3.0, t = c.y * 2.0 - 3.0; int f = int(round(c.z));
                        if (f == 0) return vec3(1.0, -t, -s);
                        if (f == 1) return vec3(-1.0, -t, s);
                        if (f == 2) return vec3(s, 1.0, t);
                        if (f == 3) return vec3(s, -1.0, -t);
                        if (f == 4) return vec3(s, -t, 1.0);
                        return vec3(-s, -t, -1.0);
                    }

                    """;

        private const string GLSL_ALPHA_TEST = """
                    bool alpha_test(float a) {
                        switch (alphaFunc) {
                            case 0: return false; case 1: return a < alphaRef; case 2: return a == alphaRef; case 3: return a <= alphaRef;
                            case 4: return a > alphaRef; case 5: return a != alphaRef; case 6: return a >= alphaRef; default: return true;
                        }
                    }

                    """;
    }
}
