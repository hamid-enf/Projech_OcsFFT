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

## Cross-wrap regression and bounded evidence

Before the 64-bit changes, a fake engine just below `UINT32_MAX` reproduced a
real source-level failure in **both** legacy and packed batches: 600 samples
were sent by the non-wrap control, but crossing the boundary sent zero and
reported zero dropped after two polls. That was a historical failing test, not
an observation from a board. The current expected-success runner compiles the
actual portable firmware and, separately, the real STM32 port against fake
HAL. It tests normal and ASan/UBSan builds, with wide RAW/packed reads,
independent timestamps (including a product that exceeds u64), multichannel
ring order, K=7 alignment, backpressure/loss, START/STOP and legacy fallback.
Nine mutants must **compile** and trigger named behavioral assertions; setup
or compiler failure is never a catch. A separate FFTA probe tests an actual
START even when the 8-bit SID repeats and proves a missing epoch reset is
caught. Use new scratch paths outside the checkout:

```sh
python3 tools/AdcWireProbe/run_wrap.py --out "$HOME/sessionwork/adc64-wrap-fresh"
python3 tools/AdcWireProbe/run_fft_epoch.py --out "$HOME/sessionwork/adc64-fft-epoch-fresh"
```

The portable control observed **161/161** and the fake-HAL port **20/20**,
normal and sanitized; **9/9** mutants were caught. The portable FFTA epoch
control observed **34/34**, with **1/1** epoch mutant caught. Logs and
source hashes are written to the requested scratch folders. Other hardware,
performance and legacy-port behaviors are not thereby proven.

The optional `engine_status64` and `engine_sample64` hooks are appended to
`ENF_Port`; firmware and all port implementations must be rebuilt. The STM32
port and device assume one main-loop owner: u64 reads/writes are **not atomic**
on a 32-bit MCU. Old u32 callbacks are best-effort compatibility, not a
long-session loss guarantee. `GET_STATUS`, STATS, STOP and EOS still encode
only low 32-bit words; even consistent-looking finals cannot reveal a fully
hidden wrap. Aggregate display-axis counts are not raw ADC grid counts, so
the host refuses that subtraction. NDTR cannot reveal one or more complete
DMA laps between polls; for the default 16384-sample ring the half-ring time
is about 8.192 ms at 1 MS/s. Stopping and CPU/network/cache behavior remain
unverified on real hardware. At 1 MS/s, 2^32 samples are about 71 min 35 s:
this is arithmetic, not a measured board run or safe-duration guarantee.

## Known STOP tail gap (expected-failure diagnostic)

`run_stop_diagnostic.py` compiles the actual portable firmware with a fake
engine/TX in normal and ASan/UBSan configurations. In each configuration,
four controls with no simulated progress since the last poll show consistent
finals. Four other cases advance the fake engine by 23 samples just after that
poll and before STOP: the wire finals and software ledger still report 100
produced, 100 sent, 0 dropped while the fake engine reached 123. Legacy and
packed modes, one and three channels are covered. The diagnostic executables
intentionally exit **1**, with **12 passed / 4 failed**; the runner exits zero
only if exactly that known gap is reproduced. This is evidence of an open
source-level limitation, not a passing acquisition, a measured board loss or
proof of a particular physical DMA behavior. This intentionally keeps an
old port without the optional freeze hook: its legacy behavior is still open.
R523's opt-in integration is tested separately; no old port is silently
assumed to freeze.

```sh
python3 tools/AdcWireProbe/run_stop_diagnostic.py --out "$HOME/sessionwork/adc-stop-tail-fresh"
```

This firmware gap is independent of the separate host diagnostic in
[`AdcHandshakeProbe`](../AdcHandshakeProbe/README.md): a datagram already sent
before the STOP response can arrive later and be discarded by the host after it
has returned to Idle. A post-STOP sleep is not a proven drain.


## STM32 STOP observed-prefix regression (fake HAL)

`run_port_stop_diagnostic.py` calls the real port against fake HAL with
independent/shared pacing and direct/staged reads. The **historical** baseline
was 40 controls and 12 failures: a simulated NDTR advance after the last poll
was not observed or staged. R522 halts pacing, observes NDTR/stages while
engines are marked running, and then disarms DMA. The same cases now expect
**52/0**, in normal and ASan/UBSan builds. The runner exits nonzero on any
failure; this is no longer an expected-failure diagnostic.

```sh
python3 tools/AdcWireProbe/run_port_stop_diagnostic.py --out "$HOME/sessionwork/adc-port-stop-fresh"
python3 tools/AdcStopFreezeProbe/run_linux.py --out "$HOME/sessionwork/adc-port-freeze-fresh"
```

The second probe checks three channels, halt-before-cache order, observed loss,
32-bit boundary, and compilable behavioral mutants. It deliberately injects a
fake conversion **after** the snapshot and asserts that the returned prefix
cannot claim it. Neither runner executes a real ADC, cache, timer, IRQ, Cube
link, or board. R523's optional hook lets portable STOP/MAXPERF consume the
observed cursor and reject HAL errors; see [the combined probe](../AdcStopDrainProbe/README.md).
The separate portable diagnostic above remains an **expected failure for old
ports without the hook**. Physical quiescence, full unobserved DMA laps,
actual HAL/cache behavior, multichannel limits, host late-packet handling and
end-to-end zero-loss STOP all remain open.
