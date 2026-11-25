# The Rival Study — R252-a (what the top ten PC-scope products know that we should)

Method: ten rivals (plus two white-paper sources), studied October 2026, each reduced
to the ONE algorithmic idea that matters to our pipeline. Each lesson is graded
against what our code does today — HAVE / PARTIAL / MISSING — so the bug hunt
(R252-b) and the roadmap have a map. Sources at the bottom.

## The pipeline frame everyone shares

Every serious product splits the path the same way:

    ACQUIRE → PROTECT (buffer) → DECIMATE/AGGREGATE → RENDER → ANALYZE

Our version: board ADC → ENF wire (UDP TLVs) → StreamPump (3 threads) → staging
rings (1.05M wall) → OnStreamTick drain (slices) → StreamEnvelope (min/max) →
SciChart. The rivals differ in WHERE they spend their cleverness; the lessons
below are ordered by our gap size.

## 1. PicoScope (Pico Technology) — aggregation is not decimation

The canonical statement: decimation (keep 1 of N) "can give a false impression of
smoothness and… aliasing"; PicoScope instead records the MIN and MAX of the missing
samples — peak detection — "always shows the full range of values." They do it in
hardware on some products, in the driver on others.

**Us: HAVE (R71/R251e — the envelope law, one min/max pair per bucket).** The
lesson we already absorbed. Their extra wrinkle we lack: the aggregation happens
BEFORE the wire when possible (onboard), which is the CIC lesson below.

## 2. sigrok PulseView — mip-map envelopes, O(log N) at every zoom

AnalogSegment maintains envelope data at MULTIPLE levels: each level stores min/max
pairs at progressively lower rates (level 0 = per ~1024 samples, level 1 = per
~8192, …). Rendering picks the level matching the screen resolution and is
"fast O(log N) signal rendering at all zoom levels"; envelopes are built
INCREMENTALLY as data arrives, and mips let zoom-out render without touching raw
samples.

**Us: PARTIAL.** We have exactly ONE envelope level sized to the visible window;
every zoom change re-walks the raw stream. At 500 kS/s × 10 s that is 5M samples
re-walked per zoom — on the UI thread. This is our single biggest render-side gap.

## 3. Saleae Logic 2 — filter BEFORE the wire; store only what changed

Two ideas: (a) a CIC filter in the FPGA combines filtering and downsampling in one
operation "to reduce USB bandwidth needs… which generally makes the USB stream more
reliable for long duration captures" — the cheapest place to buy bandwidth is
before the wire; (b) digital channels record ONLY EDGES ("billions of transitions,"
memory ≈ event count, not time).

**Us: MISSING (a) / N-A (b).** Our board streams every sample; our sender ceiling
(2.0M stream samples/s) is a WIRE limit, and the 3×500k rung spends 75% of it. A
2× CIC in the ADC ISR (or the pump, host-side) would double the effective rung
ladder. For the digital/PWM channels we do stream level-per-sample — the edge-only
representation is the textbook fix when we get there.

## 4. Teledyne LeCroy X-Stream II — cache-sized segments, pipelined, no interim copies

The whole architecture is: variable waveform SEGMENT lengths "size optimized to
match the cache memory size," data passed from process to process on the fly
"without interim waveform storage," so an extra DSP stage costs almost nothing
while the segment is already in cache.

**Us: HAVE (the same law, discovered independently).** SlicePointsPerPull = 4096
doubles = 32 KB sits under every cache threshold, and the zero-alloc slice reuse
(R251c) is exactly "no interim storage." Nice confirmation from a 20-year-old
architecture. Their addition we lack: processing STAGES chained on the same slice
(trigger, measure, math) so no stage re-reads — our ProcessAcquiredChunk chain is
already shaped this way; keep it that way.

## 5. NI / LabVIEW — three loops, and the queue is elastic, not infinite

