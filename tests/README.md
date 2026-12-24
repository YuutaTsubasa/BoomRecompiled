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
- **GPU shutdown** — stop the 3DS queue with a command in progress. Verify
  that nested work completes, a failing command releases its caller, duplicate
  presents coalesce, and submissions after shutdown return without running.

## Offscreen draws

These optional local tests exercise both guest shader generators on a GPU.
They use a two-by-two RGBA texture, one oversized triangle and an asymmetric
scissor rectangle. Each runner checks all 3,072 pixels, including the clear
border and the discarded lower-right quadrant. Alpha 128 must pass and
127 must fail. A mismatch reports the first failing pixel and exits nonzero.

Run from the repository root with the .NET 11 SDK, `glslangValidator` and
`spirv-val` on PATH. The readback options run independently of the normal
suite so they work without guest memory support. They run the specified local executable
once per shader pair in a fresh temporary directory. Only use the executable
you built. No ROM, game assembly, window or audio device is needed.

### Vulkan

Use a Vulkan 1.0 driver, Vulkan headers and loader, and a C11 compiler.
In an x64 Visual Studio developer PowerShell with the Vulkan SDK installed, run

```powershell
New-Item -ItemType Directory -Force __work__/gpu-tests
cl /std:c11 /D_CRT_SECURE_NO_WARNINGS /I"$env:VULKAN_SDK\Include" tests/vulkan/readback.c /Fo:__work__/gpu-tests/readback.obj /Fe:__work__/gpu-tests/readback.exe /link /LIBPATH:"$env:VULKAN_SDK\Lib" vulkan-1.lib
dotnet run --project tests/Boom.Tests -c Release -- --vulkan-readback __work__/gpu-tests/readback.exe
```

On Linux with the Vulkan development package installed, run

```sh
mkdir -p __work__/gpu-tests
cc -std=c11 -Wall -Wextra tests/vulkan/readback.c -lvulkan -o __work__/gpu-tests/readback
dotnet run --project tests/Boom.Tests -c Release -- --vulkan-readback __work__/gpu-tests/readback
```

### Metal

On an Apple Silicon Mac with Swift and `spirv-cross` on PATH, run

```sh
mkdir -p __work__/gpu-tests
xcrun swiftc tests/metal/Readback.swift -o __work__/gpu-tests/readback-metal
dotnet run --project tests/Boom.Tests -c Release -- --metal-readback __work__/gpu-tests/readback-metal
```

The harness flips vertex Y during translation to Metal so the texture
orientation matches the positive-height Vulkan viewport. This test uses
the synthetic shader interfaces only. It does not launch any games.

These checks cover selected translation and runtime behavior. Run actual
gameplay and rendering checks separately on the maintainer's desktop.
