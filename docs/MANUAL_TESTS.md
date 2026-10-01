## Current card — R254-a (the control-surface round — X-Y, math, duty, and the questions answered; ~20 minutes)

**Your log convicted the X-Y bug before I even opened the code — with numbers.** The t=55-64 s episode in your paste (tick 145-160 ms, wall pinned, 930 kS/s dropping) was EXACTLY the X-Y switch: entering X-Y left the old Y-T traces attached, and X-Y's auto-range re-ranged over every stale series EVERY FRAME — a 150 ms oven per tick. That is why the view looked wrong until you cleared manually. **The fix: a display-mode change now starts the view clean** (every line detaches; X-Y and Persistence own an empty chart; returning to Y-T rebuilds as before). Same round: **the math preset change now clears line 5 first** — switching CH1→CH2 no longer breaks the tail (the old formula's history was mixing into the new one at the live position).

**Duty cycle — you were right, it was wrong.** The old law counted "fraction of samples above the running mid-level": its reference converges from the run's start (early samples misclassified forever), it has no hysteresis, and on a square whose period doesn't divide the sample rate evenly it quantizes in phase-dependent steps — exactly your 32%/36% jumping around. **The new law is what a real scope measures: edge to edge** — per cycle, the Schmitt up-crossing to down-crossing over the full period, median of the last complete cycles (the same median outvoting that fixed the frequency law in R248-3). Simulated before shipping: clean 50% reads 50.00%, 25% reads 25.00%, a startup ramp cannot bend it.

