# -*- coding: utf-8 -*-
"""R666, the four Signal-Lab rows — SL-05, SL-13, SL-15, SL-22.

  SL-05 THE DAC PLANNER SOLVED THE FREQUENCY AND IGNORED THE AMPLITUDE.
        It reported 0 ppm and called the plan EXACT while saying nothing
        about the zero-order hold: the pin holds each code for a whole
        sample period, so the fundamental comes out sinc(f/fs) low —
        0.144 dB at 10 samples per cycle, 0.91 dB at 4, 2.42 dB at 2.5.
        DacClockPlan had no droop field at all. It now carries the droop,
        the pre-emphasis that would cancel it (and the headroom that
        costs), the first image and its own attenuation, and the ceiling
        that the table length and the 1 Msps spec impose TOGETHER.
  SL-13 THE LIVE PLAY CLAMP FORGOT WHAT IT DROPPED. Each tick asked the
        generator for elapsed*fs + carry samples, clamped the request at
        4096 — and then ZEROED the carry. A 50 ms stall at 192 kS/s owes
        9,600 samples, takes 4,096, and silently abandons 5,504: a
        28.7 ms slip of the time base with nothing on screen to say so.
        Generation also ran on the UI thread, inside the tick it was
        meant to feed. A bounded prefetch pump now generates ahead on one
        producer thread, the tick drains whole blocks, and every sample
        is accounted for: Generated == Drained + Dropped + Queued.
  SL-15 EVM AND MER NAMED DIFFERENT REFERENCES. EVM divided by an
        ASSUMED 1.0 and MER by the RECEIVED power, so the two numbers
        printed side by side could not both be right: MER was optimistic
        by 10log10(1+EVM^2), and on any constellation whose points are
        not all unit magnitude (APSK rings, QAM corners) EVM itself was
        wrong whenever the symbols were not uniformly distributed.
  SL-22 THE SPECTRUM SHAPER BUILT A MILLION SAMPLES IN THE CLICK
        HANDLER, O(length x lines) with both factors operator input.

The numpy references are independent: sinc droop from first principles,
EVM/MER from their textbook definitions on a synthetic 16-APSK stream,
and a full producer/consumer simulation of the pump's accounting.
"""
import io
import os
import re
import sys

import numpy as np

