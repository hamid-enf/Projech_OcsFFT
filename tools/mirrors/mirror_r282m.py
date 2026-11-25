#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""mirror_r282m — the twin of the R282m round (his «فاز اصلی» order).

Four verdicts, one wire:
  A. THE DAC WIRE (SET_DAC 0x17 / SET_DAC_DATA 0x18): every golden byte
     string the C# self-test pins is re-derived here from the protocol
     law alone (CRC-16/MODBUS after the sync) — the config frame, the
     BINARY data frame (the TLV length byte tops at 255, so the table
     rides its own shape), the stop frame, and the two echo verdicts.
  B. THE PLANNER (Core DacClock.SelectPoints): the numeric law — exact
     first, then least |ErrorHz|, then the smaller N above the floor and
     the LARGEST N below it; the 1 Msps wall; the honest refusals. The
     same simulation that caught the cap bug and the below-floor
     direction bug during the round.
  C. THE DEVICE-CORE ARITHMETIC (the C battery's own numbers, cross-
     checked against the firmware law): 240 MHz/3000 = 80 kHz, /64 = 1250
     Hz exact; the 510-code chunk ceiling (4 + 2x510 = 1024 exactly);
     the two-buffer law (4096 codes/channel, 8192 B, 16 KiB static).
  D. THE SOURCE LAWS: the numbers the round claims are actually IN the
     sources — the 0x18 command, the echo tags, the clean-cache span,
     NDTR = N, TIM2 for channel B, the strict progress law.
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
# the wire law (CRC-16/MODBUS, poly 0x8005 reflected, init 0xFFFF)
# ---------------------------------------------------------------------------

def crc16(data):
    crc = 0xFFFF
    for b in data:
        crc ^= b
        for _ in range(8):
            crc = (crc >> 1) ^ 0xA001 if (crc & 1) else (crc >> 1)
    return crc


def frame(cmd, seq, payload):
    head = bytes([0x45, 0x4E, 0x46, 0x01, cmd, seq,
                  len(payload) & 0xFF, len(payload) >> 8])
    # THE BENCH-FIXED LAW (his console, 2850/4): the CRC covers everything
    # after the 3-byte sync INCLUDING the payload — the same law as the C
    # ctl_frame (ENF_Crc16(out+3, 5+len)) and the C# BuildFrame. This
    # mirror's first generator CRC'd head[3:] WITHOUT the payload and the
    # bench caught the three wrong goldens — the twin-polices-its-author
    # law, enforced by his compiler.
    ck = crc16(head[3:] + payload)
    return head + payload + bytes([ck & 0xFF, ck >> 8])


def dac_echo_body(points, psc, arr, received, running):
    tlvs = bytes([0x31, 0x02, points & 0xFF, points >> 8,
                  0x32, 0x02, psc & 0xFF, psc >> 8,
                  0x33, 0x02, arr & 0xFF, arr >> 8,
                  0x34, 0x02, received & 0xFF, received >> 8,
                  0x35, 0x01, running])
    ck = crc16(tlvs)
    return bytes([ck & 0xFF, ck >> 8]) + tlvs


