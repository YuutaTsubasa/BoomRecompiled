# Project boundaries

Sonic Boom Recompiled is an independent fan project. SEGA, Nintendo and the
other rights holders have no affiliation with this project. The project
license covers only the original work identified in [LICENSE](LICENSE).
See [third-party notices](THIRD_PARTY.md) for separately sourced components.

## What belongs in Git

- Launcher, title readers, renderer, recompilers, compatibility layers,
  developer tools, tests and documentation.
- [Build profiles](config/games.json) for the tested US versions. They contain
  file sizes, identifiers, SHA-256 fingerprints and additional 3DS function
  addresses. The addresses tell the scanner where to look in a local input.
  They contain no instructions, byte sequences or disassembly.
- The Rubik font atlas, metrics and license, plus eight rectangles describing
  how to position parts of the Wii U title. The player supplies the images.

## What stays on your computer

Bring your own legitimately obtained game images and, where required, keys.
The project does not supply them or provide download links. Keep ROMs, keys,
original executables, extracted files, movies, music, textures, saves, traces
and private configuration out of Git, issues, workflow inputs and artifacts.
This includes generated C#, compiled game assemblies and startup caches.
Leave them under the ignored local directories described in the
[build guide](docs/building.md).

## Before pushing

Inspect the staged diff, run `python tools/check-source.py` and repeat with
`--ref <commit>` for each outgoing commit. The guard checks paths, modes,
file sizes, common content signatures and the pinned Rubik assets. It cannot
establish the origin of arbitrary text or replace manual review. A CI check
runs after upload, so always check locally first.

## Distribution

The GitHub workflow builds source tools and runs synthetic tests only. It
does not build games, package software or publish releases. Any future
release requires a separate decision by the maintainer and a local review
of the exact files, dependency licenses and required notices on the
maintainer's desktop. The local launcher packaging script has no upload step.