ROOT = os.path.abspath(os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", ".."))
SLAB = os.path.join(ROOT, "OcsFFT_Solution", "src", "OcsFFT.App", "Views", "SignalLabWindow.xaml.cs")
PUMP = os.path.join(ROOT, "OcsFFT_Solution", "src", "OcsFFT.Core", "Signals", "LivePlayPump.cs")
DAC = os.path.join(ROOT, "OcsFFT_Solution", "src", "OcsFFT.Core", "Signals", "DacClock.cs")
ARB = os.path.join(ROOT, "OcsFFT_Solution", "src", "OcsFFT.App", "Views", "ArbWaveEditorWindow.xaml.cs")
PSK = os.path.join(ROOT, "OcsFFT_Solution", "src", "OcsFFT.Core", "Signals", "PskApskMath.cs")
MM = os.path.join(ROOT, "OcsFFT_Solution", "src", "OcsFFT.Core", "Signals", "ModulationMath.cs")

PASS, FAIL = [], []


def check(cid, ok, text):
    (PASS if ok else FAIL).append(cid)
    print("[%s] %s %s" % ("PASS" if ok else "FAIL", cid, text))


def read(path):
    with io.open(path, "r", encoding="utf-8-sig") as h:
        return h.read()


def body(src, signature, stop="\n        private ", span=20000):
    start = src.index(signature)
    end = src.find(stop, start + len(signature))
    return src[start:end if 0 < end < start + span else start + span]


slab = read(SLAB)
pump = read(PUMP)
dac = read(DAC)
arb = read(ARB)
psk = read(PSK)
mm = read(MM)

# ====================================================== SL-05 ============
print("=" * 72)
print("SL-05  the planner solved WHEN the samples come out, never HOW BIG")
print("=" * 72)

for field in ("ZohDroopDb", "ZohGain", "ZohPrecompGain", "FirstImageHz",
              "FirstImageDb", "MaxInSpecFoutHz"):
    check("5a-" + field.lower(), "public double " + field + ";" in dac,
          "DacClockPlan carries %s" % field)
check("5b", dac.count("public static double ZohGain(double frequencyHz, double sampleRateHz)") == 1,
      "there is still exactly ONE owner of the sinc law (the plan calls it, it does not copy it)")
check("5c", "plan.ZohGain = ZohGain(plan.Fout, bestFs);" in dac,
      "...and the plan is filled from that one owner")
check("5d", "plan.MaxInSpecFoutHz = loopLength > 0" in dac,
      "the coupled ceiling (f = K*fs/S against the 1 Msps spec) is computed, not left to the reader")
check("5e", "ZohDroopDb" in arb and "ZohPrecompGain" in arb,
      "the editor's report prints the droop and the pre-emphasis")
check("5f", "First image" in arb,
      "...and where the first image sits")
check("5g", "double zoh = DacClock.ZohGain(plan.Fout, plan.Fs);" not in arb,
      "the editor no longer recomputes the number the plan already carries")

print("-" * 72)
print("INDEPENDENT REFERENCE (numpy): the droop the planner used to omit")
print("-" * 72)


def sinc_db(ratio):
    x = np.pi * ratio
    return 20.0 * np.log10(np.sin(x) / x)


for ratio, want in ((0.1, -0.144), (0.25, -0.912), (0.4, -2.420)):
    got = float(sinc_db(ratio))
    print("    f/fs = %.2f  ->  %+.3f dB  (%.1f samples per cycle)" % (ratio, got, 1.0 / ratio))
    check("5h-%d" % int(ratio * 100), abs(got - want) < 0.01,
          "sinc droop at f/fs = %.2f is %+.3f dB" % (ratio, got))

# the pre-emphasis cost in headroom, which the report states
g = float(np.sin(np.pi * 0.25) / (np.pi * 0.25))
cost = 100.0 - 100.0 * g
print("    at f/fs = 0.25 the table must shrink %.1f%% before it can be pre-emphasised" % cost)
check("5i", 9.0 < cost < 11.0,
      "cancelling a 0.91 dB droop costs about a tenth of full scale (%.1f%%)" % cost)

# the first image is attenuated by ITS OWN frequency, not the fundamental's
img_db = float(sinc_db(0.75))
print("    with f/fs = 0.25 the first image at 0.75*fs is %+.3f dB -- real and in the output" % img_db)
check("5j", -11.0 < img_db < -10.0,
      "the first image is %.1f dB down -- attenuated by ITS OWN frequency, not the fundamental's, "
      "and removed by nothing on this board" % img_db)
check("5j2", abs(img_db - sinc_db(0.25)) > 9.0,
      "the image's attenuation is NOT the fundamental's droop: %.2f dB apart, which is why the "
      "plan reports them separately" % abs(img_db - sinc_db(0.25)))

# ====================================================== SL-13 ============
print()
print("=" * 72)
print("SL-13  the clamp forgot the samples the stream owed")
print("=" * 72)

check("13a", "class LivePlayPump" in pump,
      "there is a pump: generation is a producer, not something the tick does between repaints")
for counter in ("Generated", "Drained", "Dropped", "Queued", "Underruns",
                "UnderrunSamples", "PacingDebtSamples"):
    check("13b-" + counter.lower(), counter in pump,
          "the pump counts %s" % counter)
check("13c", "Generated == Drained + Dropped + Queued" in pump
      or "Generated == Drained" in pump,
      "the conservation law is written down where the counters live")
check("13d", "MinChunkSamples" in pump and "DefaultMaxQueuedSamples" in pump,
      "the prefetch is BOUNDED — an unbounded queue is a memory leak with good manners")

drain = body(pump, "public List<LivePlayBlock> Drain(", stop="\n        public ", span=6000)
check("13e", "shortfall" in drain,
      "Drain reports a shortfall instead of padding")
check("13f", "new double[" not in drain,
      "Drain never fabricates samples to make the count come out right")

check("13g", "_playPump.NotePacingDebt(abandoned)" in slab,
      "the 4096 clamp now RECORDS what it abandoned")
pacing = body(slab, "private int ComputeStreamTickPoints(", span=9000)
check("13h", "_playSampleCarry = 0.0;" in pacing and "abandoned" in pacing,
      "the carry is still zeroed (the work stays bounded) but the debt is no longer invisible")
check("13h2", "NotePacingDebt" in pacing,
      "...and the abandoned samples are handed to the pump's ledger, not to nobody")
tick = body(slab, "private void OnPlayTick(", span=9000)
check("13i", "_playPair.GeneratePair(pointsPerTick)" not in tick,
      "the tick no longer generates on the UI thread")
check("13j", "TryDrainPumpPair" in slab and "TryDrainPumpSingle" in slab,
      "...it drains")
check("13k", "StartPlayPump();" in slab and slab.count("StartPlayPump();") >= 2,
      "both play paths (recipe and capture replay) start the pump")
check("13l", "_playPump.Stop();" in slab and "pumpAccount" in slab,
      "stopping prints the accounting instead of discarding the queue in silence")

print("-" * 72)
print("INDEPENDENT REFERENCE (numpy): the 50 ms stall, and conservation")
print("-" * 72)

fs = 192000.0
stall = 0.050
owed = fs * stall
taken = 4096
lost = owed - taken
slip_ms = lost / fs * 1000.0
print("    %g S/s x %g s = %.0f owed, 4096 taken, %.0f abandoned = %.1f ms of time-base slip"
      % (fs, stall, owed, lost, slip_ms))
check("13m", abs(owed - 9600.0) < 1e-9 and abs(lost - 5504.0) < 1e-9,
      "the stall arithmetic: 9,600 owed, 5,504 abandoned")
check("13n", abs(slip_ms - 28.666666) < 0.01,
      "that is a %.1f ms slip in the time base, previously unreported" % slip_ms)

# a producer/consumer simulation of the pump's own accounting
rng = np.random.default_rng(13)
chunk = 1024
max_queued = 4096
generated = drained = dropped = 0
queue = []
queued = 0
for tick_i in range(400):
    # the producer fills while there is room (single producer, whole blocks)
    while queued + chunk <= max_queued:
        queue.append(chunk)
        queued += chunk
        generated += chunk
    want = int(rng.integers(64, 4097))
    took = 0
    while queue and took + queue[0] <= want:
        blk = queue.pop(0)
        took += blk
        queued -= blk
    drained += took
stop_dropped = queued            # Stop() discards what was never drawn
dropped += stop_dropped
print("    simulated 400 ticks: generated %d, drained %d, dropped at stop %d, queued %d"
      % (generated, drained, stop_dropped, 0))
check("13o", generated == drained + dropped,
      "every generated sample is drained or accounted as dropped — nothing vanishes")
check("13p", drained > 0 and dropped >= 0 and generated > drained,
      "the queue really was non-empty at the stop, which is the case the old code hid")

# ====================================================== SL-15 ============
print()
print("=" * 72)
print("SL-15  EVM and MER named two different references")
print("=" * 72)

for src, tag in ((psk, "psk"), (mm, "qam")):
    check("15a-" + tag, "sumRef2" in src,
          "%s accumulates the power of the ideal point actually decided" % tag)
    check("15b-" + tag, "Math.Sqrt(sumE2 / sumRef2)" in src,
          "%s EVM divides by the MEASURED reference power" % tag)
    check("15c-" + tag, "10.0 * Math.Log10(sumRef2 / sumE2)" in src,
          "%s MER is reference/error — the same two quantities as the EVM beside it" % tag)
    check("15d-" + tag, "(sumR2 / n) / (sumE2 / n)" not in src,
          "%s no longer divides by the RECEIVED power" % tag)
check("15e", "public double ReferencePowerMean;" in mm and "public double ReceivedPowerMean;" in mm,
      "both powers are reported, so the difference can be seen rather than argued about")
ccdf = body(mm, "public static double[] Ccdf(", stop="\n        public ", span=5000)
check("15f", "ArgumentNullException" in ccdf and "thresholdsDb" in ccdf,
      "Ccdf refuses a null threshold list by name instead of dying as a NullReference")

print("-" * 72)
print("INDEPENDENT REFERENCE (numpy): a 16-APSK stream that sits on the inner ring")
print("-" * 72)

# 16-APSK 4+12 at gamma = 3.15, normalised to unit AVERAGE power over all
# 16 points -- the normalisation the old constant 1.0 assumed.
gamma = 3.15
inner = np.exp(1j * (np.pi / 4 + np.arange(4) * np.pi / 2))
outer = gamma * np.exp(1j * (np.arange(12) * np.pi / 6))
const = np.concatenate([inner, outer])
const = const / np.sqrt(np.mean(np.abs(const) ** 2))
print("    normalised |inner|^2 = %.4f, |outer|^2 = %.4f, average = %.4f"
      % (abs(const[0]) ** 2, abs(const[4]) ** 2, np.mean(np.abs(const) ** 2)))
check("15g", abs(np.mean(np.abs(const) ** 2) - 1.0) < 1e-12,
      "the constellation averages to unit power, so '1.0' is right ONLY on average")
check("15h", abs(abs(const[0]) ** 2 - 0.130) < 0.005,
      "an inner-ring point carries |ideal|^2 = %.3f -- an EIGHTH of the average the old code "
      "assumed for it" % (abs(const[0]) ** 2))

rng = np.random.default_rng(1515)
sym = const[rng.integers(0, 4, 4000)]            # inner ring only: the bench case
noise = 0.05 * (rng.standard_normal(sym.size) + 1j * rng.standard_normal(sym.size))
rx = sym + noise
err = rx - sym
evm_true = float(np.sqrt(np.sum(np.abs(err) ** 2) / np.sum(np.abs(sym) ** 2)))
evm_old = float(np.sqrt(np.mean(np.abs(err) ** 2)))        # reference assumed 1.0
mer_true = float(10 * np.log10(np.sum(np.abs(sym) ** 2) / np.sum(np.abs(err) ** 2)))
mer_old = float(10 * np.log10(np.mean(np.abs(rx) ** 2) / np.mean(np.abs(err) ** 2)))
print("    EVM: true %.4f%%  old(ref=1.0) %.4f%%   ratio %.3fx"
      % (100 * evm_true, 100 * evm_old, evm_true / evm_old))
print("    MER: true %.4f dB  old(received) %.4f dB   bias %+.4f dB"
      % (mer_true, mer_old, mer_old - mer_true))
check("15i", evm_true > evm_old * 2.5,
      "on inner-ring traffic the old EVM under-reported by %.2fx" % (evm_true / evm_old))
check("15j", abs(evm_true / evm_old - 1.0 / abs(const[0])) < 0.02,
      "the factor is exactly 1/|ideal| — the reference that was assumed instead of measured")
check("15k", mer_old > mer_true,
      "the old MER was optimistic (%.4f dB high)" % (mer_old - mer_true))
check("15l", abs(-20 * np.log10(evm_true) - mer_true) < 1e-9,
      "with ONE reference, MER = -20log10(EVM) identically — the consistency the pair never had")

for pct, want in ((10.0, 0.0432), (50.0, 0.9691)):
    bias = float(10 * np.log10(1 + (pct / 100.0) ** 2))
    print("    at EVM %.0f%% the received-power denominator biases MER by %+.4f dB" % (pct, bias))
    check("15m-%d" % int(pct), abs(bias - want) < 0.001,
          "10log10(1+EVM^2) = %+.4f dB at %.0f%% EVM" % (bias, pct))

# ====================================================== SL-22 ============
print()
print("=" * 72)
print("SL-22  the shaper built a million samples inside the Click handler")
print("=" * 72)

shaper = slab[slab.index("int generation = ++_spectrumGeneration;"):]
shaper = shaper[:shaper.index("\n        }")]
check("22a", "System.Threading.Tasks.Task.Run(delegate" in shaper,
      "the build runs on a worker")
check("22b", "if (generation != _spectrumGeneration) return;" in shaper,
      "a superseded build draws nothing")
check("22c", "LoadArbitraryTable" not in shaper.split("Dispatcher.BeginInvoke")[0],
      "the editor's table is replaced only after the dispatcher hop, never from the worker")
check("22d", "the table already loaded was not replaced" in shaper,
      "a failed build leaves the loaded table exactly as it was («با حفظ داده»)")
worker = shaper.split("Task.Run(delegate", 1)[1].split("Dispatcher.BeginInvoke", 1)[0]
for banned in ("Box.", "Combo", "Check.", "Text =", "UpdateStatus("):
    check("22e-" + re.sub(r"\W", "", banned.lower()), banned not in worker,
          "the worker body does not touch %r" % banned)
check("22f", "_spectrumGeneration" in slab,
      "the generation field exists")

print("-" * 72)
print("    cost model: Synthesize is O(length x lines), both operator input")
lines_n, length_n = 100, 1_000_000
print("    %d lines x %s samples = %s transcendental evaluations in one handler"
      % (lines_n, format(length_n, ","), format(lines_n * length_n, ",")))
check("22g", lines_n * length_n == 100_000_000,
      "100 lines on a 1 Msample table is 100,000,000 sin() calls on the UI thread")

print()
print("-" * 72)
print("RESULT: %d passed, %d failed" % (len(PASS), len(FAIL)))
if FAIL:
    print("FAILED: " + ", ".join(FAIL))
sys.exit(1 if FAIL else 0)
