#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""mirror_r282n — the twin of the R282n round (his editor verdicts).

Three verdicts:
  A. THE BOARD OUTPUT (his «چه دکمه باید بزنم که این سیگنال بره برای بورد»):
     the editor's → DAC A (PA4) / → DAC B (PA5) buttons ride the R282m
     wire through the SCOPE'S live board (ScopeTapHub.LiveBoard — the
     one-session law). The plan is the channel's own table (the
     first-return cut S,K + DacClock.Solve for f*), the board's 16..4096
     table law and the 1 Msps wall are pre-refused with the numbers, the
     scaling is the pin's own (EncodeCodes against Vref, clamps counted),
     and the verdict is the BOARD'S OWN ECHO.
  B. THE GHOST LOOP (his «اند همون اولِ سیگنال رو نشون میده — کدومش درسته؟»):
     the chart draws EXACTLY the table's N samples (the old display
     point that closed the trace ON the start is gone — it read as the
     signal ending at its start); the loop is told by a dimmed DASHED
     continuation of the first G samples, one loop-length to the right.
  C. THE HONEST HEADER (his «این فرکانس‌ها چرت هستن»): the 48 kHz is
     labeled as the AUTHORING fs (the expression's grid); the pin's own
     numbers (PSC/ARR → fs, f, EXACT-or-ppm) ride the same line from the
     plan (PinNote). The report names the REAL engines (TIM7 paces
     A/PA4, TIM2 paces B/PA5) and the pin's scaling (codes min..max,
     clips counted) — never a span mapping.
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


# ---------------------------------------------------------------------------
# §A the plan arithmetic for an AUTHORED table (independent of the C#)
# ---------------------------------------------------------------------------

