# ADC timeline, index exhaustion and SUM precision probe — R282.509

This is a **synthetic Linux test**, not a Windows/WPF, UDP, STM32/HAL or board test. `firmware_fixture.c` drives the actual portable C sender in RAW, SKIP, AVG, MINMAX, RMS and SUM modes. The runner builds it normally and with ASan/UBSan, demands identical datagrams, compiles the product Core/Transport against reference assemblies, feeds those datagrams to the actual parser and `EnfDevice` with a synthetic command plane, and verifies source hashes before and after. Cases include one/two channels, K=2/4/16, timestamps, a presumed dseq fallback, SUM fractional means, ADC8 scale warning, exact-half-range rejection, saturated missing counts, unrepresentable/missing timestamps and estimated-index propagation to a tap. The fixtures are deliberately small; the fallback assumption and physical timing are not proven.

Use the prerequisite setup in [the build playbook](../../docs/AGENT_BUILD_AND_TEST_PLAYBOOK_2026-10-30.md); the paths below are examples from that setup. Each `--out` must be NEW and **outside** the checkout:

```bash
R="$HOME/.cache/ocsfft-lab-tools"
export LD_LIBRARY_PATH="$R/openssl/lib" DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1
D="$R/sdk/dotnet"; C="$R/sdk/sdk/3.1.102/Roslyn/bincore/csc.dll"
REFS="$R/refs/v4.7.2"; O="$HOME/sessionwork/adc-timeline-example"
python3 tools/AdcTimelineProbe/run_linux.py --dotnet "$D" --csc "$C" --refs "$REFS" --out "$O"
python3 tools/AdcTimelineProbe/run_mutations.py --dotnet "$D" --csc "$C" --control "$O" --out "${O}-mutants"
python3 tools/AdcTimelineProbe/run_diagnostic.py --dotnet "$D" --csc "$C" --refs "$REFS" --control "$O"
python3 tools/AdcTimelineProbe/test_scope_warning.py
python3 tools/StartRaceProbe/test_scope_tail_warning.py
```

The control writes `source-sha256.json`, `fixture.sha256` and per-step logs. The mutation and diagnostic runners refuse changed source/fixture hashes; after **any** hashed source or probe edit, rebuild the control in another fresh directory, never substitute a stale DLL. Forty-two targeted mutants must compile and fail their named assertion. The two Python warning guards are source-level checks, not UI tests. The serial [battery](../Round464Battery/run_linux.py) includes the control, mutations, warning and Native cursor guards.

## Quantized timestamps: exact candidate or explicit lower bound

The portable sender emits `t0 + floor(n * 1_000_000 / rate)` for each data packet's first real-grid sample. For an unknown phase and observed timestamp difference `dt`, each possible integer advance `a` is conservatively bounded by `(dt-1)*rate/1_000_000 < a < (dt+1)*rate/1_000_000`. The bounds form a superset if not every fractional phase is realizable; therefore a unique candidate is safe only **under this sender/rate contract**. Multiple candidates keep the minimum axis jump and set `WireAxisEstimated` and frame `SampleIndexEstimated`, with a warning and a **lower-bound** label. With missing, backward, saturated, impossible or unrepresentable timestamps the existing dseq fallback is explicitly estimated. Equal microsecond stamps are permitted when the interval allows them. This changes no payload or negotiation and preserves the received channel samples, but cannot reconstruct their unknown positions.

At 1 MS/s, after a three-sample packet, a timestamp delta of 4 µs uniquely means a one-sample grid gap; the old one-sample-plus-µs tolerance incorrectly called it contiguous. At 2 MS/s, a 4 µs delta permits advances 7, 8 or 9: after three samples, at least 4 are absent, not an exactly measured 5. Twelve C-generated legacy mode/mask fixtures verify lower-bound propagation at 2 MS/s, while a separate integer-only brute-force oracle checks **20,000** actual grid/phase cases across 11 rates (including 200 equal-timestamp cases). These use real product logic and synthetic control/taps, not a real network, old firmware, ADC or physical clock. Saturated and near-u64-maximum cases are synthetic. The timestamp/index anchor negative test is `python3 tools/AdcTimelineProbe/test_static_guard.py`.

Neither an estimated nor a uniquely constrained timestamp proves capture was physically lossless; a board's timestamp contract, stop tail, wrap/NDTR and acquisition delivery remain independent. `WireGapSamples` is a sum of axis jumps (which may be a presumed count or a lower bound), not an exact physical-loss metric. Aggregate phases not divisible by K are still unrepresentable on the integer display grid.

## Int64 axis boundary and session counters

The synthetic positive suite checks two distinct cases. If a candidate gap would make the next frame's exclusive end unrepresentable but the frame itself still fits, the host retains the received two-channel samples on a **continuity-estimated** axis, omits that unrepresentable jump and warns that the exact gap is unknown. `WireGapSamples` does **not** include that omitted jump; zero does not mean no loss. `WireAxisEstimated` remains sticky, so this compressed position must not be read as measured physical time. The original gap cannot be recovered from the compressed axis.

If the frame itself no longer fits, the host latches `Faulted` without emitting a wrapped/duplicated/rebased index and explicitly counts **the whole withheld validated frame** in `UnpositionableAxisFrames` and `UnpositionableAxisSamples` (per-channel axis points, not raw conversions). It reports that the later tail is unknown; this is deliberate fail-stop, **not a lossless solution**. STOP can still be attempted; a fake ACK does not establish the physical board's flush. The tests cover the exact legal exclusive end, RAW, MINMAX and SUM, observer isolation and callback-outside-gate, and artificial counter saturation. A new START also resets SUM window count and last-window value before replay. All extreme index/counter values are injected; no centuries-long, physical or Windows test is claimed.

**The separate diagnostic is not a passing repair test.** It deliberately reproduces one remaining open case: a non-K-aligned aggregate shift cannot be represented as an exact boundary (flagged as an estimated index). Its exit zero means that the known limitation reproduced, not that it was fixed. The former near-`Int64.MaxValue` negative-wrap diagnostic was removed only after the separate positive/fault regressions and mutation controls; it is not proof that all samples survive exhaustion. The exact half-range dseq, saturated missing count and unusable timestamp cases are also positive regressions in `Program.cs`. Warning does not recover an unknown physical gap or persist an estimated-index flag in every saved format.

For product details, evidence, and separately open STOP, ADC8 and crash limitations, see [the R488 report](../../docs/ADC_TIMELINE_NATIVE_R488_2026-11-02.md). Keep scratch executables, logs and large generated data outside Git.
