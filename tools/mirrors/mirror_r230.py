# =====================================================================
# ENF OcsFFT — tools/mirrors/mirror_r230.py
# ---------------------------------------------------------------------
# THE MIRROR CONTRACT for R230 — THE H7 CLOCK TRUTH (ENF: «سیگنال DAC
# تولید کنیم توی خروجی... هم فرکانسمون پیوسته در بیاد و هم دقیق؛
# چیزی که اینجا به دست میاریم همون باشه که توی سخت‌افزار می‌بینیم.
# اول تحقیق کن DAC، قواعدش رو بفهم، پیوستگی سیگنال رو تحقیق کن، بعد
# روش کار کن» — the DAC is the STM32H743IIT6's, driven the canonical
# way: TIM6 TRGO on update -> the DAC trigger -> circular half-word
# DMA into DHR12R1, 12-bit right-aligned).
#
# THE RESEARCHED LAWS (the pins this mirror enforces):
#   fs = TIMxCLK / ((PSC+1)*(ARR+1))   — PSC, ARR are 16-bit (1..65536)
#   f  = K * fs / S                    — S = the seamless loop's points
#                                        (the R229 first-return cut),
#                                        K = its whole cycles; S/K is
#                                        the signal's own samples-per-
#                                        cycle — INARIANT to the cut,
#                                        so the ONLY clock freedom is
#                                        the integer d = (PSC+1)(ARR+1)
#   d  = K * TIMxCLK / (S * f*)        — EXACT iff d is a positive
#                                        integer that factors into two
#                                        16-bit values (the famous
#                                        prime 65537 CANNOT: the timer
#                                        has no such divider)
#   NDTR (the DMA count) is 16-bit     — the table must be <= 65535
#   the 12-bit DAC is specified to 1 Msps; the H743's output buffer
#   settles full-scale steps in ~1.7 us typ — fs > 1 MHz gets the
#   honest warning, not silence
#   the pin is a ZERO-ORDER HOLD staircase: the fundamental comes out
#   x sinc(f/fs) and the images live at n*fs +/- f
#
# THE SOLVER (solve): d_ideal = K*timclk/(S*f*); if integer and
# factorable -> EXACT (error identically zero, PSC/ARR handed over);
# otherwise the nearest factorable d with the error reported in
# mHz/ppm honestly (the clock's granularity — the fix is a different
# TIMxCLK, never bent data). Refusals: the loop above NDTR, the target
# above the loop's ceiling, no factorable divider.
# =====================================================================

import math

NDTR_MAX = 65535        # the DMA count register is 16-bit
TIMER_MAX = 65536       # PSC+1 and ARR+1 ceiling (16-bit registers)
SPEC_MAX_FS = 1e6       # the 12-bit DAC spec (AN4566); H743 settling ~1.7 us


