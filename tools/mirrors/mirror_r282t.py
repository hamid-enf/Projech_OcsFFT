#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""mirror_r282t — the twin of the reaction round (his bench: «تمرکز اصلی
روی اینه که ... چرا سیگنال ها بعضا عقب میفتن بیشتر هم چنل یک ... و
واکنش پذیری به سیگنال جدید»).

  A. THE HEAL GATE'S OWN BUG (found by re-reading the round it broke):
     the census's pull= line updates _chanPulledBase BEFORE the R282s
     heal gate read it — the numbers were always EQUAL at the gate, the
     gate skipped EVERY channel, and the render contract NEVER FIRED on
     his bench (the channels kept vanishing; auto-set was the only
     cure). The simulation runs both laws against a sick series: the
     old gate heals nothing, ever; the contract's OWN snapshot heals at
     the first pass after the sickness.
  B. THE LOOP-BASE LAW (his 2x discovery: a composite spanned to 3529
     read its first tone at 7059 on the FFT): the loop carries K whole
     cycles of the content's BASE period; f* is the LOOP's own
     repetition rate — a component at the m-th multiple of the base
     plays at m·f*. His two benches are the proof set.
  C. THE FULL-SCALE PERCENTAGE (his «پیک تو پیک دو ولت به جای سه»):
     the codes' span against 0..4095, stated in the report and the
     verdict — the honest answer to "why doesn't the DAC swing 3 V".
"""
import os
import sys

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


def law_a_the_gate_bug():
    """The census ordering, simulated: a channel's series goes sick at
    t=2 s while its pulled total keeps advancing every second."""
    seconds = 6
    pulled = list(range(1, seconds + 1))          # advances every second
    sick_from = 2                                  # the series stopped drawing

    # THE OLD LAW: the census's pull= base updates FIRST, then the gate
    # compares the same two numbers.
    census_base = 0
    old_heals = 0
    for t in range(seconds):
        census_base = pulled[t]                    # the pull= line ran first
        if pulled[t] <= census_base:               # always equal -> always skip
            continue
        if t >= sick_from:
            old_heals += 1
    check("A1: the OLD gate healed NOTHING, ever (the census base updated "
          "before the gate — equal numbers, every channel skipped)",
          old_heals == 0,
          "heals over a 4-second sickness: %d" % old_heals)

    # THE FIXED LAW: the contract keeps its OWN snapshot, updated at the
    # END of each pass — the delta is real, the sick channel heals.
    heal_base = pulled[0]
    new_heals = 0
    for t in range(seconds):
        advanced = pulled[t] > heal_base
        sick = t >= sick_from
        if advanced and sick:
            new_heals += 1
        heal_base = pulled[t]
    check("A2: the contract's OWN snapshot heals at the FIRST pass after "
          "the sickness (and keeps the channel alive)",
          new_heals >= 4,
          "heals over the same sickness: %d" % new_heals)

    code = src("OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs")
    # R282at A5 evolution: the gate reads the STRUCTURAL BLOCK's totals
    # (the census's snapshot law) — the reader's own base, as ever
    check("A3: the source carries the fix (its own _healPulledBase, "
          "updated at the END of the pass)",
          "_healPulledBase" in code
          # (R282at-B11 evolution: the bare continue became the stall law — the condition itself lives on)
          and "if (stats.PulledTotal[ch] <= _healPulledBase[ch])" in code
          and "_healPulledBase[hh] = stats.PulledTotal[hh];" in code
          and "if (_chanPulledTotal[ch] <= _chanPulledBase[ch]) continue;" not in code)


def law_b_the_loop_base():
    def gcd(a, b):
        while b:
            a, b = b, a % b
        return a

    # B1: his composite bench #1 — sin(2π1000t) + 0.7·sin(2π1500t) +
    # 0.4·sin(2π2500t), spanned to f* = 3529: the base = gcd = 500, the
    # first tone sits at 2x the base -> it plays at 2·f* = 7058 (his FFT
    # read 7059 — the FFT was RIGHT, the semantics were unnamed).
    comps = [1000, 1500, 2500]
    base = 0
    for c in comps:
        base = gcd(base, c)
    first_mult = comps[0] // base
    check("B1: composite #1 spanned to 3529 — base 500, the first tone at "
          "2x the base plays at 7058 (his FFT's 7059 was the truth)",
          base == 500 and first_mult == 2 and first_mult * 3529 == 7058)

    # B2: his composite bench #2 (his own workaround) — 1000/2000/5000:
    # the first term IS the base -> the fundamental plays at exactly f*,
    # the others at 2x and 5x (his clean readings).
    comps2 = [1000, 2000, 5000]
    base2 = 0
    for c in comps2:
        base2 = gcd(base2, c)
    check("B2: composite #2 — the first term IS the base: the fundamental "
          "at f*, the 2x and 5x components at their multiples (his exact "
          "fundamental/2x/5x readings)",
          base2 == 1000 and comps2[0] // base2 == 1
          and comps2[1] // base2 == 2 and comps2[2] // base2 == 5)

    # B3: the report names the law
    code = src("OcsFFT_Solution/src/OcsFFT.App/Views/ArbWaveEditorWindow.xaml.cs")
    check("B3: the Compute report carries the loop law (K cycles; f* is "
          "the LOOP's rate; m-th multiples play at m·f*) and the verdict "
          "carries K/loop",
          "f* is the LOOP's own repetition rate" in code
          and "span composites so the FIRST term is the base" in code
          and '"/loop"' in code)


def law_c_full_scale():
    # C1: his «2 V instead of 3 V»: a ±1 V table at Vref 3.3 (DC-shifted)
    # spans codes 2483 wide = 61% of 0..4095 — the pin swings the TABLE's
    # own volts, never a fabricated full scale; the percentage is now
    # stated where he looked for it.
    span_codes = round((1.0 - (-1.0)) / 3.3 * 4096)
    pct = round(span_codes * 100.0 / 4095.0)
    check("C1: a ±1 V table at Vref 3.3 uses 61% of the pin's full scale "
          "(the honest answer to «پیک تو پیک دو ولت به جای سه ولت» — the "
          "pin plays the table's own volts; amplitude sets the swing)",
          span_codes == 2482 and pct == 61)

    # C2: both surfaces carry it
    code = src("OcsFFT_Solution/src/OcsFFT.App/Views/ArbWaveEditorWindow.xaml.cs")
    # (R282ah evolution: the percentage rides THREE surfaces now — the
    # Compute report, the send verdict, and the pin-volts note that states
    # it in the pin's own volts beside the Vref ceiling)
    check("C2: the report, the send verdict AND the pin-volts note state "
          "the codes' span as a percentage of the pin's full scale",
          code.count("(codeMax - codeMin) * 100.0 / 4095.0") == 3
          and "% FS, 12-bit wire" in code
          and "% of the pin's full scale" in code
          and " V ceiling; before physical gain/offset, not measured)" in code)


def main():
    law_a_the_gate_bug()
    law_b_the_loop_base()
    law_c_full_scale()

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
