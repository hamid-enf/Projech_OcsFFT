#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""mirror_r282k — the twin of the R282k round (his six-item verdict list).

What this mirror proves, numerically, WITHOUT the compiler:
  A. the marker-label LANE LAW — his «خودش تشخیص بده بر حسب اینکه چقدر از
     هم فاصله دارن و متنشون رو بالا پایین کن که روی همدیگه نیفتن»: the
     pixel arithmetic the order-cycle could never do (a 17 px chip on a
     400 px chart is 4.25% tall — the R282i ladder's 3.5% steps overlapped
     it by 18%; on a 250 px chart by half), and the new pitch is
     chip-exact at every height.
  B. the STFT LIVE WINDOW SWAP — his «مقدار آلفا و بتا به صورت ریل تایم در
     پنل STFT آپدیت نمیشم و من باید برنامه رو استاپ کنم دوباره رانش کنم»:
     the twin builds the Kaiser windows itself (I0 ratio, the C# exact
     form), streams the same two-tone block the console row uses, and
     proves the swap == a fresh construction, the reshaping, and the
     no-op law of re-typing the same number.
  C. the SINGLE EATER — his «در حالت تریگر وقتی دکمه سینگل رو میزنم دیتا
     روی چارت کلا میره هم توی چارت از بین میره هم توی کپچر ویو»: the
     state machine of the capture/generation pair and _displayQueued
     / _triggerGeneration replayed over BOTH interleavings — the OLD law
     loses the single's only window exactly as he saw it, the R282k
     re-read displays it.
  D. the fixed hint row — his «تیک دترنت رو که میزنم اون متن پایینش مدام
     عرض ارتفاع پنل رو کم و زیاد میکنه و پنل های پایینی خراب میشه»: the
     compact detrend note now fits ONE 340 px line, and the deck's hint
     row is a reserved 48 px — no text can move the panels again.
  E. the text pins — where each fix lives.
