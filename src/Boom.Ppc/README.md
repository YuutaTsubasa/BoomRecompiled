# Espresso instruction translation

`PpcLifter.Lift` decodes one 32-bit PowerPC instruction. Opcode constants use the assembly mnemonics. The primary opcode selects a group. Within each group, only the bits for the corresponding extended opcode participate in the match. In particular, the XO form reserves bit 10 for overflow enable.

The generated C# refers to general registers as `c.r0` through `c.r31`, floating-point registers as `c.f0` through `c.f31` and the second lane of each pair as `c.p0` through `c.p31`. Memory operations go through big-endian `M`. Single-precision writes, including `frsp`, can update both lanes.

## Control flow

`PpcLifted.Code` always executes. It can decrement the count register or update the link register even if a branch falls through. The emitter tests `Condition` only after that code. An absent condition means an unconditional transfer.

| Flow | Action |
| --- | --- |
| Next | Continue to the following word |
| Jump | Branch to a local label or leave through a tail call |
| Call | Call the target and continue |
| ImportCall | Invoke the imported function and return immediately for tail calls |
| IndirectJump | Check jump table labels before dispatching to `c.npc` |
| IndirectCall | Dispatch to `c.npc` and continue |
| Return | Return to the caller |
| Undefined | Throw the guest instruction error |

Primary function boundaries come from symbols. A call or an external jump into the middle of a function creates a secondary entry extending to its end. Targets outside all symbols extend to the next symbol or the end of code. Pointers inside a function become jump table labels. A computed branch can also lead into a series of plain, unconditional branches, one per table slot.

## Emission

Each function chunk has a separate class to stay below CLR method-count limits. Global static imports let the classes call one another directly. Register save and restore helpers leave the profiler's current function unchanged.

Keep generated files local. For regression testing, compare the lifted fields and emitted files against a previous build with identical synthetic instructions. Include link and non-link imports, jump tables, register zero operands, and both values of the record bit.
