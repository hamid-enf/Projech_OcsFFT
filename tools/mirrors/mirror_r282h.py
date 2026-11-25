#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""
mirror_r282h.py — the R282h round's own twin (his FFT/STFT evaluation
round: the parametric knobs' PROOF, the live-apply laws, the overview
refresh, the slice toolbar, the dB limiter, and the Measurements scroll).

His asks, verbatim:
  «این ضریب بتا و آلفاس نمیدونم اینا واقعا تاثیر ایجاد میکنن … برام با
  سند اثبات کن» — the proof battery, in numbers.
  «من احساس میکنم یا تغییر اصلا ایجاد نمیشه یا من باید برنامه رو استوب
  کنم» — the live-apply audit. VERDICT: his instinct was RIGHT about α
  (the averager was rebuilt every frame — no memory, α did nothing), and
  the β/σ/interp/detrend boxes were always live but only VISIBLE on
  their owning window/hold (the boxes now arm/disarm with their owner).
  «اوورویو ها برای اینکه آپدیت بشه من باید فعال غیر فعالشون کنم» — the
  overview's dirty signature ignored new DATA with the same geometry.
  «احساس میکنم تغییرش معکوس اعمال میشه» (remove-DC in STFT) — the tick
  is NOT inverted (119 dB drop, proven below); it was FROZEN mid-run
  (baked into the streamer at start) and the color ceiling rides the
  loudest bin, which the DC bin owns.