def factor16(d):
    """The balanced 16-bit factorization a*b = d (PSC+1 = a, ARR+1 = b),
    scanning outward from sqrt(d). None when no divisor fits both
    16-bit registers (e.g. the prime 65537)."""
    if d < 1 or d > TIMER_MAX * TIMER_MAX:
        return None
    lo = max(1, -(-d // TIMER_MAX))          # ceil(d/65536)
    r = math.isqrt(d)
    a = r
    while a >= lo:
        if d % a == 0:
            return (a, d // a)
        a -= 1
    a = r + 1
    while a <= TIMER_MAX:
        if d % a == 0:
            return (a, d // a)
        a += 1
    return None


def solve(timclk, target, s, k, ndtr_max=NDTR_MAX):
    """(plan dict). Path: 'exact' | 'approx' | 'refused'."""
    plan = {"timclk": timclk, "target": target, "s": s, "k": k,
            "path": "refused", "refusal": "", "psc": 0, "arr": 0,
            "fs": 0.0, "fout": 0.0, "err_hz": 0.0, "err_ppm": 0.0,
            "above_spec": False, "dma_bytes": 0}
    if s < 16:
        plan["refusal"] = "the loop needs at least 16 points"
        return plan
    if s > ndtr_max:
        plan["refusal"] = ("the loop (%d points) exceeds the DMA's 16-bit "
                           "NDTR (%d)" % (s, ndtr_max))
        return plan
    if target <= 0 or timclk <= 0 or k < 1:
        plan["refusal"] = "the target, the clock and the cycle count must be positive"
        return plan

    d_ideal = k * timclk / (s * target)
    if d_ideal < 1:
        plan["refusal"] = ("the target is above the loop's ceiling "
                           "(f* > K*TIMxCLK/S = %.6g Hz)" % (k * timclk / s))
        return plan

    d0 = int(round(d_ideal))
    best = None                      # (|err|, d, (a, b), fs, f)
    for d in (d0 - 2, d0 - 1, d0, d0 + 1, d0 + 2):
        if d < 1:
            continue
        ab = factor16(d)
        if ab is None:
            continue
        fs = timclk / d
        f = k * fs / s
        err = f - target
        if abs(err) <= 1e-9 * target:
            best = (0.0, d, ab, fs, f)
            break
        if best is None or abs(err) < best[0]:
            best = (abs(err), d, ab, fs, f)
    if best is None:
        plan["refusal"] = ("no factorable divider near d = %d "
                           "(not a product of two 16-bit values)" % d0)
        return plan

    _, d, (a, b), fs, f = best
    plan.update({"path": "exact" if abs(f - target) <= 1e-9 * target else "approx",
                 "psc": a - 1, "arr": b - 1, "fs": fs, "fout": f,
                 "err_hz": f - target,
                 "err_ppm": (f - target) / target * 1e6,
                 "above_spec": fs > SPEC_MAX_FS,
                 "dma_bytes": s * 2})
    return plan


def quantize12(table):
    """The 12-bit codes (full-span, the standard AWG practice) +
    (codes, lsb, worst) — lsb/worst in the table's own units."""
    vmin, vmax = min(table), max(table)
    span = vmax - vmin
    if span <= 0:
        return [0] * len(table), 0.0, 0.0
    codes = [int(round((v - vmin) / span * 4095)) for v in table]
    worst = max(abs(v - (vmin + c * span / 4095))
                for v, c in zip(table, codes))
    return codes, span / 4096.0, worst


def zoh_gain(f, fs):
    """The zero-order-hold gain at f (the fundamental comes out x sinc)."""
    if f <= 0 or fs <= 0:
        return 0.0
    x = math.pi * f / fs
    if abs(x) < 1e-12:
        return 1.0
    return math.sin(x) / x


# ── the pins ─────────────────────────────────────────────────────────

TWO_PI = 2.0 * math.pi


def pins():
    r = []

    def pin(name, ok, detail=""):
        r.append((name, ok, detail))

    timclk = 240e6      # H743 @ 480 MHz SYSCLK: APB1 120 MHz -> TIMxCLK 240 MHz

    # (1) THE FLAGSHIP — 1 kHz, the R229 cut (S=288, K=6):
    #     d = 6*240e6/(288*1000) = 5000 = 50*100 -> fs = 48 kHz, EXACT.
    p = solve(timclk, 1000.0, 288, 6)
    pin("1 kHz: EXACT — PSC=49, ARR=99, fs = 240 MHz/5000 = 48.000 kHz",
        p["path"] == "exact" and p["psc"] == 49 and p["arr"] == 99
        and abs(p["fs"] - 48000.0) < 1e-9,
        "path=%s psc=%s arr=%s fs=%s" % (p["path"], p["psc"], p["arr"], p["fs"]))
    pin("1 kHz: the error is IDENTICALLY zero (all integers)",
        p["err_hz"] == 0.0 and p["err_ppm"] == 0.0
        and abs(p["fout"] - 1000.0) < 1e-9)
    pin("1 kHz: 288 points x 2 bytes = the DMA payload (NDTR = 288)",
        p["dma_bytes"] == 576 and not p["above_spec"])

    # (2) THE CUT INVARIANT — any whole-cycle cut of the same signal gives
    #     the same S/K, hence the same program: the 1008-point cut (K=21).
    p2 = solve(timclk, 1000.0, 1008, 21)
    pin("the timer law is invariant to the cut (S/K is the signal's own density)",
        p2["path"] == "exact" and abs(p2["fs"] - 48000.0) < 1e-9
        and abs(p2["fout"] - 1000.0) < 1e-9 and p2["psc"] == 49 and p2["arr"] == 99,
        "path=%s fs=%s" % (p2["path"], p2["fs"]))

    # (3) THE FAMILY — 2 kHz (11x24) and 60 Hz (800) land on the same fs.
    p3 = solve(timclk, 2000.0, 264, 11)
    pin("2 kHz: S=264, K=11 -> d=5000 -> EXACT 2,000.000 Hz at fs=48 kHz",
        p3["path"] == "exact" and abs(p3["fout"] - 2000.0) < 1e-9)
    p4 = solve(timclk, 60.0, 800, 1)
    pin("60 Hz: S=800, K=1 -> EXACT 60.000 Hz (the old snap's refusal loops perfectly)",
        p4["path"] == "exact" and abs(p4["fout"] - 60.0) < 1e-9)

    # (4) THE HONEST APPROX — 997 Hz (the period is not a whole number of
    #     samples): d_ideal = 5000.03 -> d=5000 -> 997.0326 Hz (+32.7 ppm).
    p5 = solve(timclk, 997.0, 337, 7)
    pin("997 Hz: no exact integer exists — the best divider's error is reported",
        p5["path"] == "approx" and abs(p5["fout"] - 997.032641) < 1e-4
        and abs(p5["err_hz"] - 0.032641) < 1e-4
        and 32.0 < p5["err_ppm"] < 33.5,
        "path=%s fout=%.6f err_ppm=%.3f" % (p5["path"], p5["fout"], p5["err_ppm"]))

    # (5) THE CLOCK CONFIG MATTERS — the 400 MHz-core board (TIMxCLK 200 MHz)
    #     cannot hit 1 kHz exactly with this loop: the honest ~80 ppm.
    p6 = solve(200e6, 1000.0, 288, 6)
    pin("TIMxCLK 200 MHz (the 400 MHz core): 1 kHz is only approximate (the clock granularity)",
        p6["path"] == "approx" and abs(p6["err_ppm"]) < 200
        and abs(p6["fs"] - 200e6 / 4167) < 1e-6,
        "path=%s fs=%.4f err_ppm=%.2f" % (p6["path"], p6["fs"], p6["err_ppm"]))

    # (6) THE SPEED LAW — 20 kHz needs fs = 960 kHz (inside the 1 Msps
    #     spec); 40 kHz needs fs = 1.92 MHz: EXACT but flagged.
    p7 = solve(timclk, 20000.0, 288, 6)
    pin("20 kHz: fs = 960 kHz — inside the DAC's 1 Msps spec",
        p7["path"] == "exact" and abs(p7["fs"] - 960000.0) < 1e-6
        and not p7["above_spec"])
    p8 = solve(timclk, 40000.0, 288, 6)
    pin("40 kHz: EXACT but fs = 1.92 MHz is ABOVE the 1 Msps spec — the honest warning",
        p8["path"] == "exact" and abs(p8["fs"] - 1.92e6) < 1e-3
        and p8["above_spec"])

    # (7) THE REFUSALS — the NDTR law and the ceiling.
    p9 = solve(timclk, 1000.0, 70000, 146)
    pin("a 70,000-point loop is refused: the DMA's NDTR is 16-bit (<= 65,535)",
        p9["path"] == "refused" and "NDTR" in p9["refusal"])
    p10 = solve(timclk, 6e6, 288, 6)
    pin("a target above the loop's ceiling is refused honestly",
        p10["path"] == "refused" and "ceiling" in p10["refusal"])

    # (8) THE 16-BIT FACTORIZATION — the famous prime 65537: the timer has
    #     NO such divider (1 and 65537 both overflow the other register).
    pin("factor16: 5000 -> (50, 100); 4800 -> (64, 75) — the balanced pick",
        factor16(5000) == (50, 100) and factor16(4800) == (64, 75)
        and factor16(2 * 65536) == (256, 512))
    pin("factor16: the prime 65537 cannot be programmed into PSC/ARR",
        factor16(65537) is None and factor16(65536) == (256, 256)
        and factor16(65537 * 65537) is None)

    # (9) THE QUANTIZATION LAW — a +/-1 V sine into 12 bits: the worst
    #     error is bounded by half a code of the full span.
    sine = [math.sin(TWO_PI * 21 * i / 1024.0) for i in range(1024)]
    codes, lsb, worst = quantize12(sine)
    pin("quantize12: the codes span 0..4095 (the full 12-bit span, LSB = span/4096)",
        min(codes) == 0 and max(codes) == 4095
        and abs(lsb - 2.0 / 4096.0) < 1e-12)
    pin("quantize12: the worst error <= half a code (244 uV at 1 Vpp)",
        worst <= 2.0 / 8190.0 + 1e-12 and worst > 0.0002,
        "worst=%.9f" % worst)

    # (10) THE ZERO-ORDER HOLD — the pin is a staircase: the fundamental
    #      comes out x sinc(f/fs); the null sits at fs.
    pin("ZOH: the 1 kHz fundamental at fs=48 kHz comes out x0.999286 (-6.2 mdB)",
        abs(zoh_gain(1000.0, 48000.0) - 0.99928605) < 1e-6)
    pin("ZOH: the null sits at fs (the image spectrum's floor)",
        abs(zoh_gain(48000.0, 48000.0)) < 1e-12)

    return r


def main():
    results = pins()
    passed = sum(1 for _, ok, _ in results if ok)
    for name, ok, detail in results:
        print("[%s] %s%s" % ("PASS" if ok else "FAIL", name,
                             (" — " + detail) if detail and not ok else ""))
    print()
    print("mirror_r230: %d/%d pins" % (passed, len(results)))
    return 0 if passed == len(results) else 1


if __name__ == "__main__":
    raise SystemExit(main())
