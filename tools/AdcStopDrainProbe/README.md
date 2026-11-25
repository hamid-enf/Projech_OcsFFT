# STOP/MAXPERF observed-prefix integration — synthetic only

```sh
python3 tools/AdcStopDrainProbe/run_linux.py --out "$HOME/sessionwork/stop-drain-fresh"
python3 tools/AdcStopFreezeProbe/run_linux.py --out "$HOME/sessionwork/stop-freeze-fresh"
```

Outputs must be new and outside checkout. The first runner builds the actual
portable C STOP/MAXPERF paths with a fake engine/TX, and separately builds
**the actual STM32 port and portable control together** against fake HAL and
TX. Both compile normally and with ASan/UBSan. The input manifest is hashed;
all mutants must compile and fail named behavioral assertions. Cases include
RAW8/10/12/14/16, opt-in packed RAW10/12/14, one/three channels, sample bytes,
32-bit wrap, a held prefix, multiple datagrams, failed TX, K alignment,
MINMAX/AVG/SKIP/RMS/SUM and incomplete windows, stale cursors, repeated
commands, MAXPERF and EOS submission, and injected failure/refusal. The
second runner checks HAL call order, staging, loss, and HAL error propagation.

The optional hook is an appended **C source-level** contract, not binary ABI
compatibility: old ports must be recompiled with the header and their new
field zeroed. Old ports with no freeze retain their historical flush-then-stop
behavior, including an unobserved tail. Opt-in failures or stale cursors make
STOP return BUSY without claiming successful finals or reading the uncertain
buffer, and block START and MAXPERF until complete device/port reinitialization
(or a board reset). Ordinary non-MAXPERF LA remains available in the fake
for an isolated ADC-freeze fault; a separate R527 output-ownership fault
blocks finite/live LA and ADC START until full reset. See the
[`MaxPerfInterlockProbe`](../MaxPerfInterlockProbe/README.md).
MAXPERF and an inline SET_LOGIC MAXPERF transition now submit the ended SID's
EOS after their response, instead of leaving it pending; UDP can still
reorder/drop packets. R525 refuses explicit or inline MAXPERF OFF while the
ADC freeze fault is sticky, preventing the port's OFF callback from restoring
competing tones. See `tools/InlineMaxPerfProbe/README.md` for the separate
transaction and transition fixture; the inline fault mutant here now bypasses
both independent guards.

A successful frozen cursor is only the NDTR-observed common prefix: a
conversion completing later, a whole unobserved DMA lap, physical cache/HAL,
channel skew, network loss, host late packets and Scope's early tap detach
remain unproven. Final totals describe what this model observed and attempted,
not zero loss. No ARM/Cube build or physical device was exercised.