The producer/consumer doctrine: acquisition loop does NOTHING but acquire and
enqueue; a separate consumer processes/saves; a separate UI loop handles events.
The queue absorbs jitter ("a little elasticity"). And the sentence that reads like
our bug report: "If it continuously falls behind it will become a memory leak and
ultimately a crash" — a permanently-behind consumer must be REFUSED or DOWNGRADED,
not buffered forever.

**Us: PARTIAL.** The pump trio (reader/taps/stages) is a proper producer/consumer;
but OnStreamTick — the consumer — still runs ON THE UI THREAD via DispatcherTimer,
so every stall on that thread (DWM, GC, a combo box) becomes a wall-pinning event.
Our staging rings are the "elasticity"; our honest refusal (R251r) is the
downgrade path. The remaining NI lesson: the ANALYSIS work (stats, FFT frames,
envelope mips) belongs on a worker, handing the UI only the draw call.

## 6. Keysight BenchVue — the PC is the recorder, the scope is the sensor

BenchVue treats the PC app as capture/annotation/logging AROUND the instrument,
not as a mirror of its screen. Trace data recording, measurement logging, and
screen capture are first-class, decoupled from live viewing.

**Us: MISSING.** We have no run recorder (our census paste is the closest thing).
For ENF's 117 s runs, a raw run journal (ring snapshot + census lines + finals) on
disk would make every board round reproducible offline.

## 7. Rigol UltraSigma/UltraScope — the container pattern

Rigol splits PC software into a device-discovery CONTAINER (UltraSigma) and
per-instrument apps (UltraScope, UltraWave). The lesson is architectural modesty:
discovery/connection lives apart from view logic, so a new instrument doesn't
touch the UI.

**Us: PARTIAL.** EnfDevice discovery lives inside the Transport layer; the windows
reach for it directly in places. No action until instrument #2 exists — but the
seam is where to keep the cut.

## 8. ARTA — windows are the analysis, and periodicity is the contract

ARTA's real-time analyzer fixes FFT size (4k–128k), window (Uniform/Flat-top/
Hanning/Blackman3-4/Kaiser5-7), and notes DFT is exact only when the signal is
PERIODIC IN THE ANALYSIS WINDOW — otherwise a window must suppress leakage. Their
generator emits signals chosen to be periodic at the chosen FFT size (PN pink etc.).

**Us: PARTIAL.** We window (Hanning family) but nothing enforces or even checks
periodicity — a 16384-point FFT on a 50.0 Hz tone at 500 kS/s is not integer-
periodic (16384/10000 = 1.6384 cycles… i.e. 819.2 cycles), so every live spectrum
carries leakage we never quantify. A coherent-sampling check (or the POI overlap
lesson below) is cheap and honest.

## 9. VIRTINS Multi-Instrument — record length ≠ FFT size; overlap is a knob

Record length and FFT size are independent: longer records split into FFT-sized
segments with 0–99.9% OVERLAP, averaged. Their refresh claim (50 fps on a 1.6 GHz
Pentium M with scope+analyzer both live) proves the whole pipeline can be light if
the math is organized right.

**Us: MISSING.** Our FFT frames are single-shot on the visible window with no
overlap and no averaging. Overlap is also the POI fix (Anritsu): "transient signal
events occurring at the edges of a windowed sample frame will be lost" — with 50%
overlap the minimum capturable burst roughly halves. For a scope that must catch
glitches, this matters more than a bigger FFT.

## 10. Daqarta — decimation as a user-visible, documented trade

Daqarta exposes a 10× decimate factor and documents exactly what it costs (trigger
system constraints, update-rate floors). Honesty about loss is part of the product.

**Us: HAVE (the honest refusal, R251r — and the census).** Same doctrine from the
other direction.

## 11. (bonus) ThunderScope / ngscopeclient — threads by job, SIMD trigger

Open-source reference: thread 1 catches and chunks, thread 2 runs the ring + edge
trigger (one subtract + one compare per sample, checked per BLOCK), thread 3
saves; rendering GPU-accelerated but required to run on integrated graphics —
their constraint, identical to ours (HD 530).

