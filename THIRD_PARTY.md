# Third-party components and source provenance

## Launcher and runtimes

- [ppy.SDL3-CS](https://www.nuget.org/packages/ppy.SDL3-CS/2026.1002.1)
  2026.1002.1, copyright 2024 ppy Pty Ltd, MIT. The NuGet package identifies
  [this source revision](https://github.com/ppy/SDL3-CS/tree/442a5a2346600f574f654e95a12d6bf4305a4732).
  Its native SDL3 libraries are covered by the [SDL zlib license](https://github.com/libsdl-org/SDL/blob/main/LICENSE.txt).
- [Rubik](src/Boom.Launcher/Fonts/OFL.txt), copyright 2015 The Rubik Project
  Authors, SIL Open Font License 1.1. The repository includes rasterized
  glyphs, their spacing metrics and the license. See [rebuilding the font](docs/building.md#development-checks).
- .NET 11 SDK and runtime, [Microsoft and contributors](https://github.com/dotnet/runtime/blob/main/LICENSE.TXT).
  The optional ReadyToRun step uses the matching Microsoft Crossgen2 package.

The optional native 3DS and Wii U backends use the Vulkan loader and [Shaderc](https://github.com/google/shaderc)
from a locally installed Vulkan SDK. Their build scripts copy the SDK's
shared Shaderc library into the local output directory. The repository
and launcher packages do not include these SDK files.

## Title library

[Boom.Titles](src/Boom.Titles) adapts the title readers, software renderer,
camera, layout and audio code from [BoomTrilogyRemake](https://github.com/YuutaTsubasa/BoomTrilogyRemake)
(local revision `42eadfd`). The Bink helper scripts share that origin.
The library now uses this project's bit helpers and PICA texture decoder.
The previous bit helper from [FreeRidersRemake](https://github.com/YuutaTsubasa/FreeRidersRemake)
(revision `d037c79`) is no longer included.

## External media tools

- For Rise of Lyric, [FFmpeg](https://ffmpeg.org/legal.html) runs as a
  separate local program for audio and some texture formats. Its licensing
  depends on the selected build. No FFmpeg binary is tracked here.
- The [Bink helper](tools/bink-video) uses a
  pinned [mobipeg revision](https://github.com/quatric/mobipeg/tree/9be301440827cbb297bc99a5cebdfa1011df648a).
  Its [Bink 2 decoder](https://github.com/quatric/mobipeg/blob/9be301440827cbb297bc99a5cebdfa1011df648a/libavcodec/bink2dec.c)
  credits quatric and Kostya Shishkov (NihAV) and declares AGPL-3.0-or-later.
  The decoder tables also credit Simon Berda and contributors.
  [Setup](tools/setup-bink.ps1) downloads
  source into the ignored work directory and builds a separate local
  executable. It can fetch a checksum-verified MSYS2 Make package when needed.
  The launcher-only packaging script excludes the decoder and FFmpeg.

## Included notices

### MIT notice for ppy.SDL3-CS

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
