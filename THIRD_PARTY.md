# Third-party components and source provenance

## Launcher and runtimes

The launcher reads optional heading fonts and secondary screen artwork from
the player's own imports. Release packages do not include these game assets.
Thanks to [@CEOofBoomSonic](https://x.com/CEOofBoomSonic) for suggesting
these Settings improvements. Thanks to
[@arielxhxrdfg](https://github.com/arielxhxrdfg) for documenting visual
and companion issues in *Rise of Lyric* and single-screen layout issues in
*Shattered Crystal* with screenshots.
Thanks to [@AtlasRevv](https://github.com/AtlasRevv) for the *Fire & Ice* HUD
and WUA reports and [@jaksonic06-rgb](https://github.com/jaksonic06-rgb) for
suggesting custom model imports.
Thanks to [@marco14qm-byte](https://github.com/marco14qm-byte) for requesting
direct game imports on Android, [@AtlasRevv](https://github.com/AtlasRevv)
for the character switching crash report in *Fire & Ice*, and
[@arielxhxrdfg](https://github.com/arielxhxrdfg) for documenting the Lyric's
Tomb tube launch and the digging map issue in *Shattered Crystal*.

- [SharpCompress](https://github.com/adamhathcock/sharpcompress) 0.50.12, MIT,
  reads 7z title music mods in the desktop launcher.

- [ZstdSharp.Port](https://github.com/oleg-st/ZstdSharp) 0.9.1, MIT, decompresses
  Zstandard blocks. The managed WUA reader implements the
  [ZArchive format](https://github.com/Exzap/ZArchive).

- [ppy.SDL3-CS](https://www.nuget.org/packages/ppy.SDL3-CS/2026.1002.1)
  2026.1002.1, copyright 2024 ppy Pty Ltd, MIT. The NuGet package identifies
  [this source revision](https://github.com/ppy/SDL3-CS/tree/442a5a2346600f574f654e95a12d6bf4305a4732).
  Its native SDL3 libraries are covered by the [SDL zlib license](https://github.com/libsdl-org/SDL/blob/main/LICENSE.txt).
- [Rubik](src/Boom.Launcher/Fonts/OFL.txt), copyright 2015 The Rubik Project
  Authors, SIL Open Font License 1.1. The repository includes rasterized
  glyphs, their spacing metrics and the license. See [rebuilding the font](docs/building.md#development-checks).
- .NET 11 SDK and runtime, [Microsoft and contributors](https://github.com/dotnet/runtime/blob/main/LICENSE.TXT).
  The optional ReadyToRun step uses the matching Microsoft Crossgen2 package.

Self-contained desktop previews bundle the .NET 11 runtime and the
[Roslyn C# compiler](https://github.com/dotnet/roslyn/blob/main/License.txt)
from the build SDK on Windows and macOS. Linux and mobile previews use the portable
Microsoft.CodeAnalysis.CSharp 5.12.0 package from NuGet to avoid loading
Windows-native SDK images. Both use the MIT license, copyright .NET Foundation
and Contributors. See `notices/dotnet/LICENSE.TXT` for the shared license
and `notices/dotnet/THIRD-PARTY-NOTICES.TXT` for the runtime notices.

Windows x64 previews with a `Vulkan` folder include the 3DS and Wii U
backends and the unmodified [Shaderc](https://github.com/google/shaderc/tree/v2026.4)
shared library from Vulkan SDK 1.4.363.0. See `Vulkan/NOTICES.txt` in the
preview for Shaderc, glslang, SPIRV-Tools, SPIRV-Headers and Vulkan-Headers
licenses. The Vulkan loader comes from the graphics driver. Source builds
use a locally installed Vulkan SDK. No SDK binaries are checked into Git.

Apple Silicon previews include [MoltenVK 1.4.2](https://github.com/KhronosGroup/MoltenVK/tree/v1.4.2)
with a relative install name and a new ad hoc signature. Both renderers
share a [glslang 16.1.0](https://github.com/KhronosGroup/glslang/tree/16.1.0)
library built from the GLSL front end, SPIR-V generator and C API.
The [staging script](scripts/stage-macos-vulkan.sh) verifies the inputs,
links against the [Vulkan-Headers](https://github.com/KhronosGroup/Vulkan-Headers)
API and collects the licenses in `Vulkan/NOTICES.txt`. Developer builds
with `tools/build-macos.sh` use local Homebrew installations.

The local Android developer build uses the Android native library and Java
classes from the same ppy.SDL3-CS package, plus Microsoft's
[.NET 11 Android arm64 runtime](https://www.nuget.org/packages/Microsoft.NETCore.App.Runtime.android-arm64/11.0.0).
Its license and notices are copied to `assets/notices/dotnet` in the local APK.
The native host uses the [.NET 11 hosting contract](https://github.com/dotnet/runtime/blob/v11.0.0/src/native/corehost/host_runtime_contract.h).
The Android NDK supplies Shaderc, glslang, SPIRV-Tools and the static C++
runtime for the local Vulkan modules. No NDK sources or binaries are checked in.

The local iOS developer build uses the SDL3 framework and the .NET iOS
workload. The [native build script](tools/build-ios-vulkan.sh) checks the
downloads for MoltenVK 1.4.2 and glslang 16.1.0. It embeds the dynamic
MoltenVK framework and links glslang into the game renderer frameworks.
Desktop previews contain no iOS frameworks.

## Title library

[Boom.Titles](src/Boom.Titles) adapts the title readers, software renderer,
camera, layout and audio code from [BoomTrilogyRemake](https://github.com/YuutaTsubasa/BoomTrilogyRemake)
(local revision `42eadfd`).
The library now uses this project's bit helpers and PICA texture decoder.
The previous bit helper from [FreeRidersRemake](https://github.com/YuutaTsubasa/FreeRidersRemake)
(revision `d037c79`) is no longer included.

Rise of Lyric title playback uses the original Bink and HCA routines in
the player's local build. No game code, game-derived cache or media files
are distributed with the launcher.

## Included notices

### MIT notice for ppy.SDL3-CS, ZstdSharp.Port and SharpCompress

Copyright (c) 2025 Adam Hathcock

Copyright (c) 2021 Oleg Stepanischev

Copyright (c) 2024 ppy Pty Ltd

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.

### SDL license

Copyright (C) 1997-2026 Sam Lantinga <slouken@libsdl.org>

This software is provided 'as-is', without any express or implied
warranty.  In no event will the authors be held liable for any damages
arising from the use of this software.

Permission is granted to anyone to use this software for any purpose,
including commercial applications, and to alter it and redistribute it
freely, subject to the following restrictions:

1. The origin of this software must not be misrepresented; you must not
   claim that you wrote the original software. If you use this software
   in a product, an acknowledgment in the product documentation would be
   appreciated but is not required.
2. Altered source versions must be plainly marked as such, and must not be
   misrepresented as being the original software.
3. This notice may not be removed or altered from any source distribution.
