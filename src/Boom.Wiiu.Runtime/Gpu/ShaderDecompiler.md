# Latte shader translation

The translator converts R600/R700 instruction pairs into GLSL 4.50 and records the bindings used by each stage. The input pair includes vertex and pixel microcode, the first 0xD0 bytes of vertex registers and 0xA4 bytes of pixel registers as host words, fetch attributes, and up to 18 texture shapes per stage.

General registers contain raw bits in GLSL `ivec4` values. Uniform blocks and register buffers are byte-swapped on upload. Vertex buffers remain in guest byte order until each attribute is fetched. A texture clause can also fetch a uniform block from resource 128 plus its bank index, with offsets in bytes.

Control flow uses an active-lane mask. A clause guarded by that mask can fall through a guest jump. ALU groups evaluate all four vector channels and the optional scalar unit before committing register writes, then update the previous vector and scalar results. DOT4, CUBE and MAX4 share one computation across the group. The first source of the CUBE slots encodes the direction as Z, Z, X, Y.

To check a change, compare generated GLSL and both stages' resource lists on synthetic shader pairs. Include vector and scalar operations, predicated updates, texture dimensionality, fetch formats, vertex-to-pixel semantic mapping, and color and depth exports.

## OpenGL program cache

Rise of Lyric stores linked OpenGL programs locally under `__work__/rol/gl-programs` beside the executable when the driver supports program binaries. Keep this game-derived directory private. Each driver and GPU has its own directory. The exact translated vertex and fragment sources, including any debugging override, identify a program.

On subsequent launches the renderer restores at most one program per frame during startup, up to 160 programs or 12 MiB. It loads other entries on demand. Each driver directory stops accepting new writes at 256 MiB. Missing, corrupted or rejected entries fall back to normal compilation and linking before the draw. New shader combinations still incur that cost on first use. With the game closed, removing the cache has no effect on saves.

To measure the change, compare a scene's first 3D frame on consecutive launches. Keep the renderer, driver and save fixed. The GPU log counts eager restores under present time and on-demand restores under compile time. A driver can keep a separate shader cache, so an empty application cache does not guarantee a cold driver.
