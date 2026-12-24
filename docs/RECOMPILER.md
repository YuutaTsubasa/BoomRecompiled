# How the recompiler works

Target: 3DS ARM11 (ARMv6K, ARM + Thumb-1, VFPv2) userland code (`code.bin` from ExeFS).
Output: C# source that runs against `Boom.Ctr.Runtime` (CPU state, guest memory, HLE kernel and services).

## Pipeline

1. `Boom.Formats` reads the card image, decompresses `.code` (BLZ) and gives the text / ro / data
   segments with their load addresses (from the ExHeader).
2. `ArmLifter` and `ThumbLifter` decode individual instructions. Each result contains
   - `Code`: C# statements for its side effects (register, flag and memory updates),
   - `Flow`: what happens to control flow (next, jump, call, indirect jump/call, return, svc, undefined),
   - `Target`: the static branch target (bit 0 set = Thumb),
   - `Cond`: ARM condition code (14 = always).
   The same lifter drives discovery and code generation, so they cannot disagree.
3. `ArmDiscovery` does recursive descent from the entry point and from code pointers
   found in the ro / data segments and in literal pools. Every `BL`/`BLX` target becomes a function.
   A branch to another function's entry is a tail call. Code reachable from two entries
   can appear in both generated functions.
4. `ArmEmitter` writes C# methods for the discovered functions.
   - each instruction that is a branch target gets a label; branches inside the function are `goto`,
   - conditional instructions are wrapped in `if (cond) { ... }`,
   - calls are direct method calls (`F_00105704(c);`), returns are `return;`,
   - indirect jumps / calls go through `Dispatch`, a generated table of all function entries.
     An address that is not in the table stops the game with a message and is written to
     `missing.txt`. See the [local build guide](building.md#shattered-crystal-or-fire--ice)
     for how to add verified entries to `seeds.txt` before scanning again.
5. The .NET SDK builds the generated project with a reference to the runtime.
   A [ReadyToRun cache](building.md#optional-startup-cache) is optional on Windows x64.

## Guest memory

One 4 GiB reservation on the host; guest address `a` is host address `base + a`.
Pages are committed when the HLE kernel maps them (code, heap, linear heap, TLS, shared memory).
Loads and stores are plain unaligned pointer accesses (the 3DS runs with unaligned access enabled).

## Generated code is game data

Everything under `__work__/` (decompressed code, generated C#, logs) comes from the game and is
ignored by Git. Only the tools that produce it are in the repository.
