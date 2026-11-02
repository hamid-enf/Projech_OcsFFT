# Cortex-M7 portable objects — bounded evidence only

This probe uses a pinned Zig/Clang cross compiler to compile **ten portable ENF
C files** to unlinked Cortex-M7 hard-float ELF objects. It checks the ARM ELF
attributes and measures `sizeof(ENF_Device)` against the pre-packing header in
Git revision `4965fd1` using object symbol sizes. The added packed scratch is
also measured independently. A compilable negative control adds one element
and must trip the named ABI assertion even when alignment hides the change in
the whole struct size.

**Not a production firmware build:** no linker, CubeIDE/ARM GCC, actual HAL,
lwIP, C library implementation, FFTA engine, executable, flash, device,
measured stack, full memory map, CPU cost or throughput is tested. A tiny
probe-only `string.h` supplies declarations, not implementations. `gnu11` is
used deliberately: an exploratory Clang `-std=c99 -Werror` run rejected a
repeated forward typedef that was already present in `4965fd1`; this is not
an ARM GCC or Cube failure verdict. The exact GNU dialect/options of the user's
production project must be verified separately. An ABI `sizeof` or spare RAM
on paper is not proof that the full firmware fits or that DMA/cache are safe.

## Reproduce on Linux x86-64

`git`, Python 3 and `readelf` are required; the Git object `4965fd1` must be
available. The following downloads the third-party PyPI `ziglang` wheel into
scratch, not the repository. This specific wheel and binary were not verified
against an independent upstream signature. Check the wheel hash before using
it; the digest below applies to the `0.13.0` x86-64 manylinux/musllinux wheel:

```sh
P="$HOME/sessionwork/zig-cc-013"
T="$HOME/.cache/ocsfft-lab-tools/zig-013"
mkdir -p "$P"
python3 -m pip download --no-deps ziglang==0.13.0 --dest "$P"
sha256sum "$P"/*.whl
# expected: 3ce0c9f16547e5d61b32e0d226926e9a2552ef4b91fccf7ab5ea1a623a77824b
python3 -m pip install --no-deps --no-index --find-links "$P" --target "$T" ziglang==0.13.0
Z="$T/ziglang/zig"
python3 tools/AdcArmObjectProbe/run_linux.py --zig "$Z" \
  --out "$HOME/sessionwork/adc-arm-object-fresh"
python3 tools/AdcArmObjectProbe/run_mutations.py --zig "$Z" \
  --control "$HOME/sessionwork/adc-arm-object-fresh" \
  --out "$HOME/sessionwork/adc-arm-object-mutants-fresh"
```

Use new output paths each time. The control checks the relevant checkout
sources before/after and records the old header and compiler hashes; the mutation rebuilds
all ten objects and requires a specific size assertion, not a setup or
compiler failure. The output manifest is scratch and is not committed. For
project status and the observed ARM-ABI numbers see
[`docs/ADC_START_PACKING_2026-11-02.md`](../../docs/ADC_START_PACKING_2026-11-02.md).