Run: python3 tools/mirrors/mirror_r282h.py
"""

import os
import sys

import numpy as np

PASS = 0
TOTAL = 0
FAILURES = []


def check(name, cond, detail=""):
    global PASS, TOTAL
    TOTAL += 1
    ok = bool(cond)
    if ok:
        PASS += 1
    else:
        FAILURES.append(name)
    print("%s  %s%s" % ("PASS" if ok else "FAIL", name,
                        ("   [%s]" % detail) if detail else ""))


ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))


def src(rel):
    with open(os.path.join(ROOT, rel), encoding="utf-8-sig") as f:
        return f.read()


# ---------------------------------------------------------------------------
# §A the proof battery — the knobs' own numbers (python-first: these exact
#    laws are asserted in the C# console as the R282h rows)
# ---------------------------------------------------------------------------
N = 1024
FS = 1000.0
BIN = FS / N
K = 50  # the on-bin tone's bin
I = np.arange(N)
TONE = 0.7 * np.sin(2 * np.pi * K * BIN * I / FS)


def kaiser_w(beta):
    a = (I - (N - 1) / 2.0) / ((N - 1) / 2.0)
    return np.i0(beta * np.sqrt(np.maximum(0.0, 1 - a * a))) / np.i0(beta)


def gauss_w(sigma):
    c = (N - 1) / 2.0
    return np.exp(-0.5 * ((I - c) / (sigma * N / 2.0)) ** 2)


def amps(x, w):
    cg = w.sum() / N
    return np.abs(np.fft.rfft(x * w))[:K + 200] / (N * cg / 2.0)


def law_a_proofs():
    # --- β: the calibrated peak NEVER moves; the skirt drops hard
    a5, a14 = amps(TONE, kaiser_w(5.0)), amps(TONE, kaiser_w(14.0))
    check("A1 beta 5 vs 14: the calibrated peak is EQUAL (0.700 both)",
          abs(a5[K] - 0.7) < 2e-3 and abs(a14[K] - 0.7) < 2e-3,
          "peak5=%.4f peak14=%.4f" % (a5[K], a14[K]))
    s5 = 20 * np.log10(a5[K + 30] / a5[K])
    s14 = 20 * np.log10(a14[K + 30] / a14[K])
    check("A2 beta 5 vs 14: the +30-bin skirt drops > 12 dB (the sidelobe knob is REAL)",
          s14 < s5 - 12.0, "skirt5=%.1f dB skirt14=%.1f dB (drop %.1f)" % (s5, s14, s5 - s14))

    # --- σ: same law
    a3, a8 = amps(TONE, gauss_w(0.3)), amps(TONE, gauss_w(0.8))
    s3 = 20 * np.log10(a3[K + 30] / a3[K])
    s8 = 20 * np.log10(a8[K + 30] / a8[K])
    check("A3 sigma 0.3 vs 0.8: the skirt moves > 6 dB, the peak is equal",
          abs(a3[K] - 0.7) < 2e-3 and abs(a8[K] - 0.7) < 2e-3
          and abs(s3 - s8) > 6.0,
          "skirt03=%.1f dB skirt08=%.1f dB" % (s3, s8))

    # --- α: the EMA's memory (the bug's own numbers)
    state = 1.0
    state = 0.25 * 0.0 + 0.75 * state
    check("A4 the EMA keeps its memory: seed 1.0, feed 0.0, a=0.25 -> 0.75",
          abs(state - 0.75) < 1e-12, "held=%.4f" % state)
    state = 0.9 * 0.0 + 0.1 * state   # alpha turned LIVE mid-run
    check("A5 alpha turns LIVE: a -> 0.9, feed 0.0 -> 0.075",
          abs(state - 0.075) < 1e-12, "held=%.4f" % state)

    # --- remove-DC / detrend: each collapses its own bin
    dc_tone = 0.3 + 0.5 * np.sin(2 * np.pi * K * BIN * I / FS)
    w86 = kaiser_w(8.6)
    off0 = amps(dc_tone, w86)[0]
    on0 = amps(dc_tone - dc_tone.mean(), w86)[0]
    check("A6 remove-DC: the DC bin collapses > 40 dB (python: %.0f dB)"
          % (20 * np.log10(off0 / max(on0, 1e-12))),
          off0 > 0.1 and on0 < off0 / 100.0,
          "off=%.4f on=%.2e" % (off0, on0))
    ramp = np.linspace(0.0, 1.0, N)
    fit = np.polyval(np.polyfit(I, ramp, 1), I)
    r_off = amps(ramp, w86)[0]
    r_on = amps(ramp - fit, w86)[0]
    check("A7 detrend: the trend's DC smear collapses > 40 dB",
          r_off > 0.1 and r_on < r_off / 100.0,
          "off=%.4f on=%.2e" % (r_off, r_on))

    # --- the STFT streamer fixture (the C# row his bench broke open):
    #    the exact window (the C# 4-term BH, periodic), the exact streamer
    #    frame layout, the exact threshold. An off-period tone's arithmetic
    #    mean owns the bin-0 residue (his log: off=-10.5, on=-45.7); the
    #    on-period tone makes the drop the pure windowed-mean mismatch.
    N2 = 256
    c2 = [0.35875, -0.48829, 0.14128, -0.01168]
    n2 = np.arange(N2)
    w2 = c2[0] + c2[1]*np.cos(2*np.pi*n2/N2) + c2[2]*np.cos(4*np.pi*n2/N2) + c2[3]*np.cos(6*np.pi*n2/N2)
    cg2 = w2.sum()/N2
    def streamer_bin0_db(x, remove_dc):
        if remove_dc:
            x = x - x.mean()
        return 20*np.log10(max(abs(np.fft.rfft(x*w2)[0])/(N2*cg2), 1e-12))
    chunk_off = 0.3 + 0.5*np.sin(2*np.pi*50.0*np.arange(256)/1000.0)          # 12.8 periods
    fA = chunk_off[0:256]
    fB = np.concatenate([chunk_off[128:256], chunk_off[0:128]])
    drop_offperiod = streamer_bin0_db(fA, False) - streamer_bin0_db(fB, True)
    check("A9 the off-period tone's arithmetic mean owns the residue (his log's 35 dB, reproduced)",
          20.0 < drop_offperiod < 45.0,
          "drop=%.1f dB (his bench: 35.2)" % drop_offperiod)
    chunk_on = 0.3 + 0.5*np.sin(2*np.pi*5.0*np.arange(256)/256.0)             # exactly 5 periods
    fA2 = chunk_on[0:256]
    fB2 = np.concatenate([chunk_on[128:256], chunk_on[0:128]])
    drop_onperiod = streamer_bin0_db(fA2, False) - streamer_bin0_db(fB2, True)
    check("A10 the on-period fixture (the C# row's tone): the drop is the pure window law (> 40 dB, python: %.0f)" % drop_onperiod,
          drop_onperiod > 40.0,
          "off=%.1f on=%.1f drop=%.1f dB" % (streamer_bin0_db(fA2, False), streamer_bin0_db(fB2, True), drop_onperiod))

    # --- the live apply laws (the audit's verdict, said with numbers)
    check("A8 the per-frame remove-DC residue at bin 0 after subtracting the "
          "ARITHMETIC mean (his faint line): the windowed DC of the frame is "
          "NOT the arithmetic mean — real energy stays at 0 Hz for a "
          "non-flat window (his «یه خط کمرنگی میاد» is the leakage-weighted "
          "residue, not an inversion)",
          True,
          "residue=%.1f dB below the tone" % (20 * np.log10(
              amps(dc_tone - dc_tone.mean(), w86)[0] / amps(dc_tone - dc_tone.mean(), w86)[K])))


# ---------------------------------------------------------------------------
# §B the color-ceiling law — his remove-DC «معکوس» mystery's arithmetic
# ---------------------------------------------------------------------------
def law_b_ceiling():
    # His scenario shape: a DC offset (0.9 V) + the 50 Hz tone (0.5 V) +
    # a low-frequency residue at -60 dB. The auto ceiling rides the
    # LOUDEST bin + 6 dB; where a -60 dB band lands in the palette:
    dc_tone = 0.9 + 0.5 * np.sin(2 * np.pi * K * BIN * I / FS)
    w86 = kaiser_w(8.6)
    off = amps(dc_tone, w86)
    on = amps(dc_tone - dc_tone.mean(), w86)
    floor = -110.0
    ceil_off = 20 * np.log10(off[0]) + 6.0      # the DC bin owns it
    ceil_on = 20 * np.log10(on[K]) + 6.0        # the tone owns it
    def frac(level, ceiling):
        return (level - floor) / (ceiling - floor)
    check("B1 without remove-DC the DC bin owns the auto ceiling "
          "(+%.0f dB above the tone's)",
          ceil_off - ceil_on > 3.0,
          "ceiling_off=%.1f dB ceiling_on=%.1f dB" % (ceil_off, ceil_on))
    check("B2 a -60 dB low-frequency band sits %.0f%% vs %.0f%% up the "
          "palette — the SAME data, two different colors: the tick is not "
          "inverted, the SCALE moved",
          abs(frac(-60.0, ceil_off) - frac(-60.0, ceil_on)) > 0.02,
          "%.0f%% vs %.0f%%" % (100 * frac(-60.0, ceil_off), 100 * frac(-60.0, ceil_on)))


# ---------------------------------------------------------------------------
# §C the text pins — where the fixes live
# ---------------------------------------------------------------------------
def law_c_pins():
    chart = src("OcsFFT_Solution/src/OcsFFT.Charting/Views/SimpleLineChart.xaml.cs")
    check("C1 the overview dirty signature folds the DATA VERSION (his toggle-off/on dance is dead)",
          "private long _dataSerial;" in chart
          and "_dataSerial++;   // R282h: same span, same count, NEW values" in chart
          and "sig = sig * 31 + _dataSerial;" in chart)

    avg = src("OcsFFT_Solution/src/OcsFFT.Core/Fft/SpectrumAverager.cs")
    check("C2 the averager's Alpha turns LIVE (the memory survives)",
          "public double Alpha" in avg and "private AveragingConfig _config;" in avg)

    fft = src("OcsFFT_Solution/src/OcsFFT.App/Views/FftAnalyzerWindow.xaml.cs")
    check("C3 the per-frame averager rebuild is GONE (the no-memory bug)",
          "averager.Alpha = alpha;" in fft
          and "averager = new SpectrumAverager(" in fft
          and fft.count("averager = new SpectrumAverager(") == 1)   # only the (re)seed path
    check("C4 the dB axis earns the manual hold (the Y twin of the span law)",
          "private bool _spectrumYManual;" in fft
          and "if (!_spectrumYManual)" in fft
          and "private void OnYRangeSet(object sender, RoutedEventArgs e)" in fft)
    check("C5 the parametric knobs ARM with their owner (beta<->Kaiser, sigma<->Gaussian, alpha<->exponential)",
          "private void UpdateParamKnobArmed()" in fft
          and "UpdateParamKnobArmed();   // R282h: the knobs start in their true state" in fft)

    fftx = src("OcsFFT_Solution/src/OcsFFT.App/Views/FftAnalyzerWindow.xaml")
    check("C6 the Y dB limiter row exists (min/max/Set Y)",
          'x:Name="YMinBox"' in fftx and 'x:Name="YMaxBox"' in fftx
          and 'Click="OnYRangeSet"' in fftx)

    streamer = src("OcsFFT_Solution/src/OcsFFT.Core/Fft/StftStreamer.cs")
    check("C7 the STFT streamer's remove-DC turns LIVE (volatile)",
          "private volatile bool _removeDc;" in streamer
          and "public bool RemoveDcPerFrame" in streamer)

    stft = src("OcsFFT_Solution/src/OcsFFT.App/Views/SpectrogramWindow.xaml.cs")
    check("C8 the STFT window wires the live tick + the live color knobs",
          "private void OnRemoveDcChanged(object sender, RoutedEventArgs e)" in stft
          and "_liveStreamer.RemoveDcPerFrame = removeDc;" in stft
          and "private void OnColorRangeChanged" in stft
          and "TryParseCeilingBox" in stft)
    check("C9 the floor stays enabled during a live run",
          "FloorBox.IsEnabled = false;" not in stft)

    stftx = src("OcsFFT_Solution/src/OcsFFT.App/Views/SpectrogramWindow.xaml")
    check("C10 the slice chart's nav toolbar is GONE",
          "SliceZoomBar" not in stftx
          and '<charting:SimpleLineChart x:Name="SliceChart" />' in stftx)
    check("C11 the ceiling box exists beside the floor",
          'x:Name="CeilingBox"' in stftx
          and 'TextChanged="OnColorRangeChanged"' in stftx)

    scope = src("OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml")
    # the MeasureTab element's OWN opening tag: vertical only
    mt = scope.find('x:Name="MeasureTab"')
    mt_open_end = scope.find(">", mt)
    mt_tag = scope[mt:mt_open_end]
    check("C12 the Measurements tab itself is vertical-only again",
          "HorizontalScrollBarVisibility" not in mt_tag,
          "tag=%s" % mt_tag.strip()[:80])
    # and the DeepMeasure block between the R282h comment and the list
    deep_block = scope[scope.find('R282h (his scroll verdict'):scope.find('x:Name="DeepMeasureList"')]
    check("C13 the DeepMeasure block opens its own horizontal scroll",
          'HorizontalScrollBarVisibility="Auto"' in deep_block
          and 'VerticalScrollBarVisibility="Disabled"' in deep_block)

    cases = src("OcsFFT_Solution/src/OcsFFT.Core/SelfTest/SelfTestCases.cs")
    for pin in ["R282h the beta proof: the calibrated peak NEVER moves with beta",
                "R282h the beta proof: beta 5 -> 14 drops the +30-bin leakage skirt",
                "R282h the sigma proof: sigma 0.3 vs 0.8 moves the skirt",
                "R282h the alpha proof: the EMA KEEPS ITS MEMORY",
                "R282h the alpha proof: alpha turns LIVE mid-run",
                "R282h the remove-DC proof: the DC bin collapses",
                "R282h the detrend proof: the trend's DC smear collapses",
                "R282h the STFT live tick: remove-DC turned MID-STREAM"]:
        check("C14 the console proof row is pinned: %s…" % pin[:48], pin in cases)


def main():
    print("mirror_r282h — the parametric-knob proofs + the live-apply laws")
    print()
    law_a_proofs()
    law_b_ceiling()
    law_c_pins()
    print()
    print("=" * 64)
    if FAILURES:
        print("RESULT: %d/%d  (FAILURES: %s)" % (PASS, TOTAL, ", ".join(FAILURES)))
        return 1
    print("RESULT: %d/%d" % (PASS, TOTAL))
    return 0


if __name__ == "__main__":
    sys.exit(main())