**Us: PARTIAL.** Our pump threads match; the trigger-on-block trick (check once
per block, SIMD inside) is exactly how our firmware trigger should be structured.

## 12. (bonus) Anritsu RTSA — POI is a SPEC, with a formula

Minimum required signal duration for 100% probability of intercept:
POI = (1/Fs) × (N + W − 1 − P), P = overlapped samples. Transients shorter than
this are INVISIBLE no matter how fast you refresh. No competitor without a POI
number is honest; none of ours state one either.

**Us: MISSING (the number).** With our window and overlap = 0, a burst riding a
frame edge is silently lost — today we cannot even say how short a glitch we
guarantee to show.

## The gap table (what the hunt and the roadmap should attack)

| # | Lesson | Rival | Us | Where it bites us |
|---|--------|-------|-----|-------------------|
| 1 | Multi-level envelope mips | PulseView | one level | zoom re-walks raw stream on the UI thread |
| 2 | Filter/downsample BEFORE the wire | Saleae CIC | every sample shipped | sender ceiling eats the 3ch ladder |
| 3 | Consumer off the UI thread | NI | OnStreamTick on DispatcherTimer | every UI stall pins the wall |
| 4 | Behind-forever must refuse, not buffer | NI | rings overflow-drop (have), analysis lags | 20M pump overflow class |
| 5 | FFT record/size split + overlap + averaging | VIRTINS | single-shot, no overlap | edge transients invisible (POI) |
| 6 | Coherent-sampling check | ARTA | none | unquantified leakage in live spectra |
| 7 | Run recorder to disk | Keysight | census clipboard only | board rounds not reproducible offline |
| 8 | POI as a stated number | Anritsu | none | can't say what we guarantee to catch |
| 9 | Edge-only digital representation | Saleae | level-per-sample | PWM/digital streams waste the wire |
| 10 | Block-checked SIMD trigger | ThunderScope | per-sample firmware trigger | ISR budget at 500 kS/s |

What we already share with the best (confirmed, keep): min/max aggregation not
decimation (PicoScope), cache-sized zero-copy segments (LeCroy), honesty about
limits (Daqarta/Rigol), multi-thread pump with rings (ThunderScope).

## Sources

- picotech.com knowledge base: Oscilloscopes / Streaming mode (aggregation vs decimation, driver circular buffer, scope FIFO as backstop)
- sigrok.org/wiki/PulseView (O(log N) rendering); deepwiki.com/sigrokproject/pulseview — Data Flow Pipeline (envelope levels, mip-maps, incremental builds)
- discuss.saleae.com — "Analog filtering technical details" (CIC in FPGA, calibration filter on PC, interpolated lines); saleae.com/logic-mso (edge-only digital, "billions of transitions")
- electronicsweekly.com (2002) — X-stream architecture (packetized, cache-sized segments, on-the-fly chain); teledynelecroy.com WavePro 7 Zi-A datasheet + "DSP in Oscilloscopes" white paper (variable segment lengths matched to CPU cache)
- forums.ni.com — producer/consumer threads (multiple): the queue's elasticity, "continuously falls behind → memory leak → crash," open resources outside loops
- keysight.com BV0004A page (capture/log/record around the instrument)
- core-electronics.com.au Ultra-Sigma guide; rigolna.com (container + per-instrument apps)
- artalabs.hr ARTA user manual (windows, periodicity, FFT sizes)
- virtins.com Multi-Instrument spectrum analyzer specs (record length vs FFT size, 0–99.9% overlap, 50 fps on Pentium M)
- daqarta.com dw_0o0p (decimate factor, documented update-rate floors)
- hackaday.io ThunderScope project + logs (thread split, block trigger, iGPU requirement); electronics-lab.com TS.NET/ngscopeclient
- dl.cdn-anritsu.com white paper 11410-01138C — Understanding Key Real-Time Spectrum Analyzer Specifications (POI formula, window overlap, edge-loss figure)