**Your questions, answered:**
- **"Shouldn't duty be 50%?"** — if your generator is truly set to a 50% square, YES, and the new law should read 50.0% steady. One physics note: duty needs roughly ≥20 samples per period to be meaningful — at 500 kS/s that means the square should be ≤ 25 kHz; faster than that, the reading quantizes (that's sampling, not a bug). **Tell me the generator's frequency and duty settings and the next paste settles it completely.**
- **Vpp 4.6 / 4.2** — the census now prints `meas=` every second (Vpp/freq/duty per channel), so we can watch both numbers' stability directly. Is 4.6 V what the source says (probe 1X)? If the generator says 5.0 Vpp, we have a front-end question; if it says 4.6, we're exact.
- **The Sync ×2/×4/×8 button** — it is DISPLAY-ONLY sin(x)/x reconstruction: it interpolates the drawn trace so edges look analog-smooth instead of stair-stepped. The measurements, cursors, recorder and DeepMeasure ALWAYS stay on the raw samples (the law). At 500 kS/s a square's edges are already dense — leave it off (×1); it is most useful at low rates with few samples on screen. It costs render points, so it is also a (small) fps knob.
- **Why is 100 k worse than 500 k?** — my hypothesis: at 500 k the constant load keeps the iGPU's clocks UP (your own WebGL experiment convicted this mechanism); at 100 k the load is light, the GPU idles between frames, and every wake-up churns. Your new census can PROVE it: run 100 k for 30 s and read g50/g95/rnd — if g50 is high and wide at 100 k while 500 k reads g50≈17, it is the clock story, confirmed.
- **The startup WARNs in your log** — the two ~1.9 s UI freezes at 20:56 are the known startup freeze (the splash question is STILL open, whenever you have one word); the "this is not json" config WARNs are the self-test's own temp fixtures (by design, not a bug).

| # | Action | Expected |
|---|--------|----------|
| 0 | Pull → close the exe → Rebuild (clean bin/obj) | builds clean |
| 1 | `tests\run-tests.bat` | `Passed: 2722   Failed: 0` (2720 + the two duty-law tests; a different number → report only the number) |
| 2 | **X-Y the honest way:** start a run in Y-T, let it fill ~5 s, switch to X-Y | the view is CLEAN immediately — no stale traces, no manual Clear — and the census's tick stays ~8 ms (the 150 ms oven is dead); switch back to Y-T → the rolling trace rebuilds cleanly |
| 3 | Same for Persistence | clean phosphor from scratch; back to Y-T clean |
| 4 | **Math switch:** run Y-T with math CH1, then switch the preset to CH2 | line 5 restarts clean — no broken tail |
| 5 | **Duty:** feed your square, read the stats panel duty for 20 s | a steady number (50.0% if the generator is 50%); the census's `meas=` shows Vpp/freq/duty per second — copy it with your answer about the generator settings |
| 6 | **The 100 k question:** one 30 s run at 100 kS/s, copy the census | g50/g95/rnd decide the GPU-clock hypothesis (compare with your 500 k lines: g50≈17) |
| 7 | **Single:** try Single on a running signal — does it capture, hold, and re-arm? | if anything misbehaves, one sentence with what you did and what it did — Single gets its own round next |

**Acceptance for this round:** rows 2-5 (the mode switches clean, math clean, duty steady) + the two answers (generator settings; the 100 k census). (Hunt: 11 found / 6 fixed / BUG-009 documented.)

# ENF OcsFFT — Manual Test Protocol

**ENF directive (2026-09-20, standing):** every time a manual test is asked
for, the request comes as a numbered card — exact steps, exact commands, the
EXPECTED result of each step, nothing else. Never a tangled wall of prose.
If a step's result differs from the expectation, report that step number
and what appeared instead.

## The self-test paste rule (ENF directive)

- `Failed: 0` → reply only "green <passed>/0".
- Failures → copy ONLY the `FAILURES (...)` block at the end of the log
  (between the last two `====` separator lines) and paste that back.
  Never paste the full log — it wastes tokens.

## Current card — R253-c (the real-data law + THE decisive FPS experiment; ~20 minutes)

**Your ruling, implemented: the scope is a REAL-DATA instrument.** The synthetic sources are retired — every enabled channel is served by the ENF board, nothing else. Gone from the UI: the Waveform selector and the Frequency/Amplitude/Offset/Duty/Noise fields on both channels (they configured the fake generators). Gone from the code: every path that fabricated samples (sine/square/noise/DC generators, the serial taps, the PAL demo, the local simulation backend) — the scope literally cannot invent data anymore. Kept: everything REAL — enable, V/div, position, coupling, probe, BW limit, invert, deskew, the whole trigger system, cursors, math, stats, deep measure, and replaying real `.enfcap` captures. A pre-R253-c saved config loads cleanly (its generator keys are ignored).

**And the FPS investigation you ordered — done properly, one layer deeper** (`docs/FPS_FORENSICS.md`): the whole path re-walked from socket to presentation, closed hypotheses separated from open ones, and — most importantly — **two new instruments ship in the census**: every second now prints `g50/g95/g99` (the frame-gap distribution's median and tail) and `gN` (the count of mega-gaps > 50 ms), plus `upd=/rnd=` (how many chart updates vs how many actual renders). Why this matters: an average of "25 fps" can mean two completely different diseases — steady frames interrupted by rare huge stalls (environmental), or a pipeline that jittery-cannot hold cadence (ours to fix). **No FPS average in history could tell them apart. This census line can.** The document names the strongest hypothesis (bimodal: steady pipeline + environmental composition gaps — every phase we can measure is small, stalls are rate-independent, GPU load rescues them), the evidence for and against it, and exactly which reading of the new numbers confirms or kills it.

**THE experiment (the decisive one — this is the run the whole investigation was built for):**

| # | Action | Expected |
|---|--------|----------|
| 0 | Pull in `D:\Projech_OcsFFT\git3` → close the exe → Rebuild (clean bin/obj) | builds clean |
| 1 | `tests\run-tests.bat` | `Passed: 2720   Failed: 0` — unchanged (the new instruments are counters, not self-tests; a different number → report only the number) |
| 2 | **The UI sweep:** the scope's channel panel shows ONLY Enable + V/div + Position per channel — no waveform/frequency/amplitude fields anywhere; a run works with the board exactly as before (channels enabled = board channels) | two lean front-end panels; nothing fake left |
| 3 | **THE decisive run, machine otherwise idle: 1ch / 500 kS/s for 60 s → then 2ch / 500 kS/s for 60 s, back-to-back in the same session.** Copy the census (Tools → Copy performance census) after both and paste both | each line now carries `g50/g95/g99 ms gN= upd= rnd=` — THE data the forensics document needs |
| 4 | Read the new numbers with me | the three readings that decide everything are in the card's acceptance row below |

**How to read row 3's numbers (the verdict table):** ① `g50` ≈ 16-33 ms with `gN` ≤ 2 and huge `g99` → **bimodal/environmental** — the pipeline's cadence is fundamentally sound, the enemy is the stall class (then the driver fix is the road and we close the FPS front that way). ② `g95/g99` growing with the channel count → **cadence failure inside the pipeline** — and `rnd=` tells us whether the renderer repeats work (fix: one batch law) or the scheduler starves. ③ `upd` >> `rnd` with `rnd` ≈ fps → SciChart's coalescing works; appends are innocent. ④ `rnd` >> fps → redundant renders — the next law round is already designed. Paste both censuses and the verdict names itself.

**Acceptance for this round:** rows 2-3 — the lean real-data UI, and the two back-to-back censuses with the new fields. (The hunt: 8 found / 3 fixed, unchanged this round; the forensics document IS this round's hunt contribution.)

