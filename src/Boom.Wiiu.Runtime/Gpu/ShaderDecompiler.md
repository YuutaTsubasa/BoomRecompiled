# Latte shader translation

The translator converts R600/R700 instruction pairs into GLSL 4.50 and records the bindings used by each stage. The input pair includes vertex and pixel microcode, the first 0xD0 bytes of vertex registers and 0xA4 bytes of pixel registers as host words, fetch attributes, and up to 18 texture shapes per stage.

General registers contain raw bits in GLSL `ivec4` values. Uniform blocks and register buffers are byte-swapped on upload. Vertex buffers remain in guest byte order until each attribute is fetched. A texture clause can also fetch a uniform block from resource 128 plus its bank index, with offsets in bytes.

Control flow uses an active-lane mask. A clause guarded by that mask can fall through a guest jump. ALU groups evaluate all four vector channels and the optional scalar unit before committing register writes, then update the previous vector and scalar results. DOT4, CUBE and MAX4 share one computation across the group. The first source of the CUBE slots encodes the direction as Z, Z, X, Y.

To check a change, compare generated GLSL and both stages' resource lists on synthetic shader pairs. Include vector and scalar operations, predicated updates, texture dimensionality, fetch formats, vertex-to-pixel semantic mapping, and color and depth exports.
