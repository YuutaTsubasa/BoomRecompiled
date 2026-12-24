# Synthetic regression tests

From the repository root with the .NET 11 SDK, run

```sh
dotnet run --project tests/Boom.Tests -c Release
```

The runner prints each passing case and exits with a nonzero status on the
first failure. It uses the existing project dependencies. All inputs are
constructed in memory, so the tests run without a ROM, keys, game builds,
a display or an audio device.

- **Shaders** — exercise PICA varying locations, a GX2 instanced attribute,
  a texture fetch and shader resource bindings. The optional
  [compiler check](../docs/building.md#development-checks) also links the
  stages and validates SPIR-V using the Vulkan SDK.
- **ARM and Thumb** — discover a call across instruction sets, sample 65,536
  ARM conditional branch encodings, check instruction widths for all 65,536
  Thumb first halfwords with a fixed suffix, and verify signed branch targets
  and BL/BLX alignment.
- **PowerPC** — load a synthetic big-endian ELF, check the 16,384 aligned
  relative conditional branch displacements and exercise absolute, linked
  and indirect transfers.
- **CPU runtimes** — compare carry, borrow and signed overflow with wider
  arithmetic, then check shifts, floating-point register aliases and
  condition register updates.
- **Formats and display** — exercise bounded reads, overlapping BLZ copies,
  layout cycling and centering on square and ultrawide monitors.
- **Platform integration** — check overlapping 3DS and Wii U memory mappings,
  title and preload notifications, activation, disconnects and cancellation
  before the game connects. These tests need a 64-bit process and local pipes.

These checks cover selected translation and runtime behavior. Run actual
gameplay and rendering checks separately on the maintainer's desktop.
