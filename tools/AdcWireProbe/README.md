# Negotiated ADC RAW wire parser — synthetic tests

This probe compiles **the actual Transport assembly** afresh with Linux/.NET
Framework reference assemblies and tests its parser using an independent
bit-by-bit writer. It is not a Windows/WPF build, an ARM firmware build, a
real device test or a throughput benchmark.

The candidate v1 stream uses the previously unassigned three-bit format `7`.
Its data chunk body is `[version=1 u8][wire bits u8][real sample count u16
LE][offset-binary codes, least-significant bits first]`. Payload length must
be exact and unused high padding bits zero. `10/12/14` are the requested RAW
ADC widths; a whole-datagram `16` escape preserves every original I16 bit if a
source sample is not aligned. This escape is not the legacy signed-I16 wire.
The payload for 8 and 16 bit *normal* acquisitions remains the legacy I8/I16.
This format is enabled for a SID only through an internal per-session guard;
`Reset()` removes the permission. An opt-in START now negotiates the capability
for one SID and arms the sender/parser; the ordinary empty START remains legacy.
The experimental Scope option is off by default. An old session cannot opt in
accidentally; see [`AdcHandshakeProbe`](../AdcHandshakeProbe/README.md).

Every expected selected channel must appear once, with the same count and
width. A bad packet — including any mixed control chunk — is discarded
atomically; it must not advance the sequence ledger. `PackedSampleCount`
provides the exact grid advance rather than calculating it from rounded byte
length. The probe also verifies a caller cannot supply a received length
larger than the byte buffer without being rejected safely.

```sh
T="$HOME/.cache/ocsfft-lab-tools"
export LD_LIBRARY_PATH="$T/openssl/lib" DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1
python3 tools/AdcWireProbe/run_linux.py \
  --dotnet "$T/sdk/dotnet" --csc "$T/sdk/sdk/3.1.102/Roslyn/bincore/csc.dll" \
  --refs "$T/refs/v4.7.2" --out "$HOME/sessionwork/wire-fresh"
python3 tools/AdcWireProbe/run_mutations.py \
  --dotnet "$T/sdk/dotnet" --csc "$T/sdk/sdk/3.1.102/Roslyn/bincore/csc.dll" \
  --control "$HOME/sessionwork/wire-fresh" --out "$HOME/sessionwork/wire-mutants-fresh"
```

Output directories must be new and outside the checkout. The control hashes
all relevant C# inputs before/after the compile and tests; the mutation runner
requires a matching successful control, compiles each changed Transport DLL
outside the checkout and requires a **named** assertion failure, never a
build/setup failure. Before implementation the probe exposed the invalid
length exception and missing parser guard; its final result and mutations
must be reported from the actual run, not assumed. Synthetic handshake, firmware
TX and old/new endpoint tests exist separately; real ADC acquisition, loss,
STOP/restart, CPU/network budgets and hardware acceptance remain unproven.

## Portable firmware → product parser

```sh
python3 tools/AdcWireProbe/run_firmware.py \
  --dotnet "$T/sdk/dotnet" --csc "$T/sdk/sdk/3.1.102/Roslyn/bincore/csc.dll" \
  --refs "$T/refs/v4.7.2" --out "$HOME/sessionwork/wire-fw-fresh"
python3 tools/AdcWireProbe/run_firmware_mutations.py \
  --control "$HOME/sessionwork/wire-fw-fresh" --out "$HOME/sessionwork/wire-fw-mutants"
```

The firmware sender is the **actual portable C**, with mocked engine and TX.
It snapshots each channel's values once into a 1472-byte device-state
scratch area, sizes packets for the worst-case 16-bit escape, and sends the
selected width only when every value is exactly representable. An unaligned
value or injected helper failure uses the same snapshot for a lossless
16-bit escape; it must not reread the live DMA source. Live TX backpressure
holds the cursor and sequence; flush failure uses the existing explicit
shared-grid drop/overflow accounting. Tail, MTU, mask, counts, timestamps,
sequence and both backpressure cases are checked by a bit-by-bit C reader.
A GNU linker wrapper forces one codec failure only in the host test. The
normal and ASan/UBSan executables must generate identical binary fixtures;
36 synthetic sessions from **the actual sender** are then decoded by the
fresh product Transport parser and compared sample-by-sample. Mutation and
same-source/fixture hashes are recorded in the scratch outputs. There is no
ARM link/map-size measurement, MCU timing, real network or hardware proof.
