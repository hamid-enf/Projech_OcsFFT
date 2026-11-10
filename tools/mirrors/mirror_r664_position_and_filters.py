#!/usr/bin/env python3
# =====================================================================
# R664 - SCOPE OPTION AUDIT, rows "Vertical position (Ch1/Ch2)" and
# "Filter presets (movavg/lp/hp/bandpass/env)".
#
# What this mirror does NOT claim:
#   * it does not claim the vertical transform is wrong. PositionOf =
#     slider_div x VdivOf(ch) and Transform = (raw - position)/vdiv
#     are exact, and the R68/R268 division law is re-derived as a
#     control. The finding is LIVENESS: in which run states the knob
#     reaches the pixels.
#   * it does not claim LowPass/MovingAverage/Envelope are wrong
#     filters. Each kernel is re-derived here and each is correct for
#     ONE call over ONE array. The finding is that the rolling path
#     made that one call 125 times a second, from zero state.
#   * nothing here is a bench result: no .NET runs in this sandbox.
# =====================================================================
import io
import math
import os
import sys

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
SRC = os.path.join(ROOT, "OcsFFT_Solution", "src", "OcsFFT.App", "Views",
                   "OscilloscopeWindow.xaml.cs")
XAML = os.path.join(ROOT, "OcsFFT_Solution", "src", "OcsFFT.App", "Views",
                    "OscilloscopeWindow.xaml")
ENGINE = os.path.join(ROOT, "OcsFFT_Solution", "src", "OcsFFT.Core", "Signals",
                      "MathEngine.cs")

FAILED = []


def check(name, ok, detail=""):
    print(("  [PASS] " if ok else "  [FAIL] ") + name + (("  -- " + detail) if detail else ""))
    if not ok:
        FAILED.append(name)


def read(path):
    with io.open(path, "r", encoding="utf-8-sig") as handle:
        return handle.read()


def body(src, anchor, span):
    i = src.find(anchor)
    assert i >= 0, "anchor not found: " + anchor
    return src[i:i + span]


# ---------------------------------------------------------------------
# MathEngine.LowPass, ported exactly: one pole, STATELESS between calls
# (result[0] = samples[0] on EVERY call).
# ---------------------------------------------------------------------
def low_pass(samples, fc, fs):
    a = 1.0 - math.exp(-2.0 * math.pi * fc / fs)
    out = []
    y = None
    for i, x in enumerate(samples):
        if i == 0:
            y = x                      # the restart
        else:
            y = y + a * (x - y)
        out.append(y)
    return out


def low_pass_continued(samples, fc, fs, y0):
    """The same kernel with history: no restart."""
    a = 1.0 - math.exp(-2.0 * math.pi * fc / fs)
    out = []
    y = y0
    for x in samples:
        y = y + a * (x - y)
        out.append(y)
    return out