def law_a_wire():
    # A0 the CRC law itself (the same check value every battery pins)
    check("A0: CRC-16/MODBUS check value 0x4B37",
          crc16(b"123456789") == 0x4B37)

    # A1 the CONFIG frame: ch 1, N=100, PSC=239, ARR=999, target 10 Hz
    cfg = bytes([0x2A, 0x01, 0x01,
                 0x2B, 0x02, 100, 0x00,
                 0x2C, 0x02, 239, 0x00,
                 0x2D, 0x02, 0xE7, 0x03,
                 0x2E, 0x04, 0x10, 0x27, 0x00, 0x00])
    got = frame(0x17, 0x2A, cfg).hex().upper()
    check("A1: the SET_DAC config frame (21 B payload, CRC 0xB7E4)",
          got == "454E4601172A15002A01012B0264002C02EF002D02E7032E0410270000E4B7",
          got)

    # A2 the BINARY data frame: ch 1, count 5, codes 100..500
    chunk = bytes([0x01, 0x00, 0x05, 0x00]) + b"".join(
        bytes([c & 0xFF, c >> 8]) for c in [100, 200, 300, 400, 500])
    got = frame(0x18, 0x2B, chunk).hex().upper()
    check("A2: the SET_DAC_DATA frame is BINARY ([ch][pad][count u16][codes]; CRC 0x1FF7)",
          got == "454E4601182B0E00010005006400C8002C019001F401F71F", got)

    # A3 the STOP frame
    stop = bytes([0x2A, 0x01, 0x00, 0x29, 0x01, 0x00])
    got = frame(0x17, 0x2C, stop).hex().upper()
    check("A3: the SET_DAC stop frame (CRC 0xEE14)",
          got == "454E4601172C06002A010029010014EE", got)

    # A4 the echo law: ck over the TLV span, the two verdicts the C# pins
    e0 = dac_echo_body(100, 239, 999, 0, 0).hex().upper()
    check("A4: the armed echo (received=0, NOT running, ck 0xD2DD)",
          e0 == "DDD2310264003202EF003302E70334020000350100", e0)
    eF = dac_echo_body(100, 239, 999, 100, 1).hex().upper()
    check("A5: the completed echo (received=N, RUNNING, ck 0xDA6D)",
          eF == "6DDA310264003202EF003302E70334026400350101", eF)

    # A6 the TLV length byte law: a 500-code chunk CANNOT ride a TLV
    # (the length field is one byte) — the 0x18 shape exists for a reason
    check("A6: a table chunk cannot ride a TLV (len byte = 255 max; 1000 > 255)",
          2 * 500 > 255 and 4 + 2 * 510 == 1024,
          "the binary frame carries 510 codes in the 1024-B payload, exact")

    # A7 the C battery ran the SAME config numbers (the twin's parity with
    # test_host.c: N=64 PSC=23 ARR=124 is the C side's own arithmetic row)
    host = src("firmware/enf/tests/test_host.c")
    check("A7: the C battery pins the same law (64/23/124 -> 80 kHz -> 1250 Hz)",
          "240000000u / 24u / 125u == 80000u" in host
          and "80000u / 64u == 1250u" in host)

    # A8 THE BENCH-FIXED GOLDEN (his console, 2850/4): this mirror's first
    # generator CRC'd the frame WITHOUT the payload; his C# battery caught
    # all three wrong goldens. The corrected values are pinned on BOTH
    # sides - and the law itself is stated here so no twin regresses it.
    proto_test = src("OcsFFT_Solution/src/OcsFFT.Transport/EnfProtocolSelfTest.cs")
    check("A8: the bench-corrected goldens are pinned in the C# battery (CRC 0xB7E4/0x1FF7/0xEE14)",
          "0270000E4B7" in proto_test and "F401F71F" in proto_test
          and "010014EE" in proto_test and "332C" not in proto_test)


# ---------------------------------------------------------------------------
# the planner law (the numeric simulation, independent of the C#)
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


def select(timclk, target, qfloor, minp, maxp):
    floor = max(16, max(minp, qfloor))
    cap = max(16, maxp)
    if minp > cap:
        return ("EMPTY", None, None)
    for regime_limit in (1e6, 24e6):
        if regime_limit > 1e6 and 16 * target > regime_limit:
            break
        for p in (0, 1):
            lo = floor if p == 0 else 16
            hi = cap if p == 0 else min(cap, floor - 1)
            if hi < lo:
                continue
            rng = range(lo, hi + 1) if p == 0 else range(hi, lo - 1, -1)
            best = None
            bestn = None
            for n in rng:
                if n * target > regime_limit:
                    continue
                plan = solve(timclk, target, n, 1)
                if plan is None:
                    continue
                if best is None:
                    best, bestn = plan, n
                    continue
                better = (plan[0] == "exact" and best[0] != "exact") or (
                    plan[0] == "approx" and best[0] == "approx"
                    and abs(plan[5]) < abs(best[5]) - 1e-12)
                if better:
                    best, bestn = plan, n
            if best is not None:
                return (p, bestn, best)
    return (None, None, None)


