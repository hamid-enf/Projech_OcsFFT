# Power Lab — source family (round-15): waveforms, noise, pulse trains

Sine was the only real waveform the voltage/current sources could
produce. Round-15 gives the family its physics: **square** (finite
edges, duty), **triangle**, **sawtooth**, **burst** (n pulses + gap),
**poisson pulse trains** (random firing), **band-limited white
noise** (small-signal / HF classes) and **poisson spikes**
(EMI/ESD-class bursts) — one shared evaluator, one shared parser,
voltage and current sources alike.

## The Value grammar

One parser feeds everything — `ParseWaveValue` in
`PowerLabSimulationEngine.cs` — and the Properties panel reads the
same strings back through the public `ParseSourceInfo` (one parser,
no drift). A plain number is DC, exactly as before.

| Kind | Grammar | Defaults | Meaning |
|---|---|---|---|
| 0 DC | `12` / `DC 12` | — | constant (the legacy path) |
| 1 Sine | `SINE(o a f)` | o=0 a=1 f=50 | sinusoid |
| 2 Square | `SQUARE(o a f [duty])` | duty 50 % | ±a about o, finite edges |
| 3 Triangle | `TRIANGLE(o a f)` | — | linear ramps −a…+a |
| 4 Sawtooth | `SAWTOOTH(o a f)` | — | linear rise, fast slewed flyback |
| 5 Burst | `BURST(o a f [duty] [n] [gap])` | n 4, gap 1/f | n pulses at f, then gap s silent |
| 6 Poisson pulse | `POISSON(o a [rate] [width])` | rate 100/s, width 100 µs | random firing: exponential inter-arrival, rectangular pulses |
| 7 White noise | `WHITE([rms] [fc])` | rms 10 mV, fc 1 kHz | band-limited white, terminal RMS = rms at ANY step size |
| 8 Spikes | `SPIKES([amp] [rate] [decay])` | amp 1 V, rate 100/s, decay 100 µs | Poisson arrivals, slewed onset, exponential tails |

`LooksLikeWaveformValue` (has `(` or a kind prefix, case-insensitive)
gates the deck compare, the netlist DC-prefix strip and the
current-source parse path.

## The physics

**Soft edges (square, burst, saw flyback).** The edge fraction is
`EdgeFrac = clamp(riseS·freq, 0, 0.49)` — the generator's rise time
(`SourceRiseTimeS`, default **30 ns**, the 74HC-class edge) is what
turns an ideal step into a real one. The high-band level is a
wrap-aware smoothstep (DutyLevel): signed inside-distance on the
circle, `level = smoothstep(clamp(d/e))`, value = offset + amp·(2L−1).
At p = 0 (the wrap) the duty edge is treated exactly like any other.
Sawtooth rises linearly over `1 − e` and flies back over the same
`e`.

**Burst** is a pure function of t: cycle = n/f + gap; inside a cycle
the first n/f seconds carry the duty waveform, the rest is baseline.

**Poisson pulse train** schedules `next = t − ln(U)/rate` (first
arrival from t₀, never a t = 0 fire) and renders rectangular pulses
of `width` with slewed edges (rise capped at width/2). The schedule
advances only on the stamp path.

**Band-limited white** is a one-pole filter
`y += α·(sx·G − y)`, `α = 1 − e^(−2π·fc·h)` fed by per-step Gaussian
draws (the shared seeded xorshift stream), with
`sx = rms·√((2−α)/α)` — the stationary-variance scaling that makes
the terminal RMS equal `rms` at ANY step size (verified: 20 mV RMS
held to ±20 % over 4000 samples; fc decides the texture, not the
amplitude — mean |Δ| ratio fc 50 kHz : fc 200 Hz ≈ 2.9×, asserted
> 2×).

**Poisson spikes** track ONE active event: a new arrival replaces
the old (honest while rate × decay ≪ 1 — documented below), random
amplitude `amp·(0.7 + 0.6·U)`, value =
`A·smoothstep(min(dt/tr,1))·e^(−dt/τ)` with `tr = min(riseS, τ)`.

**Readback honesty.** `ComponentVoltageV` / `ComponentCurrentA`
re-evaluate the waveform with `advance = false`: the white filter
keeps its memory and the spike schedule does not move — refreshing
the panel never consumes randomness or fires events.

**Reset.** A fresh run clears every generator's state (filter memory,
next-arrival, active event) — a stale next-arrival time must not
silence the first spikes of the new run. The RNG itself reseeds per
run (round-24 serial), so two runs differ; tests use statistical
windows only.

## The parts

