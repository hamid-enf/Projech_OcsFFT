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
A reset while a job remains pending does not re-arm that same job. No abort,
retry or publication behavior was changed by the observation.

The portable arithmetic and profile serialization are tested on a host; the
MDMA-enabled HAL port, interrupt/callback races, bus timing, DWT and STOP abort
are NOT tested by the existing stub battery. Do not interpret absence of the
new rows as proof that firmware was flashed or MDMA ran. Verify the boot
`DBG adc stage: MDMA ...` line and the exact firmware build.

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
