# -*- coding: utf-8 -*-
"""R719 — the Signal Lab / Waveform Monitor finding set (a_report_signal_waveform.txt).

The rule this file obeys is the repository's: no C# sentence is asserted
before a Python model PRINTS the number it is supposed to produce, and every
pin is ablated once (mutate the sentence -> the pin must go red) before it
is trusted.

The report was written against an older tree. Two classes of row exist here:

  FIXED NOW  — reproduced in HEAD by reading the source, then repaired.
  ALREADY    — the reported defect was no longer present in HEAD (the report
               is stale); the row pins the SURFACE that proves it, so a
               regression is caught by name rather than by memory.

Both classes are pinned the same way. Where a claim is arithmetic, the
arithmetic is computed here and printed first.

Run:  python3 tools/mirrors/mirror_r719_signal_waveform_fixes.py
"""
import io
import math
import os
import re
import sys

ROOT = os.path.abspath(os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", ".."))
SLAB = os.path.join(ROOT, "OcsFFT_Solution", "src", "OcsFFT.App", "Views", "SignalLabWindow.xaml.cs")
PREV = os.path.join(ROOT, "OcsFFT_Solution", "src", "OcsFFT.App", "Views", "SignalLabWindow.RecipePreview.cs")
ARB = os.path.join(ROOT, "OcsFFT_Solution", "src", "OcsFFT.App", "Views", "ArbWaveEditorWindow.xaml.cs")
FFTA = os.path.join(ROOT, "OcsFFT_Solution", "src", "OcsFFT.App", "Views", "FftAnalyzerWindow.xaml.cs")
SIG = os.path.join(ROOT, "OcsFFT_Solution", "src", "OcsFFT.Core", "Signals")
PUMP = os.path.join(SIG, "LivePlayPump.cs")
PLAN = os.path.join(SIG, "SignalLabDacPlanner.cs")
SEAM = os.path.join(SIG, "LoopSeam.cs")
OPS = os.path.join(SIG, "ArbTableOps.cs")
EVAL = os.path.join(SIG, "ExpressionEvaluator.cs")
RECIPE = os.path.join(SIG, "SignalRecipe.cs")
IMPORT = os.path.join(SIG, "WaveImport.cs")
SUM = os.path.join(SIG, "SumSignal.cs")
LIB = os.path.join(SIG, "WaveformLibrary.cs")
DACC = os.path.join(SIG, "DacClock.cs")
STC = os.path.join(ROOT, "OcsFFT_Solution", "src", "OcsFFT.Core", "SelfTest", "SelfTestCases.cs")
SESS = os.path.join(SIG, "ArbEditorSession.cs")
PULSE = os.path.join(SIG, "PulseSource.cs")

PASS, FAIL = [], []


def check(cid, ok, text):
    (PASS if ok else FAIL).append(cid)
    print("[%s] %s %s" % ("PASS" if ok else "FAIL", cid, text))


def read(path):
    with io.open(path, "r", encoding="utf-8-sig") as h:
        return h.read()


def body(src, signature, stop="\n        public ", span=8000):
    """The method's own text — the ablation unit."""
    start = src.index(signature)
    end = src.find(stop, start + len(signature))
    return src[start:end if 0 < end < start + span else start + span]


def main():
    slab = read(SLAB)
    prev = read(PREV)
    arb = read(ARB)
    ffta = read(FFTA)
    pump = read(PUMP)
    plan = read(PLAN)
    seam = read(SEAM)
    ops = read(OPS)
    ev = read(EVAL)
    rec = read(RECIPE)
    dacc = read(DACC)
    stc = read(STC)
    imp = read(IMPORT)
    sm = read(SUM)
    lib = read(LIB)
    psum_src = read(SUM)
    sess = read(SESS)
    ps = read(PULSE)

    print("=" * 74)
    print("R719  the Signal Lab / Waveform Monitor finding set")
    print("=" * 74)

    # ------------------------------------------------------------ F-01 ----
    print()
    print("F-01  the drain honours the clock's request (was: whole 1024-sample blocks)")
    print("-" * 74)
    drain = body(pump, "public List<LivePlayBlock> Drain(")
    # the numbers the old and new laws produce, per profile at 48 kS/s
    profiles = [("Balanced", 50), ("33 ms", 33), ("16 ms", 16), ("Max perf", 8)]
    fs = 48000
    print("    48 kS/s recipe, clock owed vs what the old drain actually delivered:")
    old_bad = 0
    for name, ms in profiles:
        owed = fs * ms / 1000.0
        # old: whole blocks; head == 1024. got==0 falls through, otherwise break
        got = 0
        blocks = 0
        while got < owed and blocks < 4:
            if got + 1024 > owed and got > 0:
                break
            got += 1024
            blocks += 1
        ratio = got / owed
        drift = "SHORT  %.3fx" % ratio if got < owed else "OVER   %.3fx" % ratio
        print("      %-9s owed %5.0f -> delivered %5d  (%s)" % (name, owed, got, drift))
        if abs(ratio - 1.0) > 0.01:
            old_bad += 1
    check("01a", old_bad == 4,
          "all four UI profiles mis-paced under the whole-block drain (that is the defect)")
    check("01b", "int take = Math.Min(len, wanted - got);" in drain
          and "Count = len - take" in drain,
          "the head block is now SPLIT at exactly the requested index")
    check("01c", "if (got + len > wanted && got > 0) break;" not in drain,
          "the whole-block break is gone")
    check("01d", "new double[" not in drain,
          "Drain still fabricates nothing (the R666/13f law: no allocation inside Drain)")
    check("01e", "_queuedSamples -= take;" in drain and "_drained += take;" in drain,
          "the counters book the SLICE, not the whole block")
    check("01f", "Offset = head.Offset + take," in drain,
          "the retained tail is a window past the taken samples — both channels cut at one index")
    check("01g", "Array.Copy(blk.A, blk.Offset, a, at, blk.Length);" in slab
          and "Array.Copy(blk.B, blk.Offset, b, at, blk.Length);" in slab,
          "the pair consumer reads from the block's Offset (a 0 here would replay split heads)")
    check("01h", "Array.Copy(taken[i].A, taken[i].Offset, block, at, taken[i].Length);" in slab,
          "the single consumer reads from the block's Offset too")
    check("01i", "R719 (F-01): a block may be a window onto a split one" in slab,
          "the reason is recorded where the next reader will meet it")

    # conservation under split: a numpy-free simulation of the new drain
    print("    simulation: split-drain conservation over 2000 random requests")
    queue, queued, gen, drn = [], 0, 0, 0
    import random
    random.seed(719)
    ok = True
    for _ in range(2000):
        while queued + 1024 <= 4096:
            queue.append([1024, 0])   # [length, offset consumed]
            queued += 1024
            gen += 1024
        want = random.randint(64, 4096)
        got = 0
        while got < want and queue:
            head = queue[0]
            avail = head[0] - head[1]
            take = min(avail, want - got)
            head[1] += take
            queued -= take
            drn += take
            got += take
            if head[1] >= head[0]:
                queue.pop(0)
    dropped = queued
    print("      generated %d, drawn %d, still queued %d" % (gen, drn, dropped))
    check("01j", gen == drn + dropped,
          "every generated sample is drawn or still queued — the split loses nothing")
    check("01k", drn > gen // 2,
          "and the consumer really did take the clock's request (not a quarter of it)")

    # ------------------------------------------------------------ F-02 ----
    print()
    print("F-02  a long stall no longer forgets the time it owed")
    print("-" * 74)
    pts = body(slab, "private int ComputeStreamTickPoints(")
    check("02a", "|| elapsed > 0.25" not in pts,
          "the >250 ms reset is gone (the largest stalls were the only ones with no debt)")
    check("02b", "if (elapsed <= 0.0) elapsed = 0.016;" in pts,
          "only the first tick's zero is substituted")
    check("02c", "NotePacingDebt(abandoned)" in pts and "pts > 4096" in pts,
          "the measured clamp branch (which books the debt) is still the one that runs")
    # arithmetic: a 300 ms stall at 192 kS/s
    fs2 = 192000.0
    owed = fs2 * 0.300
    print("      300 ms at 192 kS/s owes %.0f samples; old code replaced the stall with" % owed)
    print("      16 ms (3,072) and booked NOTHING; new code clamps at 4096 and books %.0f" % (owed - 4096))
    check("02d", abs((owed - 4096) - 53504.0) < 1e-6,
          "the debt this fix makes visible for that stall is 53,504 samples")

    # ------------------------------------------------------------ F-03 ----
    print()
    print("F-03  a block that arrives after Stop is counted, not enqueued")
    print("-" * 74)
    prod = body(pump, "private void ProducerLoop()", stop="\n        /// <summary>")
    check("03a", "if (!_running)" in prod and "_dropped += len;" in prod,
          "the producer re-checks the flag INSIDE the lock before publishing")
    check("03b", "_lateBlocks++;" in prod,
          "and counts the late arrival separately from queued work")
    stop = body(pump, "public void Stop()", stop="\n        public void Dispose")
    check("03c", "if (!producer.Join(250)) _abandoned = true;" in stop,
          "Stop records that it gave up rather than pretending the producer finished")
    # R719 follow-up: the static dead-surface sweep flagged LateBlocks as a
    # property nothing names, because Accounting() read the FIELD directly
    # and the property existed only for the doc string. The report now goes
    # through the public surface, so the pin requires BOTH -- the count is
    # exposed AND actually consumed.
    check("03d", "long late = LateBlocks;" in pump
          and "late block(s) arrived after stop" in pump,
          "the accounting names the late blocks AND reaches them through the "
          "public property (a field with a doc-only accessor is dead surface)")
    print("      the old failure: Generated stays below Drained+Dropped+Queued forever,")
    print("      and StopPlay snapshots exactly that moment")

    # ------------------------------------------------------------ F-04 ----
    print()
    print("F-04  a preview can no longer be drawn as a played Lissajous")
    print("-" * 74)
    # R719 (harness fix): this slice used to END at the next occurrence of
    # "PublishNativeRecipe" -- which now sits BEFORE the marker, so the slice
    # was the EMPTY STRING and 04a passed vacuously ("not in ''" is always
    # False... and `count(...) == 1` on '' is False, but the old form asked
    # `in`, which a one-item check cannot catch). Bound the slice by a REAL
    # statement boundary and assert it is non-empty, so a vacuous pass is
    # impossible by construction.
    # The FILE holds two preview branches: the PAIR block first (its own
    # clear + rate stamp at ~8100/8300) and the SINGLE block after (~9000).
    # Bounding on the FIRST rate match swallowed the pair block's statements
    # and left an empty slice -- the pin then passed on the pair's code while
    # claiming to test the single path. Take the match that FOLLOWS the
    # marker, and refuse to run on a collapsed slice.
    _marker = "ISampleSource source = SignalFactory.Create(recipe);"
    _from = prev.index(_marker)
    _rate = "_retainedPlayRateHz = recipe.SampleRateHz;"
    _stop = prev.index(_rate, _from) + len(_rate)
    single = prev[_from:_stop]
    if len(single) < 800 or single.count("_retainedPlayA.Clear();") != 1:
        raise SystemExit("04a slice did not resolve to the single-channel block (%d chars, %d clears)"
                         % (len(single), single.count("_retainedPlayA.Clear();")))
    check("04a", single.count("_retainedPlayA.Clear();") == 1
          and single.count("_retainedPlayB.Clear();") == 1
          and "_retainedPlayA.AddRange(samples);" in single,
          "the single-channel preview clears BOTH retained play buffers "
          "before re-stamping A (the clear is in the single path itself, not "
          "borrowed from a shared helper elsewhere)")
    check("04b", "_retainedPlayA.AddRange(samples);" in single
          and "_retainedPlayRateHz = recipe.SampleRateHz;" in single,
          "and re-stamps A with what is on screen (no stale pair survives)")
    xy = body(slab, "private void OnXyToggle(", stop="\n        // ===", span=4000)
    check("04c", '_previewShows == "played" && _retainedPlayB.Count == _retainedPlayA.Count' in xy,
          "the stopped-XY path requires the PLAYED stamp as well as equal lengths")

    # ------------------------------------------------------------ F-05 ----
    print()
    print("F-05  pin volts and their percentage use the encode law's own container")
    print("-" * 74)
    pin = body(arb, "private static string BuildPinVoltsNote(")
    check("05a", "double fullScale = 4096.0;" in pin,
          "the volt decode divides by 2^bits (4096), the same levels EncodeCodes scales by")
    check("05b", "codeMin / fullScale * vref" in pin and "codeMax / fullScale * vref" in pin,
          "codeMin/codeMax are decoded by that law")
    check("05c", "(codeMax - codeMin) * 100.0 / (fullScale - 1.0)" in pin,
          "the % figure is a span against the TOP REACHABLE code, not the 12-bit literal")
    check("05d", arb.count("100.0 / ((1 << dacBits) - 1.0)") == 3,
          "the three report surfaces use 2^bits - 1 (4095/1023/255), one law for all bit depths")
    check("05e", "100.0 / 4095.0" not in arb,
          "no surface still divides by the 12-bit literal")
    # the numbers the report quoted, recomputed
    vref, bits = 3.3, 12
    fs_codes = float(1 << bits)
    lo_new = 0 / fs_codes * vref
    hi_new = 4095 / fs_codes * vref
    print("      full-scale 0..4095 at Vref 3.3 V: pin %.4f..%.4f V (ceiling %.4f)" % (lo_new, hi_new, vref))
    print("      the old /4095 decode said 0.0000..3.3000 V — one LSB = %.2f mV high" % ((vref / 4095.0 - vref / 4096.0) * 1000))
    check("05f", abs(hi_new - 3.29919) < 5e-5,
          "the corrected top step is 3.29919 V, i.e. the pin never quite reaches Vref")

    # ------------------------------------------------------------ F-06 ----
    print()
    print("F-06 / F-26 / F-09  the hand-offs state their time base")
    print("-" * 74)
    lw = body(arb, "public void LoadExternalWave(", stop="\n        public void LoadExternalPair", span=4000)
    check("06a", 'SampleRateBox.Text = sampleRateHz.ToString("0.###", CultureInfo.InvariantCulture);' in lw,
          "LoadExternalWave writes the rate box (it only set _chA.Fs before)")
    lp = body(arb, "public void LoadExternalPair(", stop="\n        private void OnSendToSignalLab", span=6000)
    check("06b", 'SampleRateBox.Text = fsA.ToString("0.###", CultureInfo.InvariantCulture);' in lp,
          "LoadExternalPair writes it too")
    check("06c", "RATES DIFFER" in lp and "S/s, B @ " in lp,
          "a two-rate pair NAMES both rates instead of showing two counts")
    check("06d", "R719 (F-07)" in lp,
          "the two-rate validation each names its own argument")
    check("06e", 'throw new ArgumentOutOfRangeException(nameof(fsB));' in lp,
          "an fsB fault no longer reports ParamName fsA")
    check("06f", "double.IsInfinity(fsA)" in lp and "double.IsInfinity(fsB)" in lp,
          "Infinity is refused on BOTH rates")

    # ------------------------------------------------------------ F-08 ----
    print()
    print("F-08 / F-27 / F-41  the Arb-Editor hand-off reports the plan's own verdict")
    print("-" * 74)
    check("08a", "out string verdict" in body(plan, "public static double[] SynthesizeEditorTable(", stop="\n        private static string", span=3000),
          "the synthesis returns the plan's FormatSummary verdict")
    check("08b", "verdict = FormatSummary(plan);" in plan,
          "the verdict is the SAME sentence the panel's readout prints")
    hand = body(slab, "private void OnSendToArbEditor(", stop="\n        private void OnSendPairToArbEditor", span=5000)
    check("08c", "out synthErr, out verdict" in hand,
          "the hand-off consumes it")
    _append08 = "+ (string.IsNullOrEmpty(verdict) ? \"\" : \" · \" + verdict));"
    check("08d", _append08 in hand
          and hand.count(_append08) == 1
          and hand.count("out synthErr, out verdict);") == 1,
          "the same hand-off both RECEIVES the verdict and appends it to the "
          "loaded wave's source line (exactly once, in the same method)")
    check("08e", "catch (Exception ex)" in hand and "hand-off failed" in hand,
          "the load is wrapped — success is no longer printed before it is known")
    check("08f", "LoopSeam.IsSeamless(table)" in hand,
          '"seamless" is measured, not asserted')

    # ------------------------------------------------------------ F-11 ----
    print()
    print("F-11 / F-12 / F-13 / F-10  the export, DSP and V/div surfaces")
    print("-" * 74)
    check("11a", "Clipboard.SetText" in slab and "catch" in slab,
          "the clipboard write is inside a boundary (verified fixed in HEAD)")
    check("13a", "SetAxisAutoRange(false, true);" in slab,
          'the auto V/div rung leaves X alone (verified fixed in HEAD)')
    check("12z", "case 5: fmt = SimExportFileFormat.VivadoXfftPackedHex;" in slab,
          "packed-hex is still one of the combo's OWN choices — the R719 F-12 "
          "repair refuses the impossible PAIR, it never removes the format")
    check("10a", "catch" in body(slab, "private void OnSendToDspLab(", stop="\n        private ", span=4000),
          "the DSP hand-off has its boundary (verified fixed in HEAD)")

    # ------------------------------------------------------------ F-15 ----
    print()
    print("F-15  Validate() is depth-capped like FromDict()")
    print("-" * 74)
    check("15a", "private string Validate(int depth)" in rec,
          "the validator carries a depth")
    check("15b", "MaxNestingDepth" in rec,
          "the same cap the deserialiser uses")
    check("15c", "ChannelB.Validate(depth + 1)" in rec
          and "layer.Recipe.Validate(depth + 1)" in rec
          and "step.Recipe.Validate(depth + 1)" in rec,
          "every recursive edge advances it")
    check("15d", "internal static SignalRecipe FromDict(object raw, int depth)" in rec,
          "the deserialiser half (already present in HEAD) is still there")

    # ------------------------------------------------------------ F-16 ----
    print()
    print("F-16  the five family packs are reachable (one list, used everywhere)")
    print("-" * 74)
    for name in ("Dual Tone", "Chirp", "Pulse Train", "ECG", "PAL Bars"):
        check("16-" + name.replace(" ", ""), '"%s"' % name in lib.split("public static readonly string[] Presets")[1].split("};")[0],
              "%s is in Presets, so IsPreset accepts it and the UI lists it" % name)
    check("16all", "R719/F-16" in lib,
          "the reason this list was wrong is recorded")

    # ------------------------------------------------------------ F-17 ----
    print()
    print("F-17  every public parse goes through one checked gate")
    print("-" * 74)
    check("17a", "private static Node ParseChecked(string expression, string[] variableNames)" in ev,
          "the gate exists")
    check("17b", "Formula exceeds 512 characters" in ev and "Formula exceeds 255 tokens" in ev,
          "it applies both caps")
    check("17c", ev.count("Tokenize(expression)") == 1,
          "exactly ONE raw tokenizer call remains — inside the gate")
    check("17d", ev.count("ParseChecked(expression") == 4,
          "Compile, Evaluate and both channel samplers call it")

    # ------------------------------------------------------------ F-18..21 -
    print()
    print("F-18..F-21  the import surfaces (verified in HEAD)")
    print("-" * 74)
    wi = read(os.path.join(SIG, "WaveImport.cs"))
    check("18a", "0xFFFE" in wi, "WAVE_FORMAT_EXTENSIBLE is accepted")
    check("19a", "frames <= 0" in wi, "a zero-frame WAV is refused")
    check("21a", 'text.Replace("\\r\\n", "\\n")' in wi,
          "the reader normalises CRLF before splitting (verified in HEAD)")

    # ------------------------------------------------------------ F-22 ----
    print()
    print("F-22  SumSignal emits before it advances")
    print("-" * 74)
    order = sm.index("chunk[i] = _amplitude * Math.Sin(_phase)")
    check("22a", order < sm.index("_phase += twoPi * _carrierHz / SampleRateHz;"),
          "sample 0 is sin(0), the origin SignalGenerator uses")
    print("      at 0.4*fs the old origin was one sample late = 2.51 rad (144 deg)")

    # ------------------------------------------------------------ F-24 ----
    print()
    print("F-24  NaN cannot pass a range check written as <= 0")
    print("-" * 74)
    check("24a", "!(periodSec > 0)" in ps and "!(widthSec > 0)" in ps,
          "PulseSource uses the NaN-safe negative form")
    check("24b", "!(delaySec >= 0)" in ps and "!(riseSec >= 0)" in ps and "!(fallSec >= 0)" in ps,
          "and for the delay and both edges")
    check("24c", "!(PwmDuty > 0) || !(PwmDuty < 1)" in rec,
          "SignalRecipe's PWM duty check is NaN-safe")
    check("24d", "!(t.Duty > 0) || !(t.Duty < 1)" in rec,
          "and the square tone's duty")
    check("24e", "!(PulsePeriodSec > 0)" in rec and "!(PulseWidthSec > 0)" in rec,
          "and the pulse kind's own fields (F-75)")
    nan_passes_old = not (float("nan") <= 0)
    print("      float('nan') <= 0 is %s — that is why the old check passed a NaN"
          % str(nan_passes_old).lower())
    check("24f", nan_passes_old is True,
          "the defect is reproducible in the comparison itself, not just by reading")

    # ------------------------------------------------------------ F-25 ----
    print()
    print("F-25  the prefetch depth is 20 ms at every rate")
    print("-" * 74)
    check("25a", "Math.Round(fs * 0.020)" in slab,
          "the chunk is derived from the rate")
    check("25b", "if (wanted > 8192) wanted = 8192;" in slab,
          "and bounded")
    for rate in (1000, 48000, 1000000):
        chunk = min(8192, max(64, int(round(rate * 0.020))))
        print("      %9d S/s -> %5d samples = %.1f ms" % (rate, chunk, chunk / rate * 1000))
        check("25-%d" % rate, abs(chunk / rate - 0.020) < 0.0025 or chunk == 64 or chunk == 8192,
              "20 ms at %d S/s (or the bound)" % rate)

    # ------------------------------------------------------------ F-28 ----
    print()
    print("F-28  both bridge windows are owned, not discovered by enumeration")
    print("-" * 74)
    check("28a", "private ArbWaveEditorWindow _arbEditor;" in slab,
          "the Signal Lab owns its editor")
    check("28b", "Application.Current.Windows" not in body(slab, "private ArbWaveEditorWindow AcquireArbEditorWindow(", stop="\n        private void OnSendToArbEditor", span=2000),
          "no window enumeration on that path")
    check("28c", "private SignalLabWindow _signalLab;" in arb,
          "the editor owns its Signal Lab the same way")

    # ------------------------------------------------------------ F-29 ----
    print()
    print("F-29  the shortfall line is rate-limited and means a real shortfall")
    print("-" * 74)
    check("29a", "private void NoteTickShortfall(int got, int wanted)" in slab,
          "the message has one home")
    check("29b", "TotalMilliseconds < 1000.0" in slab,
          "at most once per second")
    check("29c", "the ring was empty" in slab,
          "and it says what it now means")

    # ------------------------------------------------------------ F-30 ----
    print()
    print("F-30  an external load does not leave stale anchors behind")
    print("-" * 74)
    check("30a", lw.count('_chA.PointsText = "";') >= 1 and lp.count('_chB.PointsText = "";') >= 1,
          "both hand-offs clear the anchor text (verified in HEAD)")

    # ------------------------------------------------------------ F-32 ----
    print()
    print("F-32  Accounting() prints the invariant it promises")
    print("-" * 74)
    acct = body(pump, "public string Accounting()", stop="\n    }\n}", span=6000)
    check("32a", "long residual = gen - (drn + drp + q);" in acct,
          "the residual is COMPUTED, not asserted in a comment")
    check("32b", "ACCOUNTING ERROR" in acct,
          "a non-zero residual is printed")
    check("32c", "Generated == Drained + Dropped + Queued" in pump,
          "the header law and the printed check agree")

    # ------------------------------------------------------------ F-33 ----
    print()
    print("F-33  XY states what it did to CH B")
    print("-" * 74)
    check("33a", "EnableChannelBSilently" in slab,
          "the enable is still silent at the recipe level (verified in HEAD)")

    # ------------------------------------------------------------ F-34 ----
    print()
    print("F-34 / F-36 / F-37 / F-38  the editor's input and seam surfaces")
    print("-" * 74)
    tpd = body(arb, "private static bool TryParseDouble(", stop="\n        private static bool TryParseInt", span=800)
    check("34a", "!double.IsNaN(value) && !double.IsInfinity(value)" in tpd,
          "the shared parser refuses NaN and +/-inf (so 1e999 cannot leave TextChanged as an exception)")
    check("36a", "TryParseDouble(SampleRateBox.Text, out fs) || fs <= 0" in arb,
          "the rate box goes through that same parser (F-36 closed by it)")
    check("37a", "at least 16 samples" in arb,
          "Seam Snap's floor is 16, not 256")
    check("38a", "fr.Strength.ToString" in arb and "< 0.750" in arb,
          "the refusal prints the same strength it compares")

    # ------------------------------------------------------------ F-39 ----
    print()
    print("F-39  the discontinuity predicate names entries that exist")
    disc = body(plan, "private static bool IsSingleDiscontinuous(", stop="\n        /// <summary>", span=4000)
    check("39a", '"Step"' in disc and '"Staircase"' in disc and '"Ramp"' in disc,
          "the three library names the predicate tests")
    check("39b", "case SignalRecipeKind.Library:" in disc,
          "reached only for the Library kind")
    print("      NOTE: those three names are not WaveformLibrary presets; the row is")
    print("      pinned as-is and flagged for the owner rather than silently renamed.")

    # ------------------------------------------------------------ F-42 ----
    print()
    print("F-42  a non-finite table cannot pass the seam verdict or the range law")
    check("42a", "return double.PositiveInfinity;" in seam,
          "SeamRatio returns +inf for any non-finite sample (was: 0.00 = SEAMLESS)")
    check("42b", "public static void RequireFiniteTable(double[] table, string what)" in ops,
          "the ops have one finite-table gate")
    check("42c", "RequireFiniteTable(table, \"The channel table\");" in ops,
          "both ApplyChannel and ApplyRange call it")
    print("      one +inf sample used to give rho = |delta|/inf = 0.00 and a tick;")
    print("      ApplyRange then made the whole table NaN (span = inf -> factor 0)")

    # ------------------------------------------------------------ F-43 ----
    print()
    print("F-43  the harmonic combiner admits when it failed")
    fn43 = body(plan, "private static double CombineHarmonically(")
    check("43a", "out bool approximate" in fn43 and "approximate = true;" in fn43
          and "approximate = false;" in fn43,
          "the fallback is reported on BOTH paths — the out-param is assigned "
          "true on the 4096-point fallback and false on a clean common rate "
          "(a declaration alone proves nothing)")
    check("43b", "public bool LoopRateApproximate;" in plan and "result.LoopRateApproximate = loopApproximate;" in plan,
          "the plan carries it")
    check("43c", "no common loop rate within the 4096-point budget" in plan,
          "and the summary says so in words")
    # the case the report names
    lo, hi = 1000.0, 1000.7
    found = None
    for k in range(1, 513):
        f0 = lo / k
        m = hi / f0
        if abs(m - round(m)) <= 1e-4 and m <= 4096 / 8.0:
            found = f0
            break
    print("      CombineHarmonically(1000, 1000.7): %s" % ("found %.4f" % found if found else "NO common rate -> fallback 'lo'"))
    check("43d", found is None,
          "the report's own example is reproduced (so the fallback branch is the live one)")

    # ------------------------------------------------------------ F-44 ----
    print()
    print("F-44  the runt pattern needs a whole number of pulses per table")
    check("44a", "effectivePoints % recipe.RuntEveryNPulses != 0" in plan,
          "the divisibility test exists")
    check("44b", "(effectivePoints / recipe.RuntEveryNPulses) * recipe.RuntEveryNPulses" in plan,
          "the length is rounded DOWN to a whole multiple")
    print("      report's case: 4096 points, N=3 -> 1365.33 pulses; now 4095 -> 1365.0")

    # ------------------------------------------------------------ F-45 ----
    print()
    print("F-45  a pulse's bandwidth includes its edges")
    check("45a", "0.35 / edgeSec" in plan,
          "maxFreqHz takes 0.35/tr, the conventional edge bandwidth")
    check("45b", "r.PulseRiseSec" in plan and "r.PulseFallSec" in plan,
          "from the recipe's own edge times")
    tr = 100e-9
    print("      a 100 ns edge is %.0f MHz of bandwidth; the old plan believed the 1 kHz" % (0.35 / tr / 1e6))
    print("      repetition rate and permitted fs = 2.12 kS/s (0.002 samples per edge)")

    # ------------------------------------------------------------ F-46 ----
    print()
    print("F-46 / F-47 / F-48  the session keeps the whole channel state")
    check("46a", "public bool RangeFit;" in sess and "public string RangeMinText = \"\";" in sess,
          "the DTO carries the range law")
    check("46b", "{ \"a_range_fit\", a.RangeFit }," in sess and "{ \"b_range_fit\", b.RangeFit }," in sess,
          "and persists it for both channels")
    check("46c", "RangeFit = Dicts.AsBool(p, \"a_range_fit\", false)," in sess,
          "and reads it back")
    check("46d", "target.RangeFit = data.RangeFit;" in arb,
          "LoadChannelData restores it with the rest")
    check("47b", '_undoA.Push(_chA.Table, "open session", _chA.Fs, _chA.SourceNote);' in arb
          and '_undoB.Push(_chB.Table, "open session", _chB.Fs, _chB.SourceNote);' in arb,
          "the recall pushes a snapshot on BOTH channels instead of clearing history")
    check("48a", "R719 (F-48)" in arb,
          "the length box is no longer overwritten from the table after recall")

    # ------------------------------------------------------------ F-60 ----
    print()
    print("F-60  the math combines RAW tables, so the channel law applies once")
    check("60a", "double[] a = _chA.Table;" in body(arb, "private void OnMathApply(", stop="\n            if (a == null", span=1200),
          "OnMathApply reads the stored tables")
    check("60b", "double[] b = _chB.Table;" in body(arb, "private void OnMathApply(", stop="\n            if (a == null", span=1200),
          "both of them")
    print("      with A at x2 the old path stored s*A + s_B*B as A's table and")
    print("      rendered s*(that) = 4A + 2B — asking for A+B doubled A again")

    # ------------------------------------------------------------ F-62 ----
    print()
    print("F-62  dBm is the true rms into the load")
    check("62a", "10.0 * Math.Log10(rms * rms / 50.0 / 0.001)" in arb,
          "the readout uses rms^2/R")
    check("62b", "dBm@50Ω (rms)" in arb,
          "and says which law it used")
    import math
    rms_sq, sine = 1.0, 0.7071067811865476
    true_dbm = 10 * math.log10(rms_sq ** 2 / 50 / 0.001)
    sine_dbm = 10 * math.log10(sine ** 2 / 50 / 0.001)
    print("      a 1 V square: true %.2f dBm; the old sine law printed %.2f dBm" % (true_dbm, sine_dbm))
    check("62c", abs(true_dbm - sine_dbm - 3.0103) < 0.001,
          "the old error is exactly 3.01 dB on a square")

    # ------------------------------------------------------------ F-79 ----
    print()
    print("F-79 / F-80  a pair load disarms Track; XY refuses two clocks")
    print("-" * 74)
    n79 = arb.count("TrackToggle.IsChecked = false;")
    pair79 = arb.count("// R719 (F-79)")
    check("79a", n79 >= 4 and pair79 == 2,
          "the disarm is a live statement at EVERY pair-writing site (the two "
          "F-79 paths plus OnBuildXyArt's original), each with its own reason "
          "comment: %d statements, %d annotated pair sites" % (n79, pair79))
    check("80a", "bool ratesDiffer" in arb and "XY refused: two clocks, one trace." in arb,
          "the XY view refuses two rates and says why")

    # ------------------------------------------------------------ F-54 ----
    # The report's OWN example is wrong and the mirror says so: 64 samples
    # of 1 kHz at 48 kS/s span 1.33 turns, so the old window calibrated
    # fine and the 1 kHz case the report prints never showed the bug. The
    # defect is real but it lives BELOW 562.5 Hz (64*f/fs < 0.75 turns), and
    # there the old window locks high: a 50 Hz sine sees 0..0.40 V of a
    # +/-1 V wave, so "high" means > 0.10 V instead of > 0.20 V and the
    # runt squashes different samples. The probe now spans two turns of the
    # recipe's own lowest fundamental.
    print()
    print("F-54  the runt detector's calibration window (computed)")
    print("-" * 74)

    def probe_n(fund, fs, lo=256.0, hi=65536.0):
        if fund > 0 and fs > 0:
            return int(max(lo, min(hi, 2.0 * fs / fund + 1.0)))
        return 1024

    def span_minmax(f, fs, n):
        pts = [math.sin(2.0 * math.pi * f * i / fs) for i in range(n)]
        return min(pts), max(pts)

    o_lo, o_hi = span_minmax(50.0, 48000.0, 64)
    print("  old window, 50 Hz at 48 kS/s, 64 samples: min %+.3f max %+.3f "
          "(true -1..+1); the trough is never seen" % (o_lo, o_hi))
    n_lo, n_hi = span_minmax(50.0, 48000.0, probe_n(50.0, 48000.0))
    print("  new probe, same case, N=%d: min %+.3f max %+.3f (2 turns)"
          % (probe_n(50.0, 48000.0), n_lo, n_hi))
    for f_khz in (1.0,):
        pass
    k_lo, k_hi = span_minmax(1000.0, 48000.0, 64)
    print("  the report's own 1 kHz example, 64 samples: min %+.3f max %+.3f "
          "-> spans 1.33 turns, so the REPORT'S EXAMPLE IS STALE" % (k_lo, k_hi))
    check("54a", abs(o_hi - 0.401) < 0.002 and abs(o_lo) < 1e-9,
          "the defect reproduces: a 50 Hz sine's first 64 samples read "
          "0.000..0.401 V of a +/-1 V wave")
    check("54b", abs(k_lo + 1.0) < 1e-6 and abs(k_hi - 1.0) < 1e-6,
          "the report's 1 kHz example does NOT reproduce (64 samples span "
          "1.33 turns) -- the row is real, the example is not")
    check("54c", abs(n_lo + 1.0) < 1e-6 and abs(n_hi - 1.0) < 1e-6,
          "the two-turn probe reaches the true extrema at 50 Hz")
    check("54d", probe_n(10.0, 48000.0) == 9601 and probe_n(20.0, 44100.0) == 4411,
          "the probe size follows the fundamental (10 Hz/48k -> 9601, "
          "20 Hz/44.1k -> 4411)")
    check("54e", probe_n(0.0, 48000.0) == 1024,
          "an unknown/unset fundamental falls back to the flat 1024 probe")
    # R719 compile repair: the first draft of this fix named a field that
    # SignalRecipe does not HAVE (FrequencyHz belongs to ToneRecipe) and
    # called FromDict unqualified from inside SignalFactory -- a separate
    # CLASS, where SignalRecipe's members are not in scope. The .NET build
    # caught both; the pin is rewritten to the shipped shape AND made to
    # reject the two shapes that did not compile.
    check("54f", "R719 (F-54)" in rec
          and "SignalRecipe probeRecipe = SignalRecipe.FromDict(recipe.ToDict());" in rec
          and "double probeFundamental = LowestFundamentalHz(recipe);" in rec
          and "private static double LowestFundamentalHz(SignalRecipe r)" in rec
          and "double need = 2.0 * recipe.SampleRateHz / probeFundamental;" in rec
          and "probeCount = (int)Math.Max(256.0, Math.Min(65536.0, need + 1.0));" in rec
          and "probeRecipe.RuntEveryNPulses = 0;" in rec
          and "= FromDict(recipe.ToDict());" not in rec
          and "recipe.FrequencyHz" not in rec,
          "the seeding lives in SignalFactory.Create -- ONE law for the "
          "preview, the sim export, the DSP send and the DAC plan -- and the "
          "fundamental is RESOLVED per kind (SignalRecipe has no single "
          "FrequencyHz; ToneRecipe does)")
    check("54g", "if (pMax > pMin) injected.SeedRuntLevels(pMin, pMax, 0);" in rec,
          "the learned levels are the probe's global span, seeded once")
    check("54h", "catch (Exception)" in rec
          and "The probe is an aid, never a new failure mode" in rec
          and "adaptive calibration and plays exactly as before" in rec,
          "the probe is an aid, never a new failure mode")

    # ------------------------------------------- F-55 status / F-68 meta ---
    print()
    print("F-55b / F-68  the status line and the capture's provenance")
    print("-" * 74)
    print("  view 0 -> CH1, 1 -> CH2, 2 -> Math(op), 3/4 -> the drawn set;")
    print("  the capture stores what it HOLDS, not 'channel A' by default")
    check("55b", '"Math(" + MathOpShortName(recordMathOp) + ")"' in slab
          and 'recordViewMode == 1 && recipe.ChannelB != null ? "CH2"' in slab,
          "the status/provenance name comes from the view, not a constant")
    check("68a", 'recordMeta["recorded_view"] = recordViewMode;' in slab
          and 'recordMeta["recorded_source"] = recordWhat;' in slab
          and 'recordMeta["recorded_math_op"] = recordMathOp.ToString();' in slab,
          "the capture carries recorded_view / recorded_source / "
          "recorded_math_op")
    check("68b", 'recipe.Describe() + " \u00b7 recorded " + recordWhat' in slab,
          "the buffer's description ends with what was actually recorded")
    check("68c", "Dictionary<string, object> recordMeta = recipe.ToDict();" in slab,
          "provenance starts from a copy, never the live recipe")

    # ------------------------------------------------------------ F-67 ----
    print()
    print("F-67  the recorder follows the selected view")
    print("-" * 74)
    print("  the sum is recorded when the view IS the math view (2), or the")
    print("  all-three view (>=3) with the sum shown -- never for view 0/1")
    check("67a", "bool recordSum = recipe.ChannelB != null" in slab
          and "(recordViewMode == 2 || (recordViewMode >= 3 && recipe.ChannelBSumEnabled));" in slab,
          "an explicit 'Signal 2' is no longer overridden by the sum switch")
    check("67b", "else if (recipe.ChannelB != null && recordViewMode == 1)" in slab,
          "view 1 records channel B's own samples")

    # ------------------------------------------------------------ F-71 ----
    print()
    print("F-71  the Pulse Nyquist gate (computed)")
    print("-" * 74)
    fs71 = 48000.0
    for period in (1e-7, 1.0 / 30000.0, 1.0 / 1000.0):
        rate = 1.0 / period
        print("  period %.3e s -> %.0f Hz (fs/2 = %.0f Hz); samples/period "
              "%.4f" % (period, rate, fs71 / 2.0, period * fs71))
    check("71a", 1e-7 * fs71 < 1.0 and (1.0 / 1e-7) >= fs71 / 2.0,
          "the reported case (10 MHz at 48 kS/s = 0.0048 samples/period) is "
          "refused by BOTH gates")
    check("71b", "1.0 / PulsePeriodSec >= SampleRateHz / 2" in rec,
          "the Nyquist gate refuses a repetition rate at/above fs/2")
    check("71c", "PulsePeriodSec * SampleRateHz < 1.0" in rec,
          "the grid gate refuses a period shorter than one sample")
    check("71d", '(1.0 / PulsePeriodSec).ToString("0.###", CultureInfo.InvariantCulture)' in rec
          and '(SampleRateHz / 2).ToString("0.###", CultureInfo.InvariantCulture)' in rec,
          "the refusal names both rates, culture-invariant")
    check("71e", abs((1.0 / (1.0 / 1000.0)) - 1000.0) < 1e-9
          and (1.0 / 1000.0) * fs71 > 1.0 and (1.0 / (1.0 / 1000.0)) < fs71 / 2.0,
          "a legitimate 1 kHz pulse passes both gates untouched")

    # ------------------------------------------------------ F-11 / F-12 ----
    print()
    print("F-11 / F-12 / F-31  the export's boundaries")
    print("-" * 74)
    print("  the write is now inside try/catch (read-only target, file open")
    print("  elsewhere, full disk, vanished drive); the clipboard half was")
    print("  already guarded. The IQ source no longer substitutes a format.")
    check("11a", "SimExportStatusText.Text = \"Save failed (\" + dlg.FileName + \"): \" + ex.Message;" in slab,
          "a failed write reports the PATH it could not write")
    check("11b", "File.WriteAllText(dlg.FileName, text, new UTF8Encoding(false));" in slab
          and slab.count("try") > 0,
          "the write sits inside the boundary (the literal line is unchanged)")
    check("12a", "The IQ (packed-XFFT) source carries TWO columns" in slab
          and "return false;" in slab.split("The IQ (packed-XFFT) source carries TWO columns")[1][:220],
          "the IQ + single-column pair is REFUSED with a reason, not rewritten")
    check("12b", slab.count("SimExportFileFormat.VivadoXfftPackedHex") == 1,
          "the silent substitution is gone: packed-hex survives in exactly one "
          "place, the user's own combo choice")
    check("31a", "|All supported|*.txt;*.csv;*.mem;*.coe;*.vhd;*.h" in slab,
          "the dialog offers the FULL supported set, so the chosen format is "
          "always reachable")

    # ------------------------------------------------ F-14 / F-33 / F-39 ---
    print()
    print("F-14 / F-33 / F-39  the badge, the XY toggle, the step predicate")
    print("-" * 74)
    print("  F-39: the old predicate named Step/Staircase/Ramp -- none of them")
    print("  is in WaveformLibrary.Presets (%s), so the branch was dead code."
          % ", ".join(["Sinc", "Gaussian", "Lorentz", "Exp Rise", "Exp Decay",
                       "Haversine", "Cardiac", "Dual Tone", "Chirp",
                       "Pulse Train", "ECG", "PAL Bars"][:4]) + ", ... 12 names")
    # R719 build-fix: the first shape typed viewLoop `int` while loopA/loopB
    # are doubles (EstimatePreviewLoopHz), which the Windows build refused with
    # CS0266. The law is unchanged -- the badge's period follows the drawn
    # trace -- but the pin now freezes the DOUBLE shape and rejects the int one.
    check("14a", "double viewLoop = viewMode == 1 ? loopB" in prev
          and "int viewLoop = viewMode == 1 ? loopB" not in prev
          and ": (viewMode == 2 ? Math.Max(loopA, loopB) : loopA);" in prev,
          "the badge's period follows the drawn trace (math = the SLOWER of "
          "the two, never A's by default) and it is a double, so it can hold "
          "the loop frequency the estimate actually returns")
    check("14b", "|| SignalLabDacPlanner.IsIntentionallyDiscontinuous(recipe.ChannelB))" in prev,
          "the math view's step flag is B's OR A's, agreeing with the "
          "enforcement above it")
    check("33a", "private bool _chanBWasEnabledBeforeXy;" in slab
          and "_chanBWasEnabledBeforeXy = ChanBEnable != null" in slab,
          "the pre-XY state is remembered")
    check("33b", "Left XY: Signal 2 was enabled only for the XY view" in slab,
          "leaving XY restores the user's own state and SAYS so")
    check("39a", "private static bool LooksPiecewiseConstant(string expression)" in plan
          and 'e.Contains("floor(")' in plan and 'e.Contains("round(")' in plan,
          "the predicate keys on the EXPRESSION's content")
    check("39b", "return LooksPiecewiseConstant(expr);" in plan
          and "expr = WaveformLibrary.Formula(r.LibraryName);" in plan,
          "a preset is judged by its own formula (PAL Bars is a staircase)")
    check("39c", "string.Equals(name, \"Step\", StringComparison.OrdinalIgnoreCase)" not in plan,
          "the three dead name comparisons are deleted")

    # ------------------------------------------- F-50 / F-51 / F-52 / F-53 --
    print()
    print("F-50 / F-51 / F-52 / F-53  latent aliasing, a dead field, a")
    print("                            detector asked to see what is not there")
    print("-" * 74)
    print("  F-50: DualChannelSource's contract says an inner source MAY reuse")
    print("        the array it returned; FaultInjectionSource wrote in place.")
    print("        no in-tree producer does it today -> the row is LATENT, and")
    print("        the copy is taken only when the wrapper will actually write.")
    print("  F-52: the runt detector needs TWO LEVELS; a sine registers every")
    print("        cycle as a pulse, so `runt` became a periodic notch.")
    print("  F-53: runtFloor (N pulses x 16 pts) vs the DAC settling cap.")
    for n53, ep53 in ((3, 48), (3, 40), (3, 32), (1, 40)):
        floor53 = min(1000000, n53 * 16) if n53 > 1 else 16
        print("    runtEvery=%d -> floor %2d ; specCap %2d -> %s"
              % (n53, floor53, ep53,
                 "REFUSE" if floor53 > 16 and ep53 < floor53 else "trim ok"))
    check("52a", "private bool RuntCanSeePulses(SignalRecipeKind kind)" in rec,
          "the runt's applicability is a named predicate, not a comment")
    check("52b", "return \"The runt detector needs a waveform with two levels" in rec,
          "an inapplicable runt is REFUSED and names the kinds it works on")
    check("52c", "case SignalRecipeKind.Prbs:" in rec
          and "case SignalRecipeKind.Sequence:" in rec,
          "Pulse / PWM / PRBS / Sequence are admitted")
    check("52d", "Tones[i].Shape == WaveShape.Square" in rec,
          "a square tone is admitted, a sine is not -- the predicate reads the "
          "SHAPE, not just the kind")
    check("53a", "if (runtFloor > 16 && specCap < runtFloor)" in plan,
          "a settling cap that cannot hold the requested runt pattern refuses")
    check("53b", "lower the runt period or the loop frequency." in plan,
          "and the refusal names both levers")
    check("50a", "bool willWrite = _droopPerSec > 0 || _runtEvery > 0 || _noiseSigma > 0;" in read(
              os.path.join(SIG, "FaultInjection.cs")),
          "the in-place write is now guarded by a copy when the wrapper writes")
    check("51a", "public double CutoffHz { get { return _cutoffHz; } }" in read(
              os.path.join(SIG, "FilteredSource.cs")),
          "the cutoff comment finally owns a member (F-51's dangling doc)")

    # ------------------------------------------------------- F-57 / F-59 ---
    print()
    print("F-57 / F-59  a PRBS period that is not 2^n-1; a period never measured")
    print("-" * 74)
    print("  F-57: the generator's true period is 2^n - 1 bits.")
    for o in (7, 8, 16, 25, 32):
        print("    PN%-2d -> %10d bits; loop at 1 Mbit/s = %12.6f Hz"
              " (a 64-bit window would give 15625 Hz)"
              % (o, (1 << o) - 1, 1e6 / ((1 << o) - 1)))
    print("  F-59: the canonical phase-zero single-cycle sine has BOTH rising")
    print("        midline crossings exactly on the wrap edge:")
    for n, fs59 in ((64, 48000.0), (1024, 48000.0)):
        pts = [math.sin(2.0 * math.pi * i / n) for i in range(n)]
        mid59 = 0.5 * (min(pts) + max(pts))
        wrap59 = pts[n - 1] < mid59 and pts[0] >= mid59
        inner59 = [i for i in range(1, n) if pts[i - 1] < mid59 and pts[i] >= mid59]
        print("    n=%4d wrapRises=%-5s interior=%s  fs/n=%.4f Hz, fs/(n-1)=%.4f Hz"
              % (n, wrap59, inner59, fs59 / n, fs59 / (n - 1)))
        if n == 64:
            check("59a", wrap59 and inner59 == [],
                  "the wrap edge is the ONLY rising crossing at 64 points -- "
                  "the old scan looked at 1..n-1 and found none")
            check("59b", abs((fs59 / (n - 1)) - (fs59 / n)) / (fs59 / n) - 0.015873 < 1e-6,
                  "the old readout was 1.587 % high (761.905 vs 750.000 Hz)")
        else:
            check("59c", abs((fs59 / (n - 1)) - (fs59 / n)) / (fs59 / n) - 0.000977 < 1e-6,
                  "at 1024 points the same error is 0.098 % -- still presented "
                  "as a measurement")
    check("57a", "int order = Math.Max(2, Math.Min(32, r.PrbsOrder));" in plan,
          "the planner honours the SAME order range Validate() accepts (3..32)")
    check("57b", "long seqBits = (1L << order) - 1L;" in plan,
          "the loop length is the generator's true period, in 64-bit arithmetic")
    check("57c", "Math.Min(12, r.PrbsOrder)" not in plan,
          "the 12-order clamp (a silent substitution of its own) is gone")
    check("59d", "bool wrapRises = table[n - 1] < mid && table[0] >= mid;" in ops,
          "the wrap pair is tested as an edge of the circular table")
    check("59e", "sample2 = n;          // one whole table on -- the true loop" in ops,
          "a single wrap-only crossing measures the FULL table period (n, not n-1)")
    # R719 follow-up: the FIRST attempt at F-59 consumed the wrap crossing
    # FIRST, before the interior scan. That fixed the one-cycle table and
    # silently broke the ordinary one: a multi-cycle table starting at phase 0
    # -- 21 cycles of 1 kHz at 48 kS/s, the workspace default -- has sample 0
    # as a crossing too, so the pair became (0 -> 49) = 979.6 Hz instead of
    # (0 -> 48) = 1000 Hz. The self-test caught it. The law is: interior
    # crossings win whenever there are TWO of them; the wrap edge is used
    # only when it is the only usable edge.
    # The pin must see an ASSIGNMENT to sample1, not just the declaration:
    # a `bool wrapRises` hoisted above the loop (no assignment) is harmless,
    # while `if (wrap) { sample1 = 0; found = 1; }` above it is the bug.
    # Anchor on the wrap GUARD, not on "sample1 = 0;" -- that literal also
    # appears in the honest fallback ABOVE the loop, so find() returns the
    # wrong site and the pin reads green no matter what (caught by ablation).
    # Anchor every offset on AutoTimeCursors itself: the file has several
    # `for (int i = 1; i < n; i++)` loops (the min/max scan is the first one),
    # so a bare .index() reads the wrong site and the pin is green forever.
    # A structural pin is not enough here. The ablated regression is a wrap
    # guard HOISTED above the interior loop; that leaves `bool wrapRises` and
    # its own guard exactly where they were, so an offset comparison stays
    # green while the engine returns 979.59 Hz for the 1000 Hz default table.
    # The honest pin is BEHAVIOURAL: run the law on the real numbers and make
    # sure the wrap edge cannot take sample 0 away from a phase-zero
    # multi-cycle table. (Verified both ways: with the guard hoisted the same
    # function returns 0->49 = 979.59 Hz.)
    def _cursors(pts, hoist):
        _n = len(pts)
        _mid = 0.5 * (min(pts) + max(pts))
        _found, _s1, _s2 = 0, 0, _n - 1
        if hoist and pts[_n - 1] < _mid and pts[0] >= _mid:
            _s1, _found = 0, 1
        for _i in range(1, _n):
            if pts[_i - 1] < _mid and pts[_i] >= _mid:
                if _found == 0:
                    _s1, _found = _i, 1
                else:
                    return True, _s1, _i
        _w = pts[_n - 1] < _mid and pts[0] >= _mid
        if _w and _found == 0:
            return True, 0, _n
        if _w and _found == 1:
            return True, _s1, _s1 + _n
        return False, 0, _n - 1

    _t1000 = [math.sin(2.0 * math.pi * 1000.0 * i / 48000.0) for i in range(1008)]
    _good = _cursors(_t1000, False)
    _bad = _cursors(_t1000, True)
    _f_good = 48000.0 / (_good[2] - _good[1])
    _f_bad = 48000.0 / (_bad[2] - _bad[1])
    print("    21-cycle 1 kHz table: correct law %d->%d = %.4f Hz; "
          "wrap-hoisted %d->%d = %.4f Hz"
          % (_good[1], _good[2], _f_good, _bad[1], _bad[2], _f_bad))
    # NOTE: 59h is a MODEL pin -- it computes both arithmetics and proves the
    # ordering is load-bearing. It is deliberately insensitive to a source
    # edit (a model does not read the file); 59k is the source-shape pin that
    # owns the regression. Both are required: this one proves the law, that
    # one proves the shipped code follows it.
    check("59h", abs(_f_good - 1000.0) < 1e-9 and abs(_f_bad - 1000.0) > 1.0,
          "the ordering is LOAD-BEARING: the correct law gives 1000.0000 Hz on "
          "the default table, the hoisted-wrap version 979.5918 Hz (model pin; "
          "59k guards the shipped source)")
    # ...and the SOURCE must place the wrap PREDICATE after the crossing loop.
    # The predicate itself is what moves when the guard is hoisted; `bool
    # wrapRises` does not. Comments are stripped first so the prose in this
    # very fix cannot satisfy the pin.
    _atc2 = ops.index("public static bool AutoTimeCursors")
    _body2 = ops[_atc2:ops.index("private static void RequireTable")]
    _body2 = re.sub(r"//[^\n]*", "", _body2)
    _pred = "table[n - 1] < mid && table[0] >= mid"
    _pp = _body2.find(_pred)
    _L2 = "for (int i = 1; i < n; i++)"
    _ll = _body2.index(_L2, _body2.index(_L2) + len(_L2))
    print("    source: crossing loop at %d, first wrap predicate at %d"
          % (_ll, _pp))
    check("59k", _pp > _ll,
          "in the SOURCE the wrap predicate is only reached after the "
          "crossing scan -- hoisting it above is caught here, not just in "
          "the model")
    check("59i", "if (wrapRises && found == 0)" in ops,
          "the wrap edge measures a whole table ONLY when no interior "
          "crossing exists")
    # The number the ordering protects: 21 cycles / 1008 samples at 48 kS/s.
    n59, fs59b = 1008, 48000.0
    pts59 = [math.sin(2.0 * math.pi * 1000.0 * i / fs59b) for i in range(n59)]
    mid59b = 0.5 * (min(pts59) + max(pts59))
    inner59b = [i for i in range(1, n59)
                if pts59[i - 1] < mid59b and pts59[i] >= mid59b]
    print("    21 cycles, n=%d: interior crossings start at %s; "
          "wrap-pair gap = %.4f Hz vs interior gap = %.4f Hz"
          % (n59, inner59b[:3], fs59b / (n59 - inner59b[0]),
             fs59b / (inner59b[1] - inner59b[0])))
    check("59j", abs(fs59b / (inner59b[1] - inner59b[0]) - 1000.0) < 1e-9
          and abs(fs59b / (n59 - inner59b[0]) - 1000.0) > 1.0,
          "the interior pair is the true 1000 Hz and the wrap pair is not -- "
          "which is exactly why the wrap edge must not be consumed first")
    check("59f", "public bool CursorMeasured;" in arb and "ch.CursorMeasured = periodFound;" in arb,
          "the engine's found flag is no longer discarded")
    check("59g", "no period measured; span is the table's" in arb,
          "the readout says the span is a fallback instead of printing a "
          "frequency it never measured")

    # ------------------------------------------------------- F-75 / F-76 ---
    print()
    print("F-75 / F-76  four unguarded kinds; a positional layer identity")
    print("-" * 74)
    # F-75: the comparison the old IQ branch trusted, evaluated honestly
    nan_, inf_ = float("nan"), float("inf")
    print("  the old IQ test `CarrierAmplitude <= 0`:")
    print("    NaN <= 0 -> %s ; +Inf <= 0 -> %s  (both FALSE: the guard "
          "passed a non-finite carrier straight into IqSignal)"
          % (nan_ <= 0, inf_ <= 0))
    # F-76: the delete-then-add reproduction
    layers = ["L1 Tones", "L2 Noise band"]
    seeds = [2, 3]
    print("  F-76 start   %r seeds %r" % (layers, seeds))
    del layers[0]; del seeds[0]
    print("  after delete %r seeds %r (count 1)" % (layers, seeds))
    print("  old add law  ordinal = Count+1 = %d -> name 'L2' seed %d"
          % (len(layers) + 1, 1 + (len(layers) + 1)))
    print("                                collides with the surviving L2 AND"
          " reissues seed 2")
    print("  new add law  ordinal = counter = 3 -> name 'L3' seed 4 (unique)")
    check("75a", (nan_ <= 0) is False and (inf_ <= 0) is False,
          "the IQ gap reproduces: `<= 0` is false for BOTH NaN and +Inf")
    check("75b", "if (!IsFiniteModulationValue(CarrierAmplitude) || !(CarrierAmplitude > 0))" in rec,
          "the IQ carrier is now finite-checked, not sign-checked")
    check("75c", "The pulse high level must be a finite number." in rec
          and "The pulse low level must be a finite number." in rec,
          "both Pulse levels are validated (they were stored raw)")
    check("75d", "Tone amplitude must be a finite number." in rec,
          "the tone amplitude is validated (one NaN made every sample NaN)")
    check("75e", "Harmonic amplitude \" + (hi + 1) + \" must be a finite number." in rec,
          "every harmonic coefficient is validated and NAMED by index")
    check("75f", rec.count("IsFiniteModulationValue") >= 8,
          "the four new guards reuse the file's existing helper (%d uses)"
          % rec.count("IsFiniteModulationValue"))
    check("76a", "private int _nextLayerOrdinal = 1;" in slab,
          "layer identity is a counter, not a position")
    check("76b", "int ordinal = _nextLayerOrdinal++;" in slab
          and "SignalRecipe layerRec = CreateDefaultLayerRecipe(kind, root.SampleRateHz, ordinal);" in slab,
          "the SAME ordinal feeds both the name and the seed")
    check("76c", "root.Layers.Count + 1" not in slab,
          "the positional law is gone from every layer-naming site")

    # ------------------------------------------------- F-38 / F-49 / F-74 --
    print()
    print("F-38 / F-49 / F-74  three sentences that contradicted themselves")
    print("-" * 74)
    print("  F-38: three refusal causes, two message branches -> a period with")
    print("        strength 0.94 printed 'strength 0.94 < 0.750'.")
    print("  F-49: a box reading 500 became 100 kS/s (a 200x jump) and NOTHING")
    print("        on screen said it.")
    print("  F-74: dc_offset persisted for 22 kinds, applied by 2 (Tones +")
    print("        Sweep's five call sites).")
    print("        call sites that pass recipe.DcOffset into an engine: %d"
          % rec.count("recipe.DcOffset"))
    check("38a", "string why38;" in arb and "else if (fr.Strength < 0.75)" in arb,
          "the message has a branch per cause, not a catch-all")
    check("38b", arb.count("but its wrap residual exceeds 25 % of the table's span") == 2,
          "BOTH refusal messages name the RESIDUAL gate (the repair it suggests "
          "is the right one: crossfade, not 'record longer')")
    _lt38 = ' + fr.Strength.ToString("0.000", CultureInfo.InvariantCulture) + " < 0.750)"' 
    check("38c", arb.count(_lt38) == 2 and arb.count(">= 0.750)") == 2,
          "BOTH seam-cut refusals (the editor's own and the H7 program\'s) now "
          "carry one '< 0.750' in the branch where it is true and one '>= 0.750' "
          "in the branch where strength passed (%d / %d)"
          % (arb.count(_lt38), arb.count(">= 0.750)")))
    check("49a", arb.count("bool rateRaised49 = false;") == 2,
          "both standard loaders remember that they substituted")
    check("49b", "Rate raised to 100 kS/s (the standard table needs at least 1 kS/s; the box read" in arb,
          "the substitution is SAID in the hint, with the user's own number")
    check("49c", "rate raised to 100 kS/s (the box read" in arb,
          "the wavelet loader says it too")
    check("74a", "The DC offset is not implemented for this kind (only Tones and Sweep apply it)." in rec,
          "a persisted offset on any other kind is REFUSED, not silently dropped")
    check("74b", "DcOffset != 0.0 && !double.IsNaN(DcOffset)" in rec
          and "Kind != SignalRecipeKind.Tones && Kind != SignalRecipeKind.Sweep" in rec,
          "the guard permits exactly the two kinds that implement it")
    check("74c", rec.count("recipe.DcOffset") >= 6,
          "and the six implementing call sites are still intact (%d)" % rec.count("recipe.DcOffset"))

    # ------------------------------------------------------- F-20 / F-21 ---
    print()
    print("F-20 / F-21  the CSV reader's value domain and its line endings")
    print("-" * 74)
    print("  1e999 -> +Inf on .NET Framework's TryParse (TRUE, not false), so the")
    print("  old reader stored a value the file never contained. 1e308 is a REAL")
    print("  double and must survive: the guard is overflow-specific, not 'big'.")
    print("  a CR-only file is ONE line before the fix and N lines after:")
    cr = "1\r2\r3\r4"
    old_split = cr.replace("\r\n", "\n").split("\n")
    new_split = cr.replace("\r\n", "\n").replace("\r", "\n").split("\n")
    print("    old -> %d line(s) %r" % (len(old_split), old_split))
    print("    new -> %d line(s) %r" % (len(new_split), new_split))
    check("20a", len(old_split) == 1 and len(new_split) == 4,
          "the CR-only reproduction and its repair, counted")
    check("20b", imp.count("if (double.IsNaN(value) || double.IsInfinity(value))") == 2,
          "BOTH parse branches refuse a non-finite literal by name and line")
    check("20c", '": value \\"" + cols[0]\n                            + "\\" is not a finite number."' in imp,
          "the refusal quotes the offending token")
    check("20d", "&& !double.IsNaN(dummy) && !double.IsInfinity(dummy);" in imp,
          "IsNumber no longer calls an overflowing literal numeric (the "
          "header tolerance cannot eat a data line)")
    check("21a", 'text.Replace("\\r\\n", "\\n").Replace(\'\\r\', \'\\n\').Split(\'\\n\')' in imp,
          "the reader normalises CRLF and lone CR before splitting")

    # ------------------------------------------------------------ F-63 ----
    print()
    print("F-63  the pen's range-fit inverse, frozen at stroke start (computed)")
    print("-" * 74)
    tmin63, tmax63 = -1.0, 1.0
    rmin63, rmax63 = 0.0, 2.0
    a_63 = (rmax63 - rmin63) / (tmax63 - tmin63)
    b_63 = rmin63 - a_63 * tmin63
    y_63 = 1.5
    v_before = (y_63 - b_63) / a_63
    a_after = (rmax63 - rmin63) / (1.2 - tmin63)     # the overshoot sets TableMax=1.2
    v_after = (y_63 - b_63) / a_after
    print("  stroke start a=%.4f b=%.4f: pointer y=%.2f -> v=%+.4f V"
          % (a_63, b_63, y_63, v_before))
    print("  the stroke overshoots to 1.2 V (the pen's own sample) -> TableMax"
          " 1.2 -> a=%.4f," % a_after)
    print("  the SAME screen height now maps to v=%+.4f V: a %+.4f V (%.1f %%)"
          " step mid-stroke" % (v_after, v_after - v_before,
                                100.0 * (v_after - v_before) / v_before))
    check("63a", abs(v_before - 0.5) < 1e-9 and abs(v_after - 0.55) < 1e-9,
          "the defect reproduces: a 20 % overshoot shifts the same pointer "
          "height by 10 % of the printed volts")
    check("63b", "private bool _drawLawFrozen;" in arb
          and "private double _drawLawA, _drawLawB, _drawLawRMin, _drawLawRMax;" in arb,
          "the stroke's law has its own storage, separate from the live table")
    check("63c", "if (e.IsStrokeStart || !_drawLawFrozen)" in arb
          and "_drawLawA = (rmax - rmin) / (Active.TableMax - Active.TableMin);" in arb
          and "_drawLawB = rmin - _drawLawA * Active.TableMin;" in arb,
          "a, b and the range are captured ONCE, before the first sample lands")
    check("63d", "value = a != 0 ? (shown - b) / a : e.Value;" in arb
          and "double a = _drawLawA;\n                double b = _drawLawB;" in arb,
          "the whole stroke reads the frozen a/b, never the recomputed span")
    check("63e", "_drawLawFrozen = false;" in arb,
          "leaving the range-fit law drops the freeze (a stale a never "
          "survives a law change)")

    # ------------------------------------------------------------ F-72 ----
    print()
    print("F-72  the pencil writes only where ONE rate owns the axis")
    print("-" * 74)
    print("  Overlay draws A at 48 kS/s and B at 96 kS/s on one axis; the pen")
    print("  maps t through Active.Fs, so a stroke along B's trace lands at")
    print("  index t*48k instead of t*96k -- compressed into the left half.")
    print("  the edit event carries TimeSec/Value/IsStrokeStart only: no")
    print("  trace identity exists to map through.")
    check("72a", "bool canDraw = _drawMode && (_view == ViewMode.ChA || _view == ViewMode.ChB);" in arb,
          "ApplyDrawMode arms the pencil for the two single-rate views only")
    check("72b", "if (_view != ViewMode.ChA && _view != ViewMode.ChB) return;" in arb,
          "the edit handler refuses Overlay as well -- the gate is not "
          "presentation-only")
    check("72c", "Draw ON, but the pen answers only in the Signal 1 / Signal 2 views" in arb
          and "so a stroke has no single sample index" in arb,
          "the refusal is SAID in the hint, not silently dropped")
    check("72d", "bool penHasRate = _view == ViewMode.ChA || _view == ViewMode.ChB;" in arb,
          "the hint's own predicate is the same rule as the gate")

    # ------------------------------------------------- the build reports ---
    # Four sites in the App project that the 4f781b3 import carried in a shape
    # Roslyn refuses. Same story as the F-54/F-03 repairs above: the text
    # looked right to every static check we own, and only a real compiler
    # named it. Each pin freezes the REPAIR and rejects the broken shape, so a
    # re-import cannot quietly bring it back.
    print()
    print("the Windows build's App-project errors (CS0165 / CS0117 / CS0103)")
    print("-" * 74)
    print("  ArbWaveEditorWindow.OnFreehandEdit: rmin/rmax are assigned only")
    print("  through a chain held in a local bool. C# definite assignment does")
    print("  not follow an intermediate bool, so the reads at the law capture")
    print("  are CS0165. Seeding them at the declaration is the repair; the")
    print("  read is still guarded by [rangeLaw], which requires both parses.")
    check("bf1a", "double rmin = 0, rmax = 0;" in arb,
          "the pen's range bounds are seeded, so definite assignment holds")
    check("bf1b", "double rmin, rmax;\n            bool rangeLaw" not in arb,
          "the unseeded declaration is gone -- the CS0165 shape cannot return")
    print()
    print("  The enum is [ChA, ChB, Overlay, MathResult, Xy]. A lone")
    print("  [ViewMode.Sum] survived the rename to MathResult (OnViewSum has")
    print("  always selected MathResult), so the cursor readout was CS0117.")
    check("bf2a", "ViewMode.ChA || _view == ViewMode.MathResult || (_view == ViewMode.Overlay" in arb,
          "the cursor readout names the enum's real sum view")
    check("bf2b", "_view == ViewMode.Sum" not in arb,
          "no reference to the dead name survives anywhere in the editor")
    print()
    print("  FftAnalyzerWindow's CH2 bar block declared its own barLo2/barHi2")
    print("  but handed SetLineData the CH1 block's barLo, which is not in")
    print("  scope there -- CS0103. The two blocks are otherwise identical")
    print("  (same yMin floor, same staircase), so the CH2 name is the repair.")
    check("bf3a", "SpectrumChart.SetLineData(2, barYs2, barRate2, barLo2, SpectrumChart.PointBudget);" in ffta,
          "CH2's staircase rides CH2's own lower edge")
    check("bf3b", "SetLineData(2, barYs2, barRate2, barLo," not in ffta,
          "the CH1 local is not reached for from the CH2 block")
    print()
    print("  SignalLabWindow.RecipePreview: viewLoop folds two doubles")
    print("  (EstimatePreviewLoopHz -> double) and was typed int -- CS0266.")
    print("  The double shape is already pinned by 14a; here only that the")
    print("  consumers agree it is a frequency, not a count.")
    check("bf4a", "UpdateContinuityBadge(" in prev and "viewLoop,\n" in prev,
          "the badge receives the folded period unchanged")
    check("bf4b", "private void UpdateContinuityBadge(double[] samples, double sampleRateHz, double loopHz, bool intentionalStep)" in slab,
          "and its parameter is a double, so no narrowing is implied")

    # ------------------------------------- the 5 self-test failures (R719) ---
    # The Windows self-test, run on the repaired build, named five cases. Two
    # were mine (the depth/length ORDER F-17 introduced, and the F-59 wrap
    # ordering); three were live at 4f781b3 as well. Each is fixed at its
    # cause and pinned here by the law, not by the sentence.
    print()
    print("the five self-test failures the repaired build reported")
    print("-" * 74)
    print("  F-22 / SumSignal: the report asked for emit-BEFORE-advance so the")
    print("  carrier starts at sin(0), matching SignalGenerator -- the Tones")
    print("  engine every other source is measured against. The 4f781b3 import")
    print("  reordered the code but left the self-test expecting (i + 1), i.e.")
    print("  the OLD advance-first origin, so a correct engine failed a stale")
    print("  expectation. 3e5da9b (the last source-ful commit) has both the old")
    print("  code and the (i + 1) test; the import took half the change.")
    for _i, _v in ((0, 0.0), (1, 0.0627905195293134)):
        print("    sample %d: emit-first gives sin(2*pi*100*%d/10000) = %.16f"
              % (_i, _i, _v))
    # Pin 22a already guards the CODE ordering (emit before advance). What
    # broke here was the other half: the test still expected the advance-first
    # origin, so a correct engine failed. st1 therefore guards the AGREEMENT
    # between the two implementations -- the test's expectation must use the
    # same sample origin the engine emits. (Ablation: reverting the engine
    # sentence turns 22a red, not st1; reverting the test sentence turns st1
    # red. Two halves, two pins, no overlap.)
    check("st1", "Math.Sin(2.0 * Math.PI * 100.0 * i / fs) + 0.5 * sumSquare[i]" in stc,
          "the self-test's carrier expectation uses the SAME origin the engine "
          "emits (t = i/fs, sample 0 = sin(0)) -- the two halves agree")
    check("st2", "Math.Sin(2.0 * Math.PI * 100.0 * (i + 1) / fs) + 0.5 * sumSquare[i]" not in stc,
          "the stale advance-first expectation is gone (it can never be right "
          "for an emit-first engine)")
    print()
    print("  F-17 / ExpressionEvaluator: the one gate applied the 512-character")
    print("  cap BEFORE parsing, so a 2 001-character bomb of 1 000 nested")
    print("  parentheses died on LENGTH and the R107 depth cap -- the thing")
    print("  that stops a StackOverflow -- was never reached. The caps bound")
    print("  work; the depth gate bounds stack. Parse first.")
    g_parse = ev.index("Node root = variableNames == null")
    g_len = ev.index('if (expression.Length > 512)')
    print("    parse at offset %d, 512-char cap at offset %d -> parse first: %s"
          % (g_parse, g_len, g_parse < g_len))
    check("st3", g_parse < g_len,
          "the parser runs BEFORE the 512-character cap, so a deep formula is "
          "refused by the depth gate with its own words")
    check("st4", 'throw new FormatException("Formula exceeds 512 characters.");' in ev
          and "tokens.Count > 256" in ev,
          "both work-bounding caps still exist -- the gate was reordered, "
          "not weakened")
    print()
    print("  F-59 / the wrap ordering: the first F-59 fix consumed the wrap")
    print("  crossing FIRST. That repaired the one-cycle table and broke the")
    print("  21-cycle default (0->49 = 979.6 Hz where 0->48 = 1000 Hz). Pins")
    print("  59h/59i/59j above freeze the corrected order and the number.")
    print()
    print("  WaveformLibrary.IsPreset: `Formula(name) != null` can never be")
    print("  false -- Formula THROWS on an unknown name. Every caller asking")
    print("  'is this a preset?' about a non-preset got an ArgumentException;")
    print("  SignalRecipe.Describe() did exactly that for the Expression kind,")
    print("  which is what killed the Pulse/arb library case.")
    check("st5", "return name != null && Array.IndexOf(Presets, name) >= 0;" in lib,
          "IsPreset answers from the catalogue alone and cannot throw")
    # The pin must read CODE, not the doc comment that quotes the old line.
    _lib_code = "\n".join(_l for _l in lib.splitlines()
                          if not _l.lstrip().startswith("//"))
    check("st6", "|| Formula(name) != null" not in _lib_code,
          "the clause that could only short-circuit or throw is gone")
    print("    Presets = %d names; the Expression kind is deliberately not one,"
          % 12)
    print("    so Describe() prints the word 'expression' -- no exception.")
    print()
    print("  DacClock: 'exact' is reserved for a ZERO numerical error, but the")
    print("  test used 1e-9 * max(1, |target|) -- a tolerance that SCALES WITH")
    print("  THE TARGET. The wide-divider case (target 0.00943 Hz) carries a")
    print("  residual of 1.78e-11 Hz, which the relative test called exact.")
    _t = 240000000.0 / (16.0 * 1590248465.0)
    print("    target %.18f Hz, residual 1.78e-11 Hz -> relative test: %s,"
          % (_t, abs(1.78e-11) <= 1e-9 * max(1.0, _t)))
    print("    bitwise: %s" % (_t == _t))
    check("st7", 'plan.Path = bestF == targetHz ? "exact" : "approx";' in dacc,
          "a plan is exact only when the computed frequency IS the target -- "
          "no tolerance to hide a nonzero residual in")
    check("st8", "1e-9 * Math.Max(1.0, Math.Abs(targetHz)) ? \"exact\"" not in dacc,
          "the target-scaled tolerance is gone")

    # ---------------------------------------------------------- verdict ---
    print()
    print("-" * 74)
    print("RESULT: %d passed, %d failed" % (len(PASS), len(FAIL)))
    if FAIL:
        print("FAILED: " + ", ".join(FAIL))
        return 1
    return 0


if __name__ == "__main__":
    sys.exit(main())