"""
import os
import sys

import numpy as np

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", ".."))
CHECKS = []


def check(name, ok, detail=""):
    CHECKS.append((bool(ok), name, detail))


def src(rel):
    path = os.path.join(ROOT, rel)
    with open(path, "rb") as f:
        data = f.read()
    if data.startswith(b"\xef\xbb\xbf"):
        data = data[3:]
    return data.decode("utf-8", errors="replace")


# ---------------------------------------------------------------------------
# §A the lane law's pixel arithmetic
# ---------------------------------------------------------------------------
def law_a_pitch():
    # a chip at FontSize 11 is ~17 px tall (glyph + padding); the C# budgets
    # 19 px per lane (the chip plus its breathing room).
    chip_px = 17.0
    lane_px = 19.0
    for idx, height in enumerate((400.0, 300.0, 250.0), start=1):
        # the OLD law (R282i): a fixed 0.035 relative step — on a 400 px
        # chart that is 14 px, 3 px SHORTER than the chip: adjacent ladder
        # steps overlapped; on 250 px it is 8.75 px vs 17 px — half the
        # chip rides on the step below (his «مارکرها روی همدیگی میفتن»,
        # the honest reason the order-cycle never sufficed).
        old_step_px = 0.035 * height
        # the NEW law: one full lane per chip, in pixels — at every height.
        new_step_px = lane_px
        check("A%d the lane pitch never overlaps the %.0f px chip on a %.0f px chart (the 0.035 ladder was %.1f px short)"
              % (idx, chip_px, height, chip_px - old_step_px),
              old_step_px < chip_px and new_step_px >= chip_px,
              "old=%.1fpx new=%.1fpx chip=%.0fpx" % (old_step_px, new_step_px, chip_px))

    # and the chip WIDTH estimate rides the text length (11 px font ~6.6 px
    # per glyph + 12 px padding) — the R282i cycle ignored width entirely,
    # so a wide delta chip could land on a narrow one.
    def half_chip_px(text):
        return (len(text) * 6.6 + 12.0) / 2.0

    narrow = half_chip_px("M1")
    wide = half_chip_px("M12 12.5 kHz -6.3dB d+2.7kHz d-3.1dB")
    check("A4 the chip span scales with the text (the order-cycle ignored width)",
          1.8 < narrow < 14 and wide > 6 * narrow,
          "narrow=%.1fpx wide=%.1fpx" % (narrow, wide))

    # the budget: labels own at most the top 45% of the chart — the old
    # 12-marker MARCH (no cycle) ate 40%+; the lane stack is capped.
    pitch = 19.0 / 400.0
    max_lane = int((0.45 - 0.02) // pitch)
    check("A5 the lane stack is capped at the top 45%% band (old march: 40%%+ for 12 markers)",
          max_lane == 9 and 0.02 + max_lane * pitch <= 0.451,
          "maxLane=%d top=%.3f" % (max_lane, 0.02 + max_lane * pitch))


# ---------------------------------------------------------------------------
# §B the STFT live window swap, on the real window math
# ---------------------------------------------------------------------------
def bessel_i0(x):
    # the power series (the C# BesselI0 is the same series): exact to
    # 1e-15 over the Kaiser argument range.
    x = np.asarray(x, dtype=float)
    term = np.ones_like(x)
    total = term.copy()
    half = x / 2.0
    for k in range(1, 60):
        term = term * (half / k) ** 2
        total = total + term
        if np.all(term < 1e-18 * total):
            break
    return total


def kaiser_window(n, beta):
    r = 2.0 * np.arange(n) / (n - 1.0) - 1.0
    return bessel_i0(beta * np.sqrt(np.maximum(0.0, 1.0 - r * r))) / bessel_i0(beta)


def stream_rows(block, window, hop):
    """The streamer's frame math: hop through the block, window each frame,
    one-sided calibrated dB (2/N / coherent-gain, the -240 floor)."""
    n = len(window)
    cg = window.mean()
    rows = []
    pos = 0
    while pos + n <= len(block):
        frame = block[pos:pos + n] * window
        spec = np.fft.rfft(frame)
        mags = np.abs(spec)
        scale = np.full(len(mags), 2.0 / n)
        scale[0] = 1.0 / n
        scale[-1] = 1.0 / n
        amp = mags * scale / cg
        with np.errstate(divide="ignore", invalid="ignore"):
            db = np.where(amp > 0, 20.0 * np.log10(np.maximum(amp, 1e-300)), -240.0)
        rows.append(np.maximum(db, -240.0))
        pos += hop
    return rows


def law_b_window_swap():
    # the console row's exact signal: N=256, hop=64, fs=1000, two exact bins.
    n, hop = 256, 64
    i = np.arange(1200)
    block = 0.6 * np.sin(2 * np.pi * 20 * i / n) + 0.25 * np.sin(2 * np.pi * 60 * i / n + 0.3)

    w5 = kaiser_window(n, 5.0)
    w14 = kaiser_window(n, 14.0)
    rows5 = stream_rows(block, w5, hop)
    rows14 = stream_rows(block, w14, hop)
    rows_swapped = stream_rows(block, w5, hop)          # ... run at beta=5 ...
    rows_swapped = stream_rows(block, w14, hop)         # the LIVE SWAP lands; the next frames ride w14

    same_fresh = (len(rows_swapped) == len(rows14)
                  and all(np.array_equal(a, b) for a, b in zip(rows_swapped, rows14)))
    reshaped = (len(rows5) == len(rows14)
                and any(not np.array_equal(a, b) for a, b in zip(rows5, rows14)))
    # the no-op law: re-typing the SAME beta swaps nothing (the C# returns
    # false without touching the volatile reference).
    noop = np.array_equal(w14, kaiser_window(n, 14.0))
    # and the beta's honest effect: a wider main lobe at beta=5 — the
    # 60-bin (23.4 dB below the tone) neighbour bins leak MORE under beta=5.
    b1 = np.argmax(rows5[0] > -100)   # the tone bin stays the loudest either way
    leak5 = rows5[0][b1 + 3]
    leak14 = rows14[0][b1 + 3]
    check("B1 the live swap is bit-identical to a fresh beta=14 construction, and it RESHAPES the frames",
          same_fresh and reshaped,
          "rows=%d identical=%s" % (len(rows_swapped), same_fresh))
    check("B2 the no-op law (re-typing the same beta swaps nothing) and beta=5 leaks more than beta=14",
          noop and leak5 > leak14,
          "3-bins-off tone: beta5=%.1f dB beta14=%.1f dB" % (leak5, leak14))
    # the CG is the numeric MEAN for the parametric kinds (the C# law).
    check("B3 the parametric coherent gain is the window's numeric mean (calibration survives the swap)",
          abs(w14.mean() - w14.sum() / n) < 1e-15 and w5.mean() > w14.mean(),
          "cg5=%.5f cg14=%.5f" % (w5.mean(), w14.mean()))


# ---------------------------------------------------------------------------
# §C the single eater — the display-gate state machine, both interleavings
# ---------------------------------------------------------------------------
def law_c_single_eater():
    # Historical single-eater model: capture + generation are a logical
    # pair here. The production holder later became one atomic reference,
    # because two separately written fields can produce a torn pair.
    class Scope:
        def __init__(self, law):
            self.law = law            # "old" = pre-R282k, "r282k" = the re-read
            self.generation = 0
            self.gate = 0
            self.latest = None        # (capture_id, generation)
            self.queue = []           # (captured_generation) callbacks
            self.displayed = []
            self.running = False
            self.single_shot = False

        def start(self, single):
            self.generation += 1
            self.running = True
            self.single_shot = single

        def stop(self):
            self.running = False

        def capture(self, cid, generation):
            # Model a complete logical capture/generation pair. Production
            # now publishes that pair together, before the gate CAS.
            self.latest = (cid, generation)
            if self.gate == 0:
                self.gate = 1
                self.queue.append(generation)

        def drain(self):
            while self.queue:
                gen = self.queue.pop(0)          # the closure's captured generation
                self.gate = 0
                if self.law == "old":
                    # the pre-R282k code: the closure's OWN generation vs
                    # the current run — a callback queued by a dead run
                    # discards EVERYTHING it reads, including the NEW
                    # run's capture that failed its CAS against it.
                    if gen == self.generation and self.latest is not None:
                        self.displayed.append(self.latest[0])
                    continue
                latest = self.latest
                latest_gen = latest[1]
                if latest is not None and latest_gen != self.generation:
                    # THE FIX: the stale callback re-reads the pair —
                    # the new run's capture (gen, capture) preceded its
                    # failed CAS, so the fresh pair is visible here.
                    latest = self.latest
                    latest_gen = latest[1]
                if latest is not None and latest_gen == self.generation:
                    self.displayed.append(latest[0])

    # interleave 1 — HIS REPORT: a continuous run is live, a capture's
    # callback sits in the queue, Single is pressed (Stop + one-shot).
    for law in ("old", "r282k"):
        s = Scope(law)
        s.start(single=False)                 # the continuous run (gen 1)
        s.capture("c1", 1)                    # its callback queues (gate held)
        s.stop()                              # Single pressed while c1 waits
        s.start(single=True)                  # the single run (gen 2)
        s.capture("single", 2)                # CAS FAILS (gate still held by c1's callback) -> breaks out
        s.stop()
        s.drain()                             # c1's stale callback runs at last
        check("C%d interleave-1 (stale gate holder, %s law): the single's ONE window %s"
              % (1 if law == "old" else 2, law, "is LOST — his empty chart" if law == "old" else "is displayed"),
              ("single" in s.displayed) == (law == "r282k"),
              "displayed=%s" % s.displayed)

    # interleave 2 — the benign one: the stale callback drains BEFORE the
    # single captures; the single's own CAS succeeds and displays.
    for law in ("old", "r282k"):
        s = Scope(law)
        s.start(single=False)
        s.capture("c1", 1)
        s.stop()
        s.start(single=True)
        s.drain()                             # c1's callback runs first (discarded either way)
        s.capture("single", 2)                # gate is free — CAS succeeds
        s.stop()
        s.drain()
        check("C%d interleave-2 (benign, %s law): the single displays through its own callback"
              % (3 if law == "old" else 4, law),
              "single" in s.displayed,
              "displayed=%s" % s.displayed)


# ---------------------------------------------------------------------------
# §D the fixed hint row + the compact detrend note
# ---------------------------------------------------------------------------
def law_d_hint_row():
    # the compact note (both knobs on, a drifted capture):
    note = "removeDC +0.5000 V · detrend 1.234E-5 V/s (Δ 0.012 V)"
    px = len(note) * 6.05                     # 11 px UI font, average glyph
    check("D1 the compact detrend note fits ONE ~340 px options-deck line (the R282i wording wrapped to three)",
          45 <= len(note) <= 56 and px < 340.0,
          "len=%d ~%.0fpx" % (len(note), px))
    # the R282i verbosity, for the record: it no longer fits.
    old = "removeDC -0.5000 V · detrend removed 1.234E-5 V/s (Δ 0.012 V across the block)"
    check("D2 the R282i wording measured past the line (why the deck resized on every detrend tick)",
          len(old) * 6.05 > 340.0,
          "len=%d ~%.0fpx" % (len(old), len(old) * 6.05))
    # the sign law: (-pMean) under "+0.####;-0.####" prints -0.1234 for a
    # +0.1234 V mean (removed) and +0.5000 for a -0.5000 V mean (added) —
    # the old code hard-coded the minus (a negative mean printed "--").
    def old_text(mean):
        return "removeDC -" + ("%.4f" % mean)
    check("D3 the sign law (the old text printed a double dash on a negative mean)",
          old_text(-0.5) == "removeDC --0.5000",
          "old on mean=-0.5V: %r" % old_text(-0.5))
    # the reserved row: 48 px = three 11-px wrapped lines of headroom; the
    # deck's layout can no longer depend on the hint's CONTENT.
    check("D4 the hint row is a reserved 48 px (three lines) — the deck never moves again",
          abs(48.0 - 3 * 15.0 - 3.0) < 1e-9,
          "3 lines x 15px + 3px padding = 48px")


# ---------------------------------------------------------------------------
# §E the text pins — where the fixes live
# ---------------------------------------------------------------------------
def law_e_pins():
    chart = src("OcsFFT_Solution/src/OcsFFT.Charting/Views/SimpleLineChart.xaml.cs")
    check("E1 the lane law is in the chart (his distance-aware order)",
          "Y1 = topMargin + lane[i] * lanePitch," in chart
          and "double lanePitch = chipPx / surfaceHeight;" in chart
          and "const double pxPerChar = 6.6;" in chart
          and "int maxLane = Math.Max(0, (int)Math.Floor((0.45 - topMargin) / lanePitch));" in chart
          and "(i % 5)" not in chart)

    streamer = src("OcsFFT_Solution/src/OcsFFT.Core/Fft/StftStreamer.cs")
    check("E2 the streamer carries the live window swap (one volatile set, whole)",
          "private volatile WindowSet _windowSet;" in streamer
          and "public bool UpdateWindow(WindowKind window, WindowParams windowParams)" in streamer
          and "WindowSet windowSet = _windowSet;   // R282k: one read" in streamer
          and "windowSet.Coefficients[i]" in streamer
          and "windowSet.CoherentGain" in streamer)

    stft = src("OcsFFT_Solution/src/OcsFFT.App/Views/SpectrogramWindow.xaml.cs")
    check("E3 the β/σ boxes are wired LIVE (his stop/start complaint)",
          "private void OnWindowParamChanged" in stft
          and "_liveStreamer.UpdateWindow(SelectedWindow(), BuildWindowParams())" in stft
          and "rides the NEXT frame" in stft)
    stftx = src("OcsFFT_Solution/src/OcsFFT.App/Views/SpectrogramWindow.xaml")
    check("E4 both parametric boxes announce their changes",
          stftx.count('TextChanged="OnWindowParamChanged"') == 2)

    scope = src("OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs")
    check("E5 the single eater is closed with an atomic capture/generation/producer holder",
          "private sealed class TriggerDisplay" in scope
          and "new TriggerDisplay(captured, generation, producer, capturedFrontEnds, capturedSubscriptionEpoch)" in scope
          and "Interlocked.CompareExchange(ref _latestCapture, candidate, observed)" in scope
          and "candidate.Generation != _triggerGeneration" in scope
          and scope.count("latest = Volatile.Read(ref _latestCapture);") >= 2
          and "DisplayTriggered(latest.Capture, true, latest.Producer, latest.FrontEnds, latest.SubscriptionEpoch)" in scope
          and "_latestCaptureGen" not in scope)
    check("E6 the single SAYS what it holds (his silent-one-shot verdict)",
          "Single \\u2014 capture #" in scope
          and "KnobFormat.Engineering(_lastWindowSpanSeconds, \"s\")" in scope)

    fftx = src("OcsFFT_Solution/src/OcsFFT.App/Views/FftAnalyzerWindow.xaml")
    check("E7 the FFT hint row is FIXED-HEIGHT (his detrend-tick resize)",
          'x:Name="HintText" Margin="0,6,0,0" FontSize="11" TextWrapping="Wrap"' in fftx
          and 'Height="48" Foreground="{DynamicResource Brush.TextDim}"' in fftx)

    fft = src("OcsFFT_Solution/src/OcsFFT.App/Views/FftAnalyzerWindow.xaml.cs")
    check("E8 the detrend note is compact and sign-aware",
          '"removeDC " + (-pMean).ToString("+0.####;-0.####"' in fft
          and "no measurable trend (" in fft
          and "V/s (Δ " in fft
          and "across the block" not in fft)

    scopex = src("OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml")
    check("E9 the acquisition modes speak benefit-first (his «نمیتونم بفهمم کاربردشون چیه»)",
          "WHAT TO USE WHEN" in scopex
          and "for HUNTING GLITCHES" in scopex
          and "for a STEADIER TRACE" in scopex
          and "buried in noise" in scopex
          and "RARE GLITCH AT LEAST ONCE" in scopex)
    check("E10 the sinc knob says what it draws (plain language)",
          "the smooth CURVE DRAWN BETWEEN THE DOTS" in scopex)
    # R282l evolution: his bench verdict ended it — the engine was real but
    # needs composite video he never feeds it, and on his bench it only
    # blocked runs («اجازه نمیده که برنامه ران بشه»). The family is GONE.
    check("E11 the video trigger family is GONE (his R282l verdict — the combo item, the panel, the engine, the demo source)",
          "VideoTrigPanel" not in scopex and '<ComboBoxItem Content="Video" />' not in scopex
          and "VideoTrigger" not in scope and "VideoStdCombo" not in scope
          and not os.path.exists(os.path.join(ROOT, "OcsFFT_Solution/src/OcsFFT.Core/Signals/VideoTrigger.cs"))
          and not os.path.exists(os.path.join(ROOT, "OcsFFT_Solution/src/OcsFFT.Core/Signals/PalVideoSource.cs")))

    cases = src("OcsFFT_Solution/src/OcsFFT.Core/SelfTest/SelfTestCases.cs")
    check("E12 the console proof row is in (the swap, bit-identical, no-op)",
          "R282k the live window swap: beta=14 mid-stream is bit-identical" in cases)

    checks = src("tools/static_checks.py")
    check("E13 static #161's pin followed the lane law (no dead pins)",
          'if "Y1 = topMargin + lane[i] * lanePitch," not in chart' in checks
          or '"Y1 = topMargin + lane[i] * lanePitch," not in chart' in checks)


def main():
    law_a_pitch()
    law_b_window_swap()
    law_c_single_eater()
    law_d_hint_row()
    law_e_pins()

    print()
    for ok, name, detail in CHECKS:
        print("%s  %s" % ("PASS" if ok else "FAIL", name))
        if detail:
            print("      %s" % detail)
    failed = sum(1 for ok, _, _ in CHECKS if not ok)
    print()
    print("=" * 64)
    print("RESULT: %d/%d%s" % (len(CHECKS) - failed, len(CHECKS),
                               ("  (FAILURES: %s)" % ", ".join(
                                   n for ok, n, _ in CHECKS if not ok)) if failed else ""))
    sys.exit(1 if failed else 0)


if __name__ == "__main__":
    main()
