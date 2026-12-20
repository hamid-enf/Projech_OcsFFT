# Power Lab — Oscilloscope probes CH1–CH3 (round-28)

Owner brief: max 3 scope channels; add CH1/CH2/CH3 as parts next to
the meters with oscilloscope-style icons, each with **2 probe ends +
its own GND** so a measurement is DIFFERENTIAL across a part (never
vs. the main clip); the probes must act like real probes (R and C
loading); and the probe output must enter the data engine **exactly
where the ethernet data enters** — feeding the scope, the spectrum
analyzer and every section.

## The parts

`CH1 Probe` / `CH2 Probe` / `CH3 Probe` live in the **Meters**
category next to the voltmeter/ammeter (PowerLabLibrary). Pin 1 =
**tip (T)**, pin 2 = **clip (C)** — clip channel N's ground to the
other side of the part and the reading is genuinely differential
(`ProbeVoltage = tip − clip`, engine readback from the solved node
potentials).

## Probe physics (never ideal)

Each probe is a real load, stamped by the engine's `ch` branch:

| Element | Value | Why |
|---|---|---|
| tip resistance | **1 MΩ** (the part's `1meg` value) | the x1 probe's input resistance — it measurably loads a high-Z node (the self-test proves a divider shifts by ~2.5 mV with the probe clipped) |
| body capacitance | **10 pF tip-to-clip** (`CpF`, stamped every sub-step like every other shunt) | the probe cable's capacitance — at HF it is the probe's dominant load |
| lead inductance | 0 (forced) | a probe lead is not a component body |

The branch lives in the engine's normal `_rs` list, so the spike
burn law, thermal readbacks and the companion stamps all apply to it
without special cases.

## Where the data enters (the ethernet law)

Per sub-step the engine fires `ProbeTrace(t, v1, v2, v3)` — the
solved tip−clip volts of all three probes. On Play the Power Lab
window:

1. starts an **unguarded ScopeTapHub run** (3 channels, 20 kHz,
   rolling, volts) **only when no hardware scope run owns the hub**
   (`ScopeTapHub.CanMutate`'s own law — a real board run is never
   displaced);
2. collects the sub-step trace (≤ 512 samples per 33 ms tick),
   resamples it onto a **uniform 20 kHz grid** (linear interpolation
   — the analyzers need a known `fs`), and calls
   `ScopeTapHub.FeedChunk(ch, chunk, new ScopeChannel())` — the SAME
   feed entry the ethernet acquisition uses, so the spectrum
   analyzer, FFT/STFT windows and every hub consumer see the bench;
3. also writes `PowerLabScopeSource` — the chart-facing twin: the
   Oscilloscope window's AUTO sweep attaches it for any channel no
   hardware run owns, so the scope WINDOW draws the probe trace too;
4. on Stop: detaches the trace, closes the hub run we own (a
   hardware-owned run is left alone).

**The internal session (Environment dock, round-28e):** the
Environment tab carries the session's own facts — **data link**
(`bench://powerlab` by default), **sample rate** (20 kS/s … 1 MS/s),
**ADC bits** (8…16) and **data length** (1…10 s of scrollback) —
the Instrument Studio *Open Session* pattern applied to the bench
feed. Apply writes them to `PowerLabScopeSource`; the next
Play/Run picks them up: the feed resamples the probe trace onto
exactly that rate, the hub header declares that rate and ADC width
(the analyzers' quantization/ENOB math reads real numbers, never
0=unknown), the ring holds that much scrollback, and the scope's
latch adopts the rate — including re-selecting TIME/DIV against
it, because the dial-based auto pick (µs/div for a MS/s dial)
leaves a 20 kS/s feed with ZERO samples in the window: the
run-alive/blank-chart defect his bench hit.

The latch also states the rest of the session honestly: the
drain's per-tick budget rides the session grid (not the dial's
fantasy), stale planar ownership from an earlier board run is
cleared (planarBlockDrain skips plain sources — another blank
class), the enabled channels start on **DC coupling** (the power-up
AC default drains a DC source to a flat zero; switch live as
always), and the ConfigHint/log name the link, rate and bits.

**Scope Run while the bench sim runs (the latch):** pressing Run in
the Oscilloscope with the Power Lab simulation live no longer
refuses for a missing board — `TryBuildSources` sees
`PowerLabScopeSource.IsLive()` (set on Play, cleared on Stop;
Pause keeps it — the bench is attached, just not advancing) and
latches the enabled channels straight onto the probe ring at the
feed's own 20 kHz grid: no COM-port error, no firewall prompt, and
the standard board path stays byte-identical for every run when the
sim is not live (Triggered remains board-only — its raw-grid window
law). The scope's own guarded tap run then owns the hub (its drain
re-feeds the rings from the same ring, through the channel front
end), so the analyzers keep exactly one copy of the data; when the
scope stops, the bench re-takes an unguarded run so the analyzers
never go dark mid-sim.

## Tests

`PowerLabSelfTest.ProbePartsLoadAndTrace()`:

1. a 1 k / 1 k divider reads 5.000 V bare and ~4.9975 V with CH1
   clipped across the load — **the probe loads** (an ideal probe
   would read identical);
2. `ProbeVoltage(0)` equals the load voltage — **differential
   tip−clip**;
3. `ComponentShuntFarad(ch1) == 10 pF` — **the body C is stamped**;
4. the per-sub-step trace fires and its last sample equals the
   terminal voltage — **the scope feed has real data**.

The window-side hub feeding is UI plumbing (Core self-tests cannot
reference App) — covered by the owner's Windows run.
