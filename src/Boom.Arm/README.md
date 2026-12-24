# ARMv6K and Thumb translation

`CodeImage` contains text, read-only data and writable data. Only loads of known literals entirely within the image and starting in text are folded. ARM reads PC as instruction address plus eight, with another word for register-specified shifts. Thumb reads PC as address plus four and aligns it only for encodings that require alignment.

The low bit of a function entry selects Thumb mode. Discovery keeps both interpretations of overlapping bytes and records conflicts. The emitter orders instructions by their untagged address. Branches within the same body use labels. Calls and transfers outside the body use separate functions or runtime dispatch.

## Discovery

- Calls start new functions. A fall-through path is visited before pending branches. ADR can provide an additional function address if the target decodes as an unconditional ARM entry.
- Computed calls can set LR explicitly with a PC-relative addition and later adjust it. A link-writing instruction supersedes the earlier value. On a nonstandard return, the generated code checks for an outer frame waiting for that address before dispatching the continuation.
- ARM switch tables can contain signed offsets from a calculated base. The Thumb switch recognizer follows a bounded compare, a byte or halfword load, an index shift and a PC addition.
- Looking beyond unconditional returns for extra functions is opt-in because it can mistake Thumb data for ARM and stall boot. Keep it off for normal play.
- Thumb varargs functions can pop the return address into a low register, adjust the stack and return through that register.

## Floating point

VFPv2 has 16 double or 32 single registers. Short-vector operations step by the FPSCR stride and wrap within a bank of four doubles or eight singles. A source in the first bank stays scalar.

## Regression checks

Use synthetic little-endian instruction words to compare the lifted data and emitted code across revisions. Include all Thumb halfwords, both BL and BLX suffixes, conditional branches, PC-relative literals, and hand-written LR updates. Generated files stay local.