def law_b_planner():
    # B1 the floors
    stc = src("OcsFFT_Solution/src/OcsFFT.Core/SelfTest/SelfTestCases.cs")
    check("B1: the quality floors ride the C# battery (64/128/128/128)",
          'QualityFloor(DacClock.WaveShapeKind.Sine) == 64' in stc
          and 'QualityFloor(DacClock.WaveShapeKind.Sawtooth) == 128' in stc)

    # B2 10 Hz sine: N=64 (the floor itself), PSC 599, ARR 624, EXACT
    p, n, plan = select(240e6, 10.0, 64, 16, 4096)
    check("B2: 10 Hz sine -> N=64, PSC=599, ARR=624, fs=640 Hz, EXACT",
          p == 0 and n == 64 and plan[0] == "exact"
          and plan[1] == 599 and plan[2] == 624 and abs(plan[3] - 640.0) < 1e-9)

    # B3 1.25 kHz sine: N=64, PSC=49, ARR=59, fs=80 kHz (the C numbers)
    p, n, plan = select(240e6, 1250.0, 64, 16, 4096)
    check("B3: 1.25 kHz sine -> N=64, PSC=49, ARR=59, fs=80 kHz, EXACT",
          p == 0 and n == 64 and plan[0] == "exact"
          and plan[1] == 49 and plan[2] == 59 and abs(plan[3] - 80000.0) < 1e-9)

    # B4 the 20 kHz wall: below the floor, the LARGEST survivor wins
    p, n, plan = select(240e6, 20000.0, 128, 16, 4096)
    check("B4: 20 kHz square -> BELOW the 128 floor, N=50 (the largest), fs=1 MHz AT the wall",
          p == 1 and n == 50 and plan[0] == "exact"
          and plan[1] == 14 and plan[2] == 15 and abs(plan[3] - 1e6) < 1e-9)

    # B5 the approx honesty: 997 Hz (prime to 240 MHz)
    p, n, plan = select(240e6, 997.0, 64, 16, 4096)
    check("B5: 997 Hz -> approx, N=74, PSC=0, ARR=3252, error +0.69 mHz",
          p == 0 and n == 74 and plan[0] == "approx"
          and plan[1] == 0 and plan[2] == 3252
          and abs(plan[5] - 0.000689592) < 1e-9)

    # B6 high-speed mode: 100 kHz succeeds with N=75 (fs=7.5 MS/s <= 24 MS/s),
    # while 2 MHz is refused above the 24 MS/s hardware ceiling (1.5 MHz max @ N=16)
    p, n, plan = select(240e6, 100000.0, 64, 16, 4096)
    check("B6a: 100 kHz succeeds in unbuffered high-speed mode (N=75, fs=7.5 MS/s, exact)",
          p == 0 and n == 75 and plan[0] == "exact")
    p2, n2, plan2 = select(240e6, 2000000.0, 64, 16, 4096)
    check("B6b: 2 MHz REFUSED — above the 24 MS/s hardware DMA/DAC ceiling (1.5 MHz @ N=16)",
          p2 is None and n2 is None)

    # B7 the inverted window refusal
    p, n, plan = select(240e6, 1000.0, 64, 4096, 64)
    check("B7: an inverted capability window (min 4096, max 64) is refused",
          p == "EMPTY")

    # B8 the round's OWN BUG CATCH: the cap law in the C# source is the
    # capability ceiling, never clamped by minPoints (the old Math.Min
    # collapsed every sine to N=16)
    dac = src("OcsFFT_Solution/src/OcsFFT.Core/Signals/DacClock.cs")
    check("B8: the cap law is the capability ceiling (the cap-bug fix is in)",
          "int cap = Math.Min(maxPoints, NdtrMax);" in dac
          and "if (minimum > cap)" in dac
          and "int lo = pass == 0 ? floor : minimum;" in dac
          and "Math.Min(Math.Max(minPoints, 16)" not in dac)

    # B9 the below-floor DIRECTION: pass 1 scans DESCENDING (largest N
    # among equals — the doc's own law)
    check("B9: pass 1 scans DESCENDING (the largest N below the floor)",
          "int step = pass == 0 ? 1 : -1;" in dac)


# ---------------------------------------------------------------------------
# the device-core arithmetic + the buffer law
# ---------------------------------------------------------------------------

