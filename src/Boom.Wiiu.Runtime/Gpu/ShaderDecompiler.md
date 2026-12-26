# Latte shader translation

The translator converts R600/R700 instruction pairs into GLSL 4.50 and records the bindings used by each stage. The input pair includes vertex and pixel microcode, the first 0xD0 bytes of vertex registers and 0xA4 bytes of pixel registers as host words, fetch attributes, and up to 18 texture shapes per stage.

General registers contain raw bits in GLSL `ivec4` values. Uniform blocks and register buffers are byte-swapped on upload. Vertex buffers remain in guest byte order until each attribute is fetched. A texture clause can also fetch a uniform block from resource 128 plus its bank index, with offsets in bytes.

Control flow uses an active-lane mask. A clause guarded by that mask can fall through a guest jump. ALU groups evaluate all four vector channels and the optional scalar unit before committing register writes, then update the previous vector and scalar results. DOT4, CUBE and MAX4 share one computation across the group. The first source of the CUBE slots encodes the direction as Z, Z, X, Y.

To check a change, compare generated GLSL and both stages' resource lists on synthetic shader pairs. Include vector and scalar operations, predicated updates, texture dimensionality, fetch formats, vertex-to-pixel semantic mapping, and color and depth exports.

## OpenGL program cache

Rise of Lyric stores linked OpenGL programs locally under `__work__/rol/gl-programs` beside the executable when the driver supports program binaries. Keep this game-derived directory private. Each driver and GPU has its own directory. The exact translated vertex and fragment sources, including any debugging override, identify a program.

On subsequent launches the renderer restores at most one program per frame during startup, up to 160 programs or 12 MiB. It loads other entries on demand. Each driver directory stops accepting new writes at 256 MiB. Missing, corrupted or rejected entries fall back to normal compilation and linking before the draw. With the game closed, removing the cache has no effect on saves.

To measure the change, compare a scene's first 3D frame on consecutive launches. Keep the renderer, driver and save fixed. The GPU log counts eager restores under present time and on-demand restores under compile time. A driver can keep a separate shader cache, so an empty application cache does not guarantee a cold driver.

## First-use OpenGL effects

With program binaries and `GL_ARB_parallel_shader_compile`, a draw can also
prepare a related effect before it becomes visible. This works with an empty
disk cache. It uses the US GFD loader's pixel-program copy as a hint to the
location of a shader in the game's already loaded archive. The GPU thread
checks that the original code still matches before examining up to 512 GFD
headers within 512 KiB on either side.

The search is limited to costly mesh and single-input passes. It pairs the
current vertex stage, fetch layout and texture dimensions with the nearest
pixel variant of similar length whose register interface matches. Only the
register allocation word can differ. All speculative translations stay in
memory. A real draw must independently produce the same translated program
key and the link must succeed before the renderer can use or save it.

The queue holds at most 32 candidates and 24 speculative programs. The GPU
thread leaves the driver's thread count unchanged. It submits at most one
prediction per frame and polls its completion before submitting another.
A submission taking over 8 ms disables further prediction for the session.
Shader dumps and checked guest memory disable prediction. Other renderers
retain their own paths.

The opening chase illustrates the limit. Its first 3D frame creates four
additional fetch layouts with `GX2InitFetchShaderEx` after the loading
thread has returned. Although the menu already holds the stage code, the
renderer still needs those layouts, the stage pairing and the texture
dimensions for an exact program. Compiling the separate stages during loading
would leave the expensive program link on that frame. This optimization
targets later variants of effects whose first draw supplied these inputs.

Compare the same scene with independent empty application caches and the
same driver conditions. Look for `[gpu] matched a prelinked effect` near
the first draw of a variant. Match the effect across runs, since loading
times can shift frame numbers. The first use of a shader family, unpredicted
variants and unfinished links can still stall. The renderer never skips a
draw to hide a wait.