def try_factor16(d):
    if d < 1:
        return None
    lo = max(1, -(-d // 65536))
    root = int(d ** 0.5)
    for c in range(root, lo - 1, -1):
        if d % c == 0:
            return (c, d // c)
    for c in range(root + 1, 65537):
        if d % c == 0:
            return (c, d // c)
    return None


def solve(timclk, target, S, K):
    """The Solve law: d = K·timclk/(S·f*) factored into (PSC+1)(ARR+1);
    the nearest factorable d within ±2 of the ideal, least |error| wins."""
    d0 = round(K * timclk / (S * target))
    best = None
    for off in (-2, -1, 0, 1, 2):
        d = d0 + off
        if d < 1:
            continue
        f = try_factor16(d)
        if not f:
            continue
        fs = timclk / d
        fout = K * fs / S
        err = fout - target
        if best is None or abs(err) < abs(best[0]) - 1e-12:
            best = (err, f, fs, fout)
    if best is None:
        return None
    err, (a, b), fs, fout = best
    return ("exact" if err == 0 else "approx", a - 1, b - 1, fs, fout, err)


def encode(volts, vref):
    """The EncodeCodes law: round(v/Vref x 4096), clamped 0..4095, clamps
    counted (the pin's own scaling — never a span mapping)."""
    codes = []
    clipped = 0
    for v in volts:
        c = int(round(v / vref * 4096.0))
        if c < 0:
            c, clipped = 0, clipped + 1
        elif c > 4095:
            c, clipped = 4095, clipped + 1
        codes.append(c)
    return codes, clipped


def law_a_plan():
    # A1 his own example: a 288-point one-cycle table at f*=166.67 Hz —
    # the authoring header's numbers, now as the PIN's plan
    p = solve(240e6, 166.66666666666666, 288, 1)
    # d = 240e6/(288*166.667) = 5000.0 -> PSC+1=50, ARR+1=100
    check("A1: the 288-point loop at f* 166.67 Hz -> PSC=49 ARR=99, fs=48 kHz EXACT",
          p is not None and p[0] == "exact" and p[1] == 49 and p[2] == 99
          and p[3] == 48000.0 and p[5] == 0.0,
          "d = 240e6/(288 x 166.667) = 5000 = 50 x 100 — 48000/288 IS the authored"
          " rational, so the pin's fs coincides exactly")
    # A2 the same table at a target the integers cannot reach exactly
    p = solve(240e6, 997.0, 288, 1)
    check("A2: the same loop at 997 Hz is approx with the error reported",
          p is not None and p[0] == "approx" and abs(p[5]) > 0,
          "997 is prime to 240 MHz — never exact at ANY table length")
    # A3 the pin's scaling: volts -> 12-bit codes against Vref
    codes, clipped = encode([0.0, 1.65, 3.3, -0.1, 3.4], 3.3)
    check("A3: EncodeCodes — mid 1.65 V -> 2048, full 3.3 V -> 4095 (clamped"
          " from 4096), 3 clips counted",
          codes == [0, 2048, 4095, 0, 4095] and clipped == 3)
    # A4 the board's table law rides the button (the WIRE caps at the
    # board's 4096; the H7 plan panel keeps its own NdtrMax horizon)
    code = src("OcsFFT_Solution/src/OcsFFT.App/Views/ArbWaveEditorWindow.xaml.cs")
    check("A4: the SEND path caps the cut at the board's 4096 and pre-refuses",
          "CutToFirstReturn(table, 16, 4096, out fr)" in code
          and "the board's table is 16..4096 (the R282m wire)" in code)


# ---------------------------------------------------------------------------
# §B the ghost law
# ---------------------------------------------------------------------------

def ghost_len(n):
    return min(64, max(4, n // 8))


def law_b_ghost():
    # B1 the ghost length law: clamp(N/8, 4, 64)
    check("B1: the ghost length G = clamp(N/8, 4, 64) — 288->36, 1024->64,"
          " 32->4, 16->4, 100000->64",
          ghost_len(288) == 36 and ghost_len(1024) == 64
          and ghost_len(32) == 4 and ghost_len(16) == 4
          and ghost_len(100000) == 64)
    # B2 the wrap point is GONE from the render (the true N samples)
    code = src("OcsFFT_Solution/src/OcsFFT.App/Views/ArbWaveEditorWindow.xaml.cs")
    check("B2: the trace draws exactly N samples (no appended start point)",
          "chart.SetLineData(0, effective, ch.Fs" in code
          and "drawn[effective.Length] = effective[0]" not in code)
    # B3 the ghost rides line 1, dimmed and dashed, one loop to the right
    check("B3: the ghost = line 1, dashed, at t0 = N/fs",
          "chart.SetLineData(1, ghost, ch.Fs," in code
          and "SetLineStroke(1, 0x6E, 0x76, 0x8C, 1.0, new double[] { 2, 3 })" in code
          and "effective.Length / ch.Fs" in code)


# ---------------------------------------------------------------------------
# §C the source laws
# ---------------------------------------------------------------------------

def law_c_sources():
    code = src("OcsFFT_Solution/src/OcsFFT.App/Views/ArbWaveEditorWindow.xaml.cs")
    xaml = src("OcsFFT_Solution/src/OcsFFT.App/Views/ArbWaveEditorWindow.xaml")

    check("C1: the four buttons + the verdict line are in the XAML",
          all(t in xaml for t in ("SendDacAButton", "SendDacBButton",
                                  "StopDacAButton", "StopDacBButton",
                                  "BoardOutText")))
    check("C2: the board handle is the SCOPE'S live session (the one-session law)",
          "ScopeTapHub.LiveBoard" in code
          and "the editor never opens its own device" in code)
    check("C3: the upload, the stop AND the R118 sync ride the background thread",
          code.count("System.Threading.ThreadPool.QueueUserWorkItem") == 3)   # R118: + the sync verb
    check("C4: the verdict is the BOARD'S OWN ECHO (not our request)",
          "echo.Points" in code and "echo.Received" in code
          and "the board's own echo" in code)
    check("C5: the header labels the authoring fs and carries the PIN's numbers",
          "authoring fs " in code and "PIN: not planned" in code
          and "public string PinNote;" in code)
    check("C6: the report names the REAL engines and the pin's scaling",
          "TIM7 paces DAC A/PA4, TIM2 paces DAC B/PA5" in code
          and "DacClock.EncodeCodes(encodeLoop, vref, bits, out clipped)" in code
          and "TIM6: PSC=" not in code)
    check("C7: the old-flash verdict is told by name",
          "the flash predates R282m" in code)
    check("C8: the old R230/R231 display pins retired with the round",
          statics().count("12-bit right-aligned (DHR12Rx)") >= 1
          and "the trace LANDS on the start point" not in statics())


def law_d_scale():
    """R282p (his two scale orders): the DC fit — the internal DAC swings
    0..Vref ONLY, so a bipolar table clamps at 0 V (his «لباش بریده») —
    and the EFFECTIVE bits (12/10/8; the silicon is 12; the codes ride
    the 12-bit wire shifted left so the full scale stays full; the
    FREQUENCY never depends on the bits — the pacing timer makes it)."""
    code = src("OcsFFT_Solution/src/OcsFFT.App/Views/ArbWaveEditorWindow.xaml.cs")
    xaml = src("OcsFFT_Solution/src/OcsFFT.App/Views/ArbWaveEditorWindow.xaml")

    # D1 the DC fit law: midline -> Vref/2, one law, both call sites
    check("D1: the DC fit rides the panel (default ON) and EncodeForPin "
          "serves BOTH the preview and the send (2 calls)",
          'IsChecked="True"' in xaml and "DcShiftBox" in xaml
          and code.count("EncodeForPin(loop, vref,") == 2)

    # D2 the shift arithmetic, re-derived. The exact-full-scale peak
    # (v = Vref) counts its ONE clip by the encoder's own law
    # (round(Vref/Vref x 4096) = 4096 -> clamped 4095) — honest, never
    # silent; a table peaking below Vref/2 clips NOTHING.
    def enc12(vs):
        out, k = [], 0
        for v in vs:
            c = int(round(v / 3.3 * 4096))
            if c < 0: c, k = 0, k + 1
            elif c > 4095: c, k = 4095, k + 1
            out.append(c)
        return out, k
    volts = [-1.65, 0.0, 1.65, 0.825, -0.825]
    lo, hi = min(volts), max(volts)
    off = 3.3 / 2.0 - (lo + hi) / 2.0
    shifted = [v + off for v in volts]
    sc, sk = enc12(shifted)
    uc, uk = enc12(volts)
    check("D2: a bipolar ±1.65 V table at Vref 3.3 shifts +1.65 V -> "
          "0..3.3 V; codes 0..4095 with the exact-full-scale peak's clip "
          "COUNTED (the encoder's law); unshifted it clips the TWO negative "
          "samples at 0 V — his «لبِ بریده»",
          abs(off - 1.65) < 1e-12
          and abs(min(shifted)) < 1e-12 and abs(max(shifted) - 3.3) < 1e-9
          and sc[0] == 0 and sc[2] == 4095 and sk == 1
          and uk == 2 and uc[0] == 0 and uc[4] == 0)

    # D3 the bits law: 8-bit golden (the console row's own numbers)
    def encode_bits(volts_, vref_, bits_):
        levels = 1 << bits_
        out, clips = [], 0
        for v in volts_:
            c = int(round(v / vref_ * levels))
            if c < 0: c, clips = 0, clips + 1
            elif c > levels - 1: c, clips = levels - 1, clips + 1
            out.append(c << (12 - bits_))
        return out, clips
    c8, k8 = encode_bits([0.0, 1.65, 3.3, -0.1, 3.4], 3.3, 8)
    check("D3: the effective-bits encode — 8-bit: 1.65 V -> 128<<4 = 2048 "
          "(the same midpoint as 12-bit), 3.3 V -> 255<<4 = 4080, 3 clips",
          c8 == [0, 2048, 4080, 0, 4080] and k8 == 3)
    c12, k12 = encode_bits([0.0, 1.65, 3.3, -0.1, 3.4], 3.3, 12)
    check("D3b: 12-bit stays the R282m law byte-identically "
          "(1.65 V -> 2048, 3.3 V -> 4095 clamped from 4096)",
          c12 == [0, 2048, 4095, 0, 4095] and k12 == 3)

    # D4 the report names both knobs with their numbers
    check("D4: the report carries the shift line + LSB/SQNR + the "
          "bits-never-move-the-frequency truth",
          "DC shift " in code and "midline " + chr(8594) + " Vref/2" in code
          and "SQNR " in code
          and "the frequency never depends on the bits" in code
          and "DacBitsBox" in xaml)


def statics():
    return src("tools/static_checks.py")


def main():
    law_a_plan()
    law_b_ghost()
    law_c_sources()
    law_d_scale()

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
