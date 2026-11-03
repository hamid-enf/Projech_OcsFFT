# Cortex-M7 portable objects — bounded evidence only

This probe uses a pinned Zig/Clang cross compiler to compile **ten portable ENF
C files** to unlinked Cortex-M7 hard-float ELF objects. It checks the ARM ELF
attributes and measures `sizeof(ENF_Device)` and `sizeof(ENF_Port)` against
pre-packing Git revision `4965fd1` and pre-interlock `ee12b34` using object
symbol sizes. The added packed scratch is measured independently. On this ABI,
R527 measures device **40056 → 41592** bytes from the pre-packing header,
scratch **1472**, and port **144 → 156** bytes. Direct R526→R527 comparison
is device **41560 → 41592** (+32) and port **156 → 156**. This includes the
per-pattern hardware-ownership flag and the prior appended freeze callback;
structure padding makes byte totals ABI-specific. A compilable negative control adds one scratch element
and must trip the named ABI assertion even when alignment hides the change in
the whole struct size. These are separate structures, not a total firmware RAM
budget; every port and firmware must be rebuilt for the appended callbacks.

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

## Actual H743 HAL headers and optional CRC adapter

The user's `projeh_ocs_fft_v0.21.zip` contains the real H743 HAL/CMSIS and
`Core/Inc`, but lacks the full lwIP middleware. With the same pinned `Z`, GCC,
Python and `readelf`, the additional probe verifies the ZIP's SHA-256, extracts
only those headers, and compiles the real `enf_stm32_port.c` to unlinked ARM
objects both with and without `ENF_CRC_HW`. The expected ZIP SHA-256 is
`032fb4d30ab2ee83a96dfc8261b0c5d2b7abf81a79ce462af6c1fb098c01bc87`. Its logged include trace must
contain the archive's HAL and the repository's **fake** lwIP header; `stdio`,
`string`, and `math` are also declaration-only test headers.

```sh
python3 tools/AdcArmObjectProbe/run_port_hal.py --zig "$Z" \
  --cube-zip projeh_ocs_fft_v0.21.zip \
  --out "$HOME/sessionwork/adc-port-hal-fresh"
```

Separately, the script runs the production optional CRC adapter against a
small fake HAL (normal and ASan/UBSan): configuration, two boot self-check
vectors, unaligned byte payloads, and software fallback on HAL failure or
either vector mismatch. Five compilable mutants must fail named behavioral
assertions. The fake uses a software CRC oracle, not the STM32 peripheral;
a passing fake cannot establish silicon behavior. This is not a CubeIDE/ARM
GCC build, link, production lwIP/libc build, board CRC test, map or speed test.
The existing self-check is performed at initialization, not a continuous
per-packet proof; verify board logs and results independently before enabling
the optional hardware path in production.