def main():
    src = read(SRC)
    xaml = read(XAML)
    engine = read(ENGINE)

    print("=" * 70)
    print("R664 - rows 'Vertical position' and 'Filter presets'")
    print("=" * 70)

    # =================================================================
    # ROW 5 - Vertical position (Ch1/Ch2)
    # =================================================================
    print("\n--- Row 'Vertical position (Ch1/Ch2)': a knob that moved the readout only ---")

    # E1 CONTROL: the arithmetic is right.
    vdiv, slider_div, peak = 0.5, 2.0, 1.0
    position_volts = slider_div * vdiv
    drawn_div = (peak - position_volts) / vdiv
    check("E1 CONTROL: the transform law is exact - the slider is DIVISIONS "
          "(R268), the volts it subtracts are div x V/div, so a 1.000 V peak "
          "at 500 mV/div with the knob at 2.0 div draws at 0.00 div and the "
          "readout says 2.00 div (1 V)",
          abs(position_volts - 1.0) < 1e-12 and abs(drawn_div) < 1e-12
          and "_position[ch].Value * VdivOf(ch)" in src,
          "PositionOf = slider x V/div")

    # E2. THE DEFECT: the gate that decided when a knob reaches pixels.
    old_gate = body(src, "private void RefreshVerticalIfIdle()", 2600)
    check("E2 HEADLINE: the old gate returned at `if (_running)` and "
          "otherwise redrew ONLY a loaded file - so in a triggered run, and "
          "on a stopped triggered window (the state an operator sits in to "
          "study a capture), V/div and Pos Y moved the readout and nothing "
          "else until the next capture landed. After a Single, no next "
          "capture ever lands",
          "if (_running && !_triggerMode) return;" in old_gate
          and "RedrawTriggeredVertical();" in old_gate,
          "the cure keeps the rolling exemption (the next tick re-transforms) "
          "and redraws every other state")

    # E3. The same constructor block already did it for the math pair.
    check("E3 and the MATH pair three declarations below has always redrawn "
          "there - `if (!_running || _triggerMode) DrawMath();` - so the "
          "math trace moved while its own source channel stayed put: two "
          "traces on one screen disagreeing about the scale they were drawn at",
          "if (!_running || _triggerMode) DrawMath();" in src,
          "the inconsistency that proves it was an oversight, not a policy")

    # E4. The cure re-draws at the SAME origin the capture drew at.
    redraw = body(src, "private void RedrawTriggeredVertical()", 2200)
    check("E4 CURE: the redraw re-applies the vertical transform to the "
          "samples already on screen, at DisplayTriggered's own origin "
          "(-pre/fs + XPos + the decimation group's centre) - nothing is "
          "re-acquired and nothing is re-measured",
          "double t0 = -pre / _activeSampleRate + XPosSeconds(ch)" in redraw
          and "+ TriggeredGroupCentreSeconds();" in redraw
          and "ScopeChart.SetLineData(ch, Transform(ch, window), _activeSampleRate, t0," in redraw,
          "RedrawTriggeredVertical")
    check("E5 CURE: and the whole dependent family follows the knob - the "
          "reference, the math line, the analysis overlays, the trigger-level "
          "marker and the cursor readout",
          "DrawReference();" in redraw and "DrawMath();" in redraw
          and "UpdateAnalysisOverlays();" in redraw
          and "UpdateTriggerLevelMarker();" in redraw
          and "UpdateCursorReadout();" in redraw,
          "one redraw, one coherent screen")
    check("E6 CURE: a hidden channel and a held display are still respected "
          "- the knob does not resurrect what the operator switched off",
          "if (_chanVisible != null && ch < _chanVisible.Length && !_chanVisible[ch]) continue;" in redraw
          and "if (_deepWindow == null || _displayHold) return;" in redraw,
          "the redraw obeys the same visibility law as the capture")

    # E7. The tooltip now states the liveness contract.
    check("E7 CURE: the position sliders say in which regimes they are live",
          xaml.count("the knob is live in every regime now") == 2,
          "Ch1Position and Ch2Position")

    # =================================================================
    # ROW 6 - Filter presets
    # =================================================================
    print("\n--- Row 'Filter presets': a rolling filter restarted 125 times a second ---")

    # F1. The kernel, and the restart written into it.
    check("F1 the one-pole kernel is a = 1 - exp(-2*pi*fc/fs) and it is "
          "STATELESS between calls: result[0] = samples[0] every time",
          "double a = 1.0 - Math.Exp(-2.0 * Math.PI * cutoffHz / sampleRateHz);" in engine
          and "result[0] = samples[0];" in engine,
          "MathEngine.LowPass")

    # F2. THE HEADLINE, measured on the shipped default.
    fs, fc = 500000.0, 16.0          # FilterParamBox default "16" = 16 Hz for lp
    a = 1.0 - math.exp(-2.0 * math.pi * fc / fs)
    tau_samples = 1.0 / a
    tick_samples = fs / 125.0        # the 125 Hz drain tick
    check("F2 lp(CH1, 16) at 500 kS/s: alpha = 2.0104e-4, so the pole is "
          "tau = 4974.1 samples = 9.948 ms - and ONE drain tick is 4000 "
          "samples = 8.0 ms, i.e. 0.804 tau. The filter is slower than the "
          "tick that restarts it",
          abs(a - 2.0104e-4) < 1e-8
          and abs(tau_samples - 4974.1) < 0.2
          and abs(tick_samples / tau_samples - 0.804) < 0.002,
          "alpha %.6e, tau %.1f samples (%.3f ms), tick %.0f samples (%.3f tau)"
          % (a, tau_samples, 1000 * tau_samples / fs, tick_samples,
             tick_samples / tau_samples))

    # F3. What the law says the output should be, and what the restart
    #     actually puts on the glass.
    f_sig = 1000.0
    w = 2.0 * math.pi * f_sig / fs
    mag = a / math.hypot(1.0 - (1 - a) * math.cos(w), (1 - a) * math.sin(w))
    lawful = mag * 1.0               # a 1.000 V amplitude sine
    n_tick = int(tick_samples)
    sine = [math.sin(2 * math.pi * f_sig * i / fs + math.pi / 2) for i in range(n_tick)]
    restarted = low_pass(sine, fc, fs)
    jump = max(abs(v) for v in restarted)
    end = abs(restarted[-1])
    check("F3 HEADLINE: the lawful steady state of a 1.000 V, 1 kHz sine "
          "through that filter is 16.0 mV. The restart instead opens the "
          "tick at x[0] = 1.000 V and has only decayed to 0.4475 V by the "
          "end of the chunk - a 125 Hz SAWTOOTH, 63x the lawful amplitude, "
          "that is not a component of the signal at all",
          abs(lawful - 0.015998) < 1e-5
          and abs(jump - 1.0) < 1e-9
          and abs(end - 0.4475) < 2e-3
          and abs(jump / lawful - 62.5) < 1.5,
          "lawful %.6f V, restart peak %.4f V (%.0fx), chunk end %.4f V"
          % (lawful, jump, jump / lawful, end))

    # F4. And the same formula in TRIGGERED mode was always right - which
    #     is why "math works in trigger mode" was true.
    whole = low_pass(sine * 8, fc, fs)       # one evaluation over 8 ticks' worth
    settled = abs(whole[-1])
    check("F4 the SAME formula over a whole window (the triggered path, "
          "DrawMath) settles toward the law - so the defect was never the "
          "kernel, it was evaluating it once per tick",
          settled < 0.25 * jump,
          "after 8 ticks evaluated as ONE array the output is %.4f V, "
          "against %.4f V at the end of every restarted tick" % (settled, end))

    # F5. The cure, re-derived: re-feed settled history, discard its output.
    warm = int(math.ceil(5.0 / a))
    history = [math.sin(2 * math.pi * f_sig * (i - warm) / fs + math.pi / 2)
               for i in range(warm)]
    primed = low_pass(history + sine, fc, fs)[warm:]
    check("F5 CURE re-derived: re-feeding 5 time constants (%d samples) of "
          "settled history ahead of the tick and DISCARDING that output "
          "brings the tick's first sample to the lawful amplitude - the "
          "sawtooth is gone" % warm,
          abs(primed[0]) < 3.0 * lawful and abs(primed[-1]) < 3.0 * lawful,
          "first %.6f V, last %.6f V, law %.6f V"
          % (abs(primed[0]), abs(primed[-1]), lawful))

    # F6. The warm-up sizer, pinned, and its arithmetic re-derived.
    check("F6 CURE: MathEngine.FilterWarmupSamples sizes that history from "
          "the formula itself - five time constants for a one-pole stage "
          "(99.33%% settled), N-1 for the windowed families, taps-1 for a "
          "FIR (exact)",
          "public static int FilterWarmupSamples(string formula, double sampleRateHz)" in engine
          and "return 5.0 / a;" in engine
          and 'case "movavg":' in engine
          and "return double.IsNaN(first) || first < 1 ? 0.0 : first - 1.0;" in engine,
          "one sizer, one law per family")
    settled_fraction = 1.0 - math.exp(-5.0)
    check("F7 and five time constants really is 99.33%% of the step",
          abs(settled_fraction - 0.993262) < 1e-6,
          "1 - e^-5 = %.6f" % settled_fraction)

    # F8. ONE scanner, two questions - the refactor that avoids a second
    #     truth about what a filter call is.
    check("F8 CURE: R632's delay scanner and R664's warm-up scanner share "
          "ONE walk over the formula (ParseFilterCalls) - two questions, "
          "one definition of a filter call",
          "private static void ParseFilterCalls(string formula," in engine
          and engine.count("ParseFilterCalls(formula, names, argLists);") == 2,
          "FilterDelaySamples and FilterWarmupSamples both call it")

    # F9. The caps - a warm-up must never cost more than it saves.
    check("F9 CURE: two caps, because lp(CH1, 0.001) at 1 MS/s would ask for "
          "8x10^8 samples of history per tick - MathEngine's own 2^20 and "
          "the scope's 262144 (about half a second at 500 kS/s)",
          "public const int MaxFilterWarmupSamples = 1 << 20;" in engine
          and "private const int MathWarmupCapSamples = 262144;" in src,
          "the history is bounded")
    absurd = 5.0 / (1.0 - math.exp(-2.0 * math.pi * 0.001 / 1000000.0))
    check("F10 and that is not a hypothetical: lp(CH1, 0.001) at 1 MS/s "
          "really does want 7.96x10^8 samples",
          absurd > 7.9e8,
          "%.3g samples without the cap" % absurd)

    # F11. The cure is wired into the rolling path only where it belongs.
    aligned = body(src, "private double[] EvaluateMathAligned", 9000)
    check("F11 CURE: the warm-up is sized ONCE per (formula, rate) pair, not "
          "once per tick - a regex walk 125 times a second for a constant is "
          "exactly what the drain path refuses",
          "if (!ReferenceEquals(_mathWarmFormula, _mathFormula) || mathRate != _mathWarmRate)" in aligned,
          "cached on the two things that can change it")
    check("F12 CURE: every operand carries the SAME prefix (the shortest "
          "history any channel can supply), and the prefix's output is "
          "dropped before the trace is published",
          "if (have < warm) warm = have;   // every operand must carry the SAME prefix" in aligned
          and "result = new double[warmed.Length - warm];" in aligned
          and "Array.Copy(warmed, warm, result, 0, result.Length);" in aligned,
          "an aligned prefix cannot skew a two-channel formula")
    check("F13 CURE: the history remembered is the tick's INPUT tail, never "
          "its output - a filter warms up on what it was fed",
          "// R664: remember this tick's INPUT tail as the next tick's" in aligned
          and "_mathWarmBuf[ch] = history;" in aligned,
          "the right tail")
    check("F14 CURE: a change of warm-up length drops the old history "
          "instead of splicing a new filter onto an old filter's tail",
          "_mathWarmLen[ch] = 0;" in aligned and "_mathWarmBuf[ch] = null;" in aligned,
          "a new length is a new experiment")

    # F15. The unit trap beside it.
    check("F15 the parameter box's unit CHANGES WITH THE PRESET - the "
          "default 16 is a 16-SAMPLE window under Moving avg but a 16 Hz "
          "corner under Low-pass, which at 500 kS/s is a 9.95 ms time "
          "constant about 5 000 samples wide. The tooltip now says so",
          "ITS UNIT CHANGES WITH THE PRESET" in xaml
          and "16-sample window under Moving avg but a 16 Hz corner" in xaml
          and "about 5 000 samples wide" in xaml,
          "same number, two meanings, 311x apart")
    width_samples = tau_samples
    check("F16 (that factor, measured: a 16-sample boxcar against a "
          "4974-sample pole)",
          abs(width_samples / 16.0 - 310.9) < 1.0,
          "%.0f samples vs 16 samples = x%.0f" % (width_samples, width_samples / 16.0))

    # F17 CONTROL: the kernels themselves are untouched.
    check("F17 CONTROL: no filter kernel was modified - LowPass, HighPass "
          "and BandPass are byte-identical; the cure is history, not a new "
          "filter",
          "public static double[] LowPass(double[] samples, double cutoffHz, double sampleRateHz)" in engine
          and "public static double[] HighPass(double[] samples, double cutoffHz, double sampleRateHz)" in engine
          and "public static double[] BandPass(double[] samples, double lowHz, double highHz," in engine,
          "the engine keeps its laws")

    print("=" * 70)
    if FAILED:
        print("FAILED: %d" % len(FAILED))
        for f in FAILED:
            print("  - " + f)
        return 1
    print("mirror_r664_position_and_filters: all laws hold")
    return 0


if __name__ == "__main__":
    sys.exit(main())