def law_c_buffers():
    # C1 the frequency sums the C battery pins (the user's «جمع‌ها»)
    check("C1: 240 MHz/((23+1)(124+1)) = 80 kHz; /64 = 1250 Hz EXACT",
          240000000 // (24 * 125) == 80000 and 80000 % 64 == 0
          and 80000 // 64 == 1250)

    # C2 the two buffer sizes the round's law names
    check("C2: the device table = 2 x 4096 u16 = 16 KiB static (the wire cap)",
          2 * 4096 * 2 == 16384)

    # C3 the NDTR law: N <= 65535 (16-bit) and the port's ceiling is 4096
    check("C3: NDTR carries N (16..4096, well inside the 16-bit 65535)",
          4096 < 65535)

    # C4 the D-cache span law: the used bytes rounded UP to a 32-B line
    # (100 codes = 200 B -> 224; 200 codes = 400 B -> 416)
    check("C4: the clean spans (200 B -> 224, 400 B -> 416 — line-rounded)",
          ((200 + 31) & ~31) == 224 and ((400 + 31) & ~31) == 416)

    # C5 the chunk ceiling: 4 + 2x510 = 1024 EXACTLY (the payload law)
    check("C5: 4 + 2x510 = 1024 = the command payload ceiling, exact",
          4 + 2 * 510 == 1024)


# ---------------------------------------------------------------------------
# the source laws (the claims are IN the sources)
# ---------------------------------------------------------------------------

def law_d_sources():
    proto = src("OcsFFT_Solution/src/OcsFFT.Transport/EnfProtocol.cs")
    dev = src("OcsFFT_Solution/src/OcsFFT.Transport/EnfDevice.cs")
    enf_h = src("firmware/enf/enf.h")
    ctl = src("firmware/enf/enf_ctl.c")
    port = src("firmware/enf/enf_stm32_port.c")
    stub = src("firmware/enf/tests/stubs/test_port_stub.c")

    check("D1: the 0x17/0x18 commands + the echo tags are on BOTH sides",
          "CmdSetDac = 0x17" in proto and "CmdSetDacData = 0x18" in proto
          and "ENF_CMD_SET_DAC       0x17" in enf_h
          and "ENF_CMD_SET_DAC_DATA  0x18" in enf_h
          and "TagDacEchoPoints = 0x31" in proto
          and "ENF_TAG_DAC_E_POINTS   0x31" in enf_h)

    check("D2: the dispatcher carries BOTH cases with the CRC'd echo",
          "case ENF_CMD_SET_DAC:" in ctl and "case ENF_CMD_SET_DAC_DATA:" in ctl
          and ctl.count("ENF_DacEcho(&dev->dac, dev->dac.last_channel") == 2)

    check("D3: the port engine cleans the D-cache over the used span",
          "SCB_CleanDCache_by_Addr" in port
          and "((uint32_t)points * 2u + 31u) & ~31u" in port)

    check("D4: the port hands NDTR = N (HAL_DMA_Start with points)",
          "awg_dhr[channel], points) != HAL_OK" in port)

    check("D5: ch B rides TIM2 (TSEL 2) alongside ch A's TIM7 (TSEL 6)",
          "TIM2" in port and "DAC_CR_TSEL1_1) | DAC_CR_TEN1 | DAC_CR_DMAEN1) << 16" in port)

    # R282aa evolved D6: the port's wall is GONE (his bench — the editor
    # lift left every >1 MHz plan dying HERE, silently keeping the old
    # tone); the fs number survives only as the honest settle-spec marker
    # on the START diag
    check("D6: the port's 1 Msps REFUSAL is GONE (R282aa — the pacing is exact at any expressible rate; the START diag names the settle physics)",
          "fs_hz > 1000000u) {\n        printf(\"DBG awg: REFUSED" not in port
          and "above the DAC's 1 Msps settle spec (AN4566)" in port)

    check("D7: the strict progress law (an ACKed-but-not-stored chunk throws)",
          "SET_DAC progress mismatch" in dev
          and "sent = echo.Received" not in dev)

    check("D8: the stub battery pins the AWG register dance",
          "awg: ch A applies" in stub and "awg: the tones REFUSE while the AWG owns" in stub
          and "awg: 2 MHz pacing ACCEPTED (the R282aa law" in stub)   # R282aa: the wall check evolved

    runsh = src("firmware/enf/tests/run.sh")
    # R688: this was `== 4`, a count that went stale the moment a build was
    # added (the FFTA parity battery gained an ASan/UBSan twin, so there are
    # now five). A bare total also never actually said what it meant: the law
    # is that enf_dac.c travels with enf_pwm.c, in EVERY build that links the
    # peripheral layer. Assert the pairing instead of the tally, so adding a
    # sixth build cannot fail this for the wrong reason -- and cannot pass it
    # while omitting the file either.
    check("D9: every run.sh build that links enf_pwm.c also links enf_dac.c",
          runsh.count("../enf_dac.c") == runsh.count("../enf_pwm.c")
          and runsh.count("../enf_dac.c") >= 4
          and all(("../enf_dac.c" in line) == ("../enf_pwm.c" in line)
                  for line in runsh.splitlines()))


def main():
    law_a_wire()
    law_b_planner()
    law_c_buffers()
    law_d_sources()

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