| Part | Id | Designator | Default Value | Notes |
|---|---|---|---|---|
| Noise source | `noise` | `NS` | `WHITE(0.01 1k)` | small-signal class default (10 mV RMS @ 1 kHz); HF classes via `fc` ≥ 1 MHz; `SPIKES(...)` for EMI/ESD bursts |
| Pulse-train source | `pulse` | `PG` | `SQUARE(0 5 1k 50)` | the firing-scheme part: periodic (SQUARE), burst mode (BURST), random firing (POISSON) |

Both are voltage sources underneath (`SpiceTemplate` starts with
`V`), so they stamp through the same ElV branch, appear in the DC
source list, take the same Advanced rows (including the new
**Rise time** row) and export through the same netlist path (the
template's `DC ` prefix is stripped for any letter-leading value).

## The panel

`SourceWaveBox` carries nine entries and its index **is** the
engine's wave kind (0…8). Rows appear per kind:

| Kind | Offset | Freq/Rate/BW | Duty | Count | Gap | Width/Decay |
|---|---|---|---|---|---|---|
| DC | — | — | — | — | — | — |
| Sine | ✓ | Frequency | — | — | — | — |
| Square | ✓ | Frequency | ✓ | — | — | — |
| Triangle / Sawtooth | ✓ | Frequency | — | — | — | — |
| Burst | ✓ | Frequency | ✓ | ✓ | ✓ | — |
| Poisson pulse | ✓ | Rate | — | — | — | Width |
| White noise | — | Bandwidth | — | — | — | — |
| Spikes | — | Rate | — | — | — | Decay |

`RecomposeSourceValue` writes the exact grammar back (DC stays the
plain number), `ConfigureSourcePanel` fills every box through
`ParseSourceInfo`, and `UpdateVariableRowVisibility` shows the live
frequency slider for any non-DC kind.

## Step-size contract (ChooseStep / LiveFreq)

| Kind | Frequency fed to the step chooser |
|---|---|
| Sine / Square / Triangle / Sawtooth / Burst | `FreqHz` (or the live variable override) |
| Poisson pulse | `max(rate, 1/width)` |
| White noise | **0** — the one-pole scales itself to any h (the filter math is exact at every step size; a 10 MHz corner must not force nano-step solves) |
| Spikes | `max(rate, 1/decay)` |

## Self-test (`PowerLabSelfTest.cs`)

- **SourceWaveformsBehave** — SQUARE(0 10 100 25): +10 V at phase
  0.10, −10 V at 0.50; TRIANGLE(0 4 50): 0/+4/−4 V on its three
  phases; SAWTOOTH: mid-ramp ≈ 0 V, pre-flyback ≈ +3.92 V; the
  isource reads the shared parser (0 A @ 0.25, 1.000 mA @ 0.50
  through 1 kΩ). Also asserts the 30 ns rise-time class ships.
- **NoiseSourceBehave** — defaults (`WHITE(0.01 1k)`, NS); RMS ≈
  20 mV over 0.4 s (±20 % window); fc 50 kHz jumps > 2× fc 200 Hz;
  SPIKES(0.5 300 0.2m): peak > 0.25 V, mean |V| < 0.10 V, active
  samples in the 2–60 % band (discrete events, not a hum).
- **PulseTrainBehave** — defaults (SQUARE 5 V/1 kHz/50 %, PG);
  periodic ±5 V at 0.10/0.50; BURST(0 5 1k 50 4 2m): pulse, gap
  baseline at 4 ms, next cycle at 7.25 ms; POISSON(0 0.5 200 50µ):
  a real pulse above 0.30 V, mean < 0.15 V, ≥ 1 hit above 0.25 V
  (P(no event) ≈ e⁻¹⁰).

Catalogue invariant updated: **23 parts** (20 stock + CH1–CH3).

## Documented limits (honest, not bugs)

- **One active spike at a time.** A new poisson arrival replaces the
  active envelope. Honest while rate × decay ≪ 1 (the defaults:
  100/s × 100 µs = 1 % overlap); dense spike trains clip their own
  tails — use SPIKES for EMI bursts, not for a busy line's history.
- **Poisson spike amplitude is randomized** (0.7–1.3 × amp);
  poisson pulse amplitude is deterministic (the pulse IS the event).
- **White noise has no scope trace of its own** — it reads through
  the terminal/probe path like any source (the CH1–CH3 probes are
  the instrument).
- **No 1/f (pink) noise** — the one-pole white covers the
  small-signal/HF classes the family asked for.
- **Burst gap 0** degrades to a continuous duty train (documented
  behavior, not an error).

## Documented-deferred (later)

- A generator preview thumbnail in the palette (the grammar is
  parsed UI-side already — drawing it is the remaining work).
- Per-kind Advanced defaults (e.g. white-noise fc presets per class)
  beyond the Value grammar.
- Deck `.noise`/`.pulse` directives — sources travel as Values in
  this engine's decks, which round-trip exactly; SPICE-native noise
  cards are a different netlist dialect.
