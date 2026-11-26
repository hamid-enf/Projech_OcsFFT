# ADC integrity: diagnostic and test boundaries

The 2026-11 board report has three runs; a UI button changing from Run to Stop
is not evidence of automatic stopping. The short second run reports board
staging/DMA loss; the other two report network sequence gaps. Neither the root
cause of that short run nor the UI freeze is established by those observations.

## New diagnostic, not a fix

With `ENF_ADC_STAGE_USE_MDMA` and profiling enabled, the poll thread reports one
`MDMA_PENDING_CH1`, `MDMA_PENDING_CH2` or `MDMA_PENDING_CH3` profile observation
per submitted job if it sees the callback still absent after 1 ms. The row
`count` is the number of distinct jobs observed above that threshold, not lost
samples; its timing is the time of first poll observation, not the completion
latency. A slow poll, deferred interrupt, missing callback or slow DMA can all
produce the observation. Callback completion just before the poll can hide a
long job. No row is not proof of no stall: polling, DWT or GET_PROFILE might
itself be unavailable; a job that completes before the next poll will not be
observed, and unsigned DWT subtraction requires observing the threshold before a
whole counter wrap. STOP wait may also record it. Observations use the existing
saturating profile wire table, reset at START and upon requested profile reset.
A reset while a job remains pending does not re-arm that same observation.

A later change adds `MDMA_MODE` and `MDMA_CFG_CH1..CH3` as START-time values,
plus event counts `MDMA_START_FAIL`, `MDMA_ERROR`, `MDMA_GUARD_TC`,
`MDMA_GUARD_MARGIN` and `MDMA_GUARD_REARM`. Mode values are 0 = compiled out,
1 = ready, 2 = unavailable, 3 = no SDRAM stage. The three config values are
bitmasks in hexadecimal, checked once at START after draining old MDMA jobs:
`0x1` missing handle/instance, `0x2` not READY, `0x4` request, `0x8` trigger,
`0x10` priority, `0x20` endianness, `0x40` source increment, `0x80` destination
increment, `0x100` source size, `0x200` destination size, `0x400` alignment,
`0x800` source burst, `0x1000` destination burst, `0x2000` buffer length or
burst divisibility. Multiple bits can coexist. A zero mask with mode 2 can
indicate a prior runtime fallback; it does not establish the cause. ERROR
includes error callback, second-segment start failure and safe STOP abort.
TC is observed when the main loop reaps a job, and can have occurred after
completion; it does not prove source corruption. Rows count jobs/events, not
samples. Rows omitted with count zero are not proof that the path ran.

A conservative TC/margin guard still invalidates the old span and disables
MDMA for the rest of that Run. On a subsequent START, after every old job is
proven idle, all three Cube handles are revalidated and the path is rearmed
only for this guard case. A hardware error, start failure or STOP abort never
earns a rearm; no failed data is repaired. This is an optimization candidate,
not a claim of board throughput or sample integrity.

`tests/run_mdma_host.sh` compiles the actual MDMA-enabled STM32 port with a
fake HAL and exercises copies, geometry, delayed completion, guards, abort,
STOP and clean-run rearming (plain and ASan/UBSan). It cannot model actual MCU
interrupt races, cache, bus timing, DWT or peripheral errors. The regular stub
battery still runs MDMA off. Do not infer flashed code from absent rows. Confirm
`DBG adc stage: MDMA ...`, build defines, and the exact firmware build.

## CubeMX caveat

The ADC DMA is initialized directly by `engine_arm` in
`firmware/enf/enf_stm32_port.c`: `FIFOMode = DMA_FIFOMODE_DISABLE` before
`HAL_DMA_Init`. CubeMX changes to a different generated ADC DMA handle will
not change that runtime setting. This is distinct from the three optional
Cube-generated, software-triggered MDMA handles. No CubeMX `.ioc` or generated
file was changed. Do not enable FIFO blindly: FIFO buffering can affect the
relationship between NDTR, the committed memory samples and cache visibility;
the producer cursor, circular wrap and STOP boundary must be validated with
real hardware and an independent sample oracle before accepting it. Changing
runtime ADC DMA ownership/settings requires an agreed design first. The older
`MDMA_BANDWIDTH_R606.md` describes MDMA ideas, not a verified ADC FIFO recipe.

## Evidence from this environment

- `firmware_host_battery.py`: portable firmware 815/815 twice, port stubs
  379/379 twice, FFTA parity 205/205 twice and 208/208 CMSIS, with sanitizer
  variants. The stubs deliberately do not enable the MDMA hardware path.
- Linux Core/Transport compile used a .NET 3.1 synthetic compatibility setup;
  Oscilloscope/fake ENF self-test 757/0, 236 cases skipped; DeepRecorder byte
  oracle 21/0. These do not test actual WPF or Windows.
- `UdpFaultProbe`: 26/0 after updating its stale single-receive-buffer
  assumption to the current queued-slot contract and bounding the fake board's
  absent GET_PROFILE response to one retry. STOP fault, refusal, timeout and
  concurrent lease assertions remain active. No actual physical link tested.
- `python3 tools/transport_integrity_smoke.py`: four synthetic loopback cases;
  this is a toy protocol, not the production ENF implementation, a performance
  comparison, a TCP implementation for this product, or a physical loss test.

For physical testing follow the actual RAW archive procedure and compare
independent board, network, archive and file counters. Require END_OF_SESSION,
STOP ACK and intact file/index evidence as separate conditions; none alone
proves that every physical ADC conversion was captured. At 2 x 3 MS/s, I8 is
6 MB/s of data before network overhead. A finite buffer cannot indefinitely
absorb a sink slower than the ADC. TCP would need production firmware/host
framing, backpressure, terminal boundary, fault handling and board tests;
retransmission does not prevent source or buffer overflow. USB would likewise
need an actual end-to-end implementation and capacity tests.

## Latest board-log diagnosis (2026-11-26)

The user's submitted log shows a 1 MS/s one-channel baseline with no reported
board/network loss, one 3 MS/s two-channel non-archive run with 39,332,469
board grid positions reported dropped, and two archive runs stopped by the
retention high-water guard after about 1.23 and 1.22 seconds respectively. The
long run has separate display overflow; it must not be added to board loss.
In the two short runs DWT `ADC_STAGE_COPY` averaged approximately 321–322 us
and the `ADC_STAGE_MDMA` row was absent. This supports investigating CPU
staging/MDMA configuration, but does not identify the exact reason MDMA was
not observed. Ethernet discard snapshots and system-wide UDP receive-error
counters did not increase over the recorded intervals; snapshot timestamps
and run boundaries must not be assumed more precise than the user recorded.
The files are incomplete/unverified even when their counters match; no TCP or
USB product transport was measured or implemented in this change.

## Reproducible host tests for this change

From repository root on Linux, with GCC-compatible cc:

```sh
sh firmware/enf/tests/run_mdma_host.sh
python3 firmware/enf/tests/check_mdma_mutations.py
python3 tools/firmware_host_battery.py
python3 tools/mirrors/mirror_r682_profile_wire.py
```

The MDMA stub harness uses a non-PIE host binary because the real H7 HAL ABI
carries 32-bit addresses. It asserts the addresses fit before copying; its
DWT, cache calls and MDMA completion are synthetic. It deliberately does not
claim to simulate DMA/ISR preemption, bus arbitration, cache, physical tail,
Windows or WPF. The existing byte-level DeepRecorder oracle and transport
probes remain separate and are not weakened.
