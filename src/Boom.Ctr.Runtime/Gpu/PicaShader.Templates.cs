namespace Boom.Ctr.Gpu;

public static partial class PicaShader
{
    private const string START_SHADER = """

            void main() {
                vec4 v[16];
                for (int i = 0; i < 16; i++) v[i] = vtx[BOOM_VERTEX * 16 + i];
                vec4 r[16];
                vec4 o[16];
                for (int i = 0; i < 16; i++) { r[i] = vec4(0.0); o[i] = vec4(0.0, 0.0, 0.0, 1.0); }
                ivec2 a0 = ivec2(0);
                int aL = 0;
                bvec2 cc = bvec2(false);
                int sp = 0;
                int sFinal[8]; int sRet[8]; int sCount[8]; int sInc[8]; int sLoop[8];
                uint bools = misc.x;

            """;
    private const string ENTRY_PC = "    int pc = {0};\n";
    private const string DISPATCH = """
                for (int guard = 0; guard < 65536; guard++) {
                    if (sp > 0 && pc == sFinal[sp - 1]) {
                        aL += sInc[sp - 1];
                        if (sCount[sp - 1]-- == 0) { pc = sRet[sp - 1]; sp--; }
                        else pc = sLoop[sp - 1];
                        continue;
                    }
                    if (pc < 0) break;
                    switch (pc) {

            """;
    private const string CASE_LABEL = "        case {0}:\n";
    private const string NEXT_PC = "            pc = {0}; break;\n";
    private const string END_DISPATCH = """
                    default: pc = -1; break;
                    }
                }

            """;
    private const string COMPONENTS = "xyzw";
    private const string OUTPUT_COMPONENT = "o[{0}].{1}";
    private const string ZERO_FLOAT = "0.0";
    private const string UNIT_FLOAT = "1.0";
    private const string POSITION = "    vec4 pos = vec4({0}, {1}, {2}, {3});\n";
    private const string PROJECT = """
                // The top LCD is rotated. Its horizontal axis is clip Y.
                float shift = abs(pos.y) > pos.w / 3.0 ? sign(pos.y) * projection.y : 0.0;
                gl_Position = vec4(pos.x, pos.y * projection.x + shift * pos.w, -pos.z, pos.w);

            """;
    private const string COLOR = "    vColor = min(abs(vec4({0}, {1}, {2}, {3})), 1.0);\n";
    private const string TEX_COORDS = "    vTc01 = vec4({0}, {1}, {2}, {3});\n";
    private const string TEX_COORDS_EXTRA = "    vTc2 = vec4({0}, {1}, {2}, 0.0);\n";
    private const string QUATERNION = "    vQuat = vec4({0}, {1}, {2}, {3});\n";
    private const string VIEW = "    vView = vec4({0}, {1}, {2}, 0.0);\n";
    private const string FINISH = "}\n";
    private const string INPUT = "v[{0}]";
    private const string TEMPORARY = "r[{0}]";
    private const string CONSTANT = "c[{0}]";
    private const string RELATIVE_CONSTANT = "c[clamp({0} + {1}, 0, 95)]";
    private const string ADDRESS_X = "a0.x";
    private const string ADDRESS_Y = "a0.y";
    private const string LOOP_INDEX = "aL";
    private const string EMPTY = "";
    private const string SWIZZLE = "{0}.{1}";
    private const string NEGATE = "(-{0})";
    private const string X_COMPONENT = "x";
    private const string Y_COMPONENT = "y";
    private const string Z_COMPONENT = "z";
    private const string W_COMPONENT = "w";
    private const string OUTPUT = "o[{0}]";
    private const string TRUE = "true";
    private const string FALSE = "false";
    private const string EITHER = "(cc.x == {0} || cc.y == {1})";
    private const string BOTH = "(cc.x == {0} && cc.y == {1})";
    private const string TEST_X = "(cc.x == {0})";
    private const string TEST_Y = "(cc.y == {0})";
    private const string COMPARE_EQ = "{0} == {1}";
    private const string COMPARE_NE = "{0} != {1}";
    private const string COMPARE_LT = "{0} < {1}";
    private const string COMPARE_LE = "{0} <= {1}";
    private const string COMPARE_GT = "{0} > {1}";
    private const string COMPARE_GE = "{0} >= {1}";
    private const string DEFAULT_COUNT = "0";
    private const string PUSH = "            if (sp < 8) {{ sFinal[sp] = {0}; sRet[sp] = {1}; sCount[sp] = {2}; sInc[sp] = {3}; sLoop[sp] = {4}; sp++; }}\n";
    private const string RETURN = "            pc = -1; break;\n";
    private const string BREAK_LOOP = "            if ({0}) {{ while (sp > 0 && sLoop[sp - 1] == 0) sp--; if (sp > 0) {{ pc = sRet[sp - 1]; sp--; break; }} }}\n";
    private const string BOOLEAN_TEST = "((bools >> {0}u) & 1u) != 0u";
    private const string IF_BEGIN = "            if ({0}) {{\n";
    private const string CALL_TARGET = "                pc = {0}; break;\n            }}\n";
    private const string IF_ELSE = "                pc = {0};\n            }} else {{\n";
    private const string IF_END = "                pc = {0};\n            }}\n            break;\n";
    private const string INIT_LOOP = "            aL = ints[{0}].y;\n";
    private const string LOOP_COUNT = "ints[{0}].x";
    private const string LOOP_STEP = "ints[{0}].z";
    private const string NOT_EQUAL = "!=";
    private const string EQUAL = "==";
    private const string JUMP_TEST = "((bools >> {0}u) & 1u) {1} 0u";
    private const string JUMP = "            if ({0}) {{ pc = {1}; break; }}\n";
    private const string MULTIPLY_ADD = "({0} * {1} + {2})";
    private const string CHANNEL_X = "{0}.x";
    private const string CHANNEL_Y = "{0}.y";
    private const string SET_COMPARISON = "            cc = bvec2({0}, {1});\n";
    private const string ADD = "({0} + {1})";
    private const string DOT_XYZ = "vec4(dot({0}.xyz, {1}.xyz))";
    private const string DOT_XYZW = "vec4(picaDot4({0}, {1}))";
    private const string DOT_HOMOGENEOUS = "vec4(picaDot4(vec4({0}.xyz, 1.0), {1}))";
    private const string DISTANCE = "vec4(1.0, {0}.y * {1}.y, {2}.z, {3}.w)";
    private const string EXPONENT = "vec4(exp2({0}.x))";
    private const string LOGARITHM = "vec4(log2({0}.x))";
    private const string LIGHTING = "vec4(max({0}.x, 0.0), clamp({1}.y, -127.9961, 127.9961), 0.0, max({2}.w, 0.0))";
    private const string MULTIPLY = "({0} * {1})";
    private const string GREATER_EQUAL = "vec4(greaterThanEqual({0}, {1}))";
    private const string LESS_THAN = "vec4(lessThan({0}, {1}))";
    private const string FLOOR = "floor({0})";
    private const string MAXIMUM = "mix({0}, {1}, greaterThan({2}, {3}))";
    private const string MINIMUM = "mix({0}, {1}, lessThan({2}, {3}))";
    private const string RECIPROCAL = "vec4(1.0 / {0}.x)";
    private const string RECIPROCAL_ROOT = "vec4(inversesqrt({0}.x))";
    private const string SET_ADDRESS_X = "            a0.x = int({0}.x);\n";
    private const string SET_ADDRESS_Y = "            a0.y = int({0}.y);\n";
    private const string SET_LIGHT_FLAGS = "            cc = bvec2({0}.x > 0.0, {1}.w > 0.0);\n";
    private const string UNSUPPORTED = "            // unsupported opcode 0x{0:X2}\n";
    private const string ASSIGN = "            {0}.{1} = ({2}).{3};\n";
}
