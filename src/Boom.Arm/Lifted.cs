namespace Boom.Arm;

public enum Flow
{
    Next,
    Jump,
    Call,
    IndirectJump,
    IndirectCall,
    Return,
    Undefined,
}

public readonly record struct Lifted(
    uint Address,
    int Size,
    bool Thumb,
    int Cond,
    string Code,
    Flow Flow,
    uint Target = 0,
    string? Note = null)
{
    public const int ALWAYS = 14;
    public uint NextAddress => Address + (uint)Size;
    public bool IsConditional => Cond != ALWAYS;
}
