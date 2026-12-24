namespace Boom.Ppc;

public enum PpcFlow
{
    Next,
    Jump,
    Call,
    ImportCall,
    IndirectJump,
    IndirectCall,
    Return,
    Undefined,
}

public readonly record struct PpcLifted(
    uint Address,
    uint Word,
    string Code,
    PpcFlow Flow = PpcFlow.Next,
    uint Target = 0,
    string? Condition = null,
    string? Import = null,
    string? Note = null)
{
    internal const uint INSTRUCTION_SIZE = 4;

    public uint Next => Address + INSTRUCTION_SIZE;
}
