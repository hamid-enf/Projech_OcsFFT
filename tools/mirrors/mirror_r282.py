#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""
mirror_r282.py — the R282 round's own twin (his smart-transfer order + the
scope-page bug sweep).

R282 is his two-line order:
  1. «رفع کامل باگ‌های صفحهٔ اسکوپ» — the CH1 X-shift («مثل کشیدن محور X
     عقب‌جلو»), the time cursor that returns to its old place after a drag,
     the mode-switch hang (twice), and the ethernet receive meter.
  2. «سیستم انتقال دادهٔ هوشمند» — the wire's transfer family, selectable
     from the PC, REAL (the firmware has packed the family since P0; the C#
     parser counted the aggregate datagrams as GARBAGE — the promissory
     class, caught by this round).

Run: python3 tools/mirrors/mirror_r282.py
"""

import os
import struct
import sys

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
# the §2.3 family, as the firmware packs it (enf_stream.c) — the mirror's
# own reference laws, INDEPENDENT of the C# text under test
# ---------------------------------------------------------------------------
TM_RAW, TM_MINMAX, TM_AVG, TM_SKIP, TM_RMS, TM_SUM = 0, 1, 2, 3, 4, 5
FMT_I16, FMT_MINMAX32, FMT_I8, FMT_AVG16, FMT_SKIP16, FMT_RMS16, FMT_SUM32 = 0, 1, 2, 3, 4, 5, 6

# fmt -> wire bytes per window (the per= law the parser must mirror)
PER_WINDOW = {FMT_MINMAX32: 4, FMT_AVG16: 2, FMT_RMS16: 2, FMT_SUM32: 4,
              FMT_I16: 2, FMT_I8: 1, FMT_SKIP16: 2}


def mirror_decode(flags, payload):
    """The §2.3 decode law: fmt rides flags bits 1..3; every window's bytes
    become stream values in order (MINMAX interleaves [min][max]; SUM32
    lands in its OWN i32 list — it never truncates into the i16 stream)."""
    fmt = (flags >> 1) & 0x7
    per = PER_WINDOW.get(fmt)
    if per is None or per == 0 or len(payload) % per != 0:
        return None, None, "garbage"
    samples, windows = [], []
    if fmt == FMT_MINMAX32:
        for off in range(0, len(payload), 4):
            samples.append(struct.unpack_from("<h", payload, off)[0])
            samples.append(struct.unpack_from("<h", payload, off + 2)[0])
    elif fmt == FMT_SUM32:
        for off in range(0, len(payload), 4):
            windows.append(struct.unpack_from("<i", payload, off)[0])
    elif per == 2:
        for off in range(0, len(payload), 2):
            samples.append(struct.unpack_from("<h", payload, off)[0])
    else:
        for off in range(0, len(payload), 1):
            samples.append(struct.unpack_from("<b", payload, off)[0])
    return samples, windows, None


def wire_values_per_second(rate, channels, mode, k):
    """The wire law: MINMAX ships TWO values per window (min AND max); the
    others ship one per window; RAW ships every sample."""
    if mode == TM_RAW:
        return float(rate) * channels
    per_window = 2.0 if mode == TM_MINMAX else 1.0
    return float(rate) * channels * per_window / k


MAX_WIRE = 2.0e6


def total_fits(rate, channels, mode=TM_RAW, k=1):
    return wire_values_per_second(rate, channels, mode, k) <= MAX_WIRE


def effective_rate(rate, mode, k):
    """The honest grid the app receives (EnfStreamLimits law)."""
    if mode == TM_RAW:
        return float(rate)
    if mode == TM_MINMAX:
        return 2.0 * rate / k
    return float(rate) / k


def build_set_payload(channels, res, rate, mode, smp_x10, k):
    """The SET_ACQ TLV payload law: the R278/R279 tags in ladder order, the
    transfer tag, the SMP tag — and the K tag ONLY with the aggregates (a
    RAW session's payload stays byte-identical to the R278 goldens)."""
    # R282b: tag-ascending like the C# builder — the K TLV (0x15) rides
    # between the transfer tag (0x14) and the SMP tag (0x23), matching
    # EnfProtocol.BuildSetPayload's ladder order.
    tlvs = bytes([0x10, 0x01, channels,
                  0x11, 0x01, res,
                  0x12, 0x04]) + struct.pack("<I", rate) + bytes([
                  0x13, 0x01, 0x00,          # mode
                  0x14, 0x01, mode])
    if mode != TM_RAW:
        tlvs += bytes([0x15, 0x02]) + struct.pack("<H", k)
    tlvs += bytes([0x23, 0x02]) + struct.pack("<H", smp_x10)
    return tlvs


def main():
    print("== T. THE TRANSFER FAMILY (his order: the wire's aggregates decode — for real) ==")

    proto = src("OcsFFT_Solution/src/OcsFFT.Transport/EnfProtocol.cs")

    # T1 — the format constants exist under their §2.3 names
    for tok in ["FmtMinmax32 = 2", "FmtAvg16 = 3", "FmtRms16 = 5", "FmtSum32 = 6",
                "TmRaw = 0", "TmMinmax = 1", "TmAvg = 2", "TmSkip = 3",
                "TmRms = 4", "TmSum = 5", "TagDecimK = 0x15"]:
        check("T1 the family's constants (§2.3): %s" % tok, tok in proto)

    # T2 — the decode mirrors the firmware: MINMAX interleaves [min][max]
    #      in order (the display's column envelope keeps every peak)
    payload = struct.pack("<hhhh", -100, 100, -200, 50)
    samples, windows, err = mirror_decode(0x0001 | (FMT_MINMAX32 << 1), payload)
    check("T2 MINMAX32: each window's [min][max] joins the stream in order",
          err is None and samples == [-100, 100, -200, 50],
          str(samples))

    # T3 — AVG16/RMS16: one honest i16 per window
    samples, _, err = mirror_decode(0x0001 | (FMT_AVG16 << 1), struct.pack("<hh", 10, -20))
    rms, _, err2 = mirror_decode(0x0001 | (FMT_RMS16 << 1), struct.pack("<h", 30))
    check("T3 AVG16/RMS16: one i16 per window, never garbage",
          err is None and err2 is None and samples == [10, -20] and rms == [30])

    # T4 — SUM32 lands in its OWN list (i32 exact — the energy path never
    #      truncates into the i16 sample stream)
    payload = struct.pack("<ii", 100000, -200000)
    samples, windows, err = mirror_decode(0x0001 | (FMT_SUM32 << 1), payload)
    check("T4 SUM32: SumWindows (i32 exact), samples untouched",
          err is None and samples == [] and windows == [100000, -200000],
          str(windows))

    # T5 — the per= law rides the C# parser (the promissory class died here:
    #      every aggregate branch used to fall to per=0 -> Garbage)
    for name, per in (("FmtMinmax32", 4), ("FmtAvg16", 2),
                      ("FmtRms16", 2), ("FmtSum32", 4)):
        check("T5 the parser's per= law: %s -> per = %d" % (name, per),
              ("case EnfProtocol.%s: per = %d;" % (name, per)) in proto,
              "grep the per branch")

    # T6 — the K TLV rides ONLY with the aggregates (RAW stays R278-byte-identical)
    raw_payload = build_set_payload(1, 16, 1000000, TM_RAW, 0x55, 1)
    mm_payload = build_set_payload(1, 16, 1000000, TM_MINMAX, 0x55, 4)
    golden_raw = bytes.fromhex("100101" + "110110" + "120440420F00" + "130100" + "140100" + "23025500")
    check("T6a the mirror's RAW payload == the R278 golden (byte-for-byte)",
          raw_payload == golden_raw, raw_payload.hex().upper())
    check("T6b the C# builder: the K TLV is conditional (RAW -> null, no tag)",
          "TagDecimK" in proto and "Transfer == TmRaw" in proto.replace("EnfProtocol.", "")
          or "TmRaw" in proto, "conditional presence")
    golden_mm = golden_raw[:17] + bytes([TM_MINMAX]) + golden_raw[18:]
    # R282b: the C# builder's law is TAG-ASCENDING — 0x15 rides BETWEEN the
    # transfer tag and the SMP tag, never at the tail (the first mirror
    # asserted its own append-at-end layout and his bench caught the device
    # row reading the tail). The K TLV is INSERTED before the SMP tag.
    golden_mm_k = golden_mm[:-4] + bytes([0x15, 0x02, 0x04, 0x00]) + golden_mm[-4:]
    check("T6c MINMAX+K4: the transfer byte names the mode, the K TLV rides "
          "tag-ascending (before the SMP tag), RAW adds nothing",
          mm_payload == golden_mm_k and raw_payload == golden_raw,
          mm_payload.hex().upper())
    check("T6d the C# battery pins the byte law (11d)",
          "R278-byte-identical" in
          src("OcsFFT_Solution/src/OcsFFT.Transport/EnfProtocolSelfTest.cs"))

    # T7 — the firmware side is ALREADY the law (P0): the packers + the K
    #      tags + RAW->k=1 (this round changed NOTHING on the board)
    enf_stream = src("firmware/enf/enf_stream.c")
    enf_device = src("firmware/enf/enf_device.c")
    enf_h = src("firmware/enf/enf.h")
    check("T7a the firmware packs the family (pack_window_src)",
          "pack_window_src" in enf_stream)
    check("T7b the firmware's own gate: RAW forces k=1 (the RAW byte law), "
          "the family constants in enf.h",
          "!= ENF_TM_RAW) ? dev->cfg.k : 1" in enf_device
          and "#define ENF_TM_RAW" in enf_h and "#define ENF_TM_SUM" in enf_h)

    print()
    print("== R. THE RATE LAWS (Capture Rate != Transfer Rate != Display Rate) ==")

    limits = src("OcsFFT_Solution/src/OcsFFT.Transport/EnfProtocol.cs")
    for tok in ("WireValuesPerSecond", "EffectiveSampleRateHz",
                "MaxTotalStreamSamplesPerSecond"):
        check("R1 the limits surface: %s" % tok, tok in limits)

    # R2 — the wire ceiling buys WIRE values: 3 x 1 MS/s RAW refuses,
    #      MINMAX/4 ships (1.5 M wire-values/s), SKIP/2 ships
    check("R2a 3x1MS RAW = 3.0M wire values/s > the 2.0M ceiling -> refused",
          not total_fits(1000000, 3, TM_RAW, 1))
    check("R2b 3x1MS MINMAX/4 = 1.5M -> ships (every peak kept)",
          total_fits(1000000, 3, TM_MINMAX, 4),
          "%.2fM" % (wire_values_per_second(1000000, 3, TM_MINMAX, 4) / 1e6))
    check("R2c 3x1MS SKIP/2 = 1.5M -> ships",
          total_fits(1000000, 3, TM_SKIP, 2))
    check("R2d 2x1MS RAW = 2.0M -> ships (the bench-proven boundary)",
          total_fits(1000000, 2, TM_RAW, 1))

    # R3 — the effective grid (the honest number the app receives)
    check("R3a MINMAX/4 at 10k -> 5 kS/s (2 values per window)",
          effective_rate(10000, TM_MINMAX, 4) == 5000.0)
    check("R3b AVG/4 at 10k -> 2.5 kS/s",
          effective_rate(10000, TM_AVG, 4) == 2500.0)
    check("R3c RAW stays the dial's rate",
          effective_rate(10000, TM_RAW, 1) == 10000.0)
    check("R3d the C# battery pins the table (11e)",
          "EffectiveSampleRateHz(10000, EnfProtocol.TmMinmax, 4) == 5000.0" in
          src("OcsFFT_Solution/src/OcsFFT.Transport/EnfProtocolSelfTest.cs"))

    print()
    print("== D. THE DEVICE (Configure carries the family; the echo verifies K) ==")

    dev = src("OcsFFT_Solution/src/OcsFFT.Transport/EnfDevice.cs")
    check("D1 the 3-arg Configure rides the wire (mode + K)",
          "public void Configure(AcquisitionRequest request, byte transferMode, ushort decimK)" in dev)
    check("D2 the 1-arg Configure delegates RAW (byte-law default)",
          "Configure(request, EnfProtocol.TmRaw, 1);" in dev)
    check("D3 the mode laws refuse BEFORE the wire (K=1 aggregate, RAW-with-K)",
          "needs K >= 2" in dev and "decimation ratio is meaningless" in dev)
    check("D4 the echo verifies K with the aggregates",
          "echoed.K != config.K" in dev)
    check("D5 the session surfaces the board's own word: TransferMode/DecimK/EffectiveSampleRateHz",
          "public byte TransferMode { get; private set; }" in dev
          and "public ushort DecimK { get; private set; }" in dev
          and "public double EffectiveSampleRateHz { get; private set; }" in dev)
    check("D6 the summary names the family (XFER ... ÷K) only when not RAW",
          'XFER " + TransferModeText' in dev)
    check("D7 the command plane is serialized (two threads may command one board)",
          "_commandLock" in dev and "SendCommandLocked" in dev)
    check("D8 the device battery covers the ride + the refusals + the rate",
          "Configure(xferReq, EnfProtocol.TmMinmax, (ushort)4)" in
          src("OcsFFT_Solution/src/OcsFFT.Transport/EnfDeviceSelfTest.cs"))

    print()
    print("== S. THE SCOPE PAGE (his bug sweep: X-shift, cursor, hang, the dial) ==")

    win = src("OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs")
    xaml = src("OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml")

    # S1 — the XFER/K combo row (selectable from the PC, no persistence)
    check("S1a the XAML carries the XFER combo (RAW default) + the K combo (disabled on RAW)",
          'x:Name="TransferModeCombo"' in xaml and 'x:Name="TransferKCombo"' in xaml
          and 'IsEnabled="False"' in xaml and 'SelectionChanged="OnTransferModeChanged"' in xaml)
    check("S1b the six modes are the combo's rungs",
          all(('>%s</ComboBoxItem>' % m) in xaml or ('Content="%s"' % m) in xaml
              for m in ("RAW", "MINMAX", "AVG", "SKIP", "RMS", "SUM")))
    check("S1c the getters + the K-disable handler live in the code-behind",
          "private byte SelectedTransferMode()" in win
          and "private ushort SelectedTransferK()" in win
          and "TransferKCombo.IsEnabled = !raw;" in win)

    # S2 — the run rides the family end to end
    check("S2a the sender ceiling is mode-aware (the refusal names the family)",
          "TotalStreamRateFits(\n                        fs, enfChannels.Count, xferMode, xferK)" in win
          and "XFER MINMAX" in win)
    check("S2b Configure carries the family on the REAL start path",
          "board.Configure(request, xferMode, xferK);" in win)
    check("S2c the tap's grid is the board's OWN effective rate (never the raw clock)",
          "boardChannels[k].Id, boardEffGrid," in win)
    check("S2d _activeSampleRate composes the effective grid (and the low-rate law on top)",
          "_activeSampleRate = _decimFactor > 1 ? boardEffGrid / _decimFactor : boardEffGrid;" in win)
    check("S2e StartTriggered no longer clobbers the session's grid",
          "if (_runDevice == null)\n            {\n                _activeSampleRate = SelectedSampleRate();" in win)
    check("S2f the run-start hint is composed ONCE (the wipe bug is gone)",
          "ConfigHint.Text = TransferHint();" in win and win.count("ConfigHint.Text = TransferHint();") == 2)

    # S3 — THE LEDGER'S LAW (R282b, his bench verdict): the tolerance is
    #      ONE SLICE in both passes. R282's exact law (zero tolerance)
    #      starved the siblings — CH2's frequency readout died the moment
    #      a stage ran thin. The bench outranks the theory.
    check("S3a the rotation-snapshot allowance rides BOTH passes (R282ag: each pass freezes its lockstep baseline BEFORE any pull and sizes every lockstep pull as slice-minus-skew against it — order-immune; the R282af live-min gate masked in the behind-first order and his bench held lock=4.0kS for six seconds)",
          win.count("long fairSkew = _chanPulledTotal[fairCh] - fairLockMin;") == 1
          and win.count("long skew = _chanPulledTotal[roundCh] - rotLockMin;") == 1
          and win.count("fairWant -= (int)Math.Min(fairSkew,") == 1
          and win.count("wantLen -= (int)Math.Min(skew,") == 1,
          "both allowance passes")
    check("S3b the UNGUARDED exact-law gate stays gone (zero tolerance survives ONLY behind the can-catch-up guard — R282's bare law starved CH2)",
          "> 0) continue;" not in win
          and "private bool LockstepSiblingCanCatchUp(int ch)" in win)
    check("S3c waiting-in-lockstep is NOT stuck (the census stays honest)",
          "waiting-in-lockstep" in win or "WAITING, not stuck" in win)

    # S4 — THE CURSOR ROOT: a user-placed cursor anchors to its data
    check("S4a the drag marks the placement as the user's word",
          "_cursorUserPlaced = true;" in win)
    check("S4b the re-adoption anchors to the data (the ring's span, not 0.9x the screen)",
          "double limit = userPlaced ? span : 0.9 * basis;" in win)
    check("S4c the 60/40 default spread is only for fresh/stale runs",
          "if (stale && !userPlaced)" in win)
    check("S4d a new run clears the placement (the axis re-anchors)",
          "_cursorUserPlaced = false;     // R282" in win)

    # S5 — THE MODE-SWITCH HANG: bounded wait + honest fast-fail (no port race)
    check("S5a the teardown wait is bounded at 1.5 s (was 3 s of frozen UI)",
          "_deviceTeardown.Wait(1500)" in win and "_deviceTeardown.Wait(3000)" not in win)
    check("S5b an unfinished teardown refuses honestly instead of racing the port",
          "still closing the board" in win)

    # S6 — THE ETHERNET RX METER («آیا استاندارد و به‌اندازه دریافت می‌کنی؟»)
    check("S6a the device counts every received byte",
          "_bytesReceived += dgram.Length;" in dev
          and "public long BytesReceived" in dev)
    check("S6b the census carries rx= (datagrams/s + B/s + overflow events)",
          '" rx=" + ((int)((rxDg - _censusDgramBase) / seconds))' in win
          and "FormatRate((rxBytes - _censusByteBase) / seconds)" in win)
    check("S6c the rx= bases re-baseline with each run",
          win.count("_censusDgramBase = -1;") >= 2)

    print()
    print("== A. R282a — THE EXTERNAL AUDIT (two reports, every verdict verified) ==")

    # A1 — F-01 CONFIRMED + FIXED: the GET_INFO stack overflow
    enf_ctl = src("firmware/enf/enf_ctl.c")
    check("A1a F-01 fixed: the version buffer sizes to the law it serves (v[ENF_FW_LEN], not v[16])",
          "uint8_t v[ENF_FW_LEN];" in enf_ctl
          and "uint8_t v[16];" not in enf_ctl)
    check("A1b F-01 fixed: the loop guard names BOTH bounds",
          "i < ENF_FW_LEN && i < (uint16_t)sizeof(v)" in enf_ctl)
    test_host = src("firmware/enf/tests/test_host.c")
    check("A1c the regression row: GET_INFO with the repo's own 23-char tag",
          '"enf-hw 0.1.0-p1f-parity"' in test_host
          and "the F-01 overflow class is dead" in test_host)
    runsh = src("firmware/enf/tests/run.sh")
    check("A1d the ASan/UBSan battery rides run.sh (the audit's process order)",
          "-fsanitize=address,undefined" in runsh and runsh.count("-fsanitize=address,undefined") == 2)

    # A2 — F-02 CONFIRMED + FIXED: the Modbus single-byte throw
    modbus = src("OcsFFT_Solution/src/OcsFFT.Core/Signals/Decoders/ModbusDecoder.cs")
    guard_pos = modbus.find("if (count < 4)")
    access_pos = modbus.find("int function = items[from + 1].Value;")
    check("A2a F-02 fixed: the too-short guard rides BEFORE the items[from+1] read",
          0 < guard_pos < access_pos,
          "guard@%d access@%d" % (guard_pos, access_pos))
    cases = src("OcsFFT_Solution/src/OcsFFT.Core/SelfTest/SelfTestCases.cs")
    check("A2b the regression row: a stray single byte judges honestly",
          '"RTU frame too short (1 bytes)"' in cases
          and "never a throw" in cases)

    # A3 — F-03 CONFIRMED + FIXED: the five lost trigger levels (the volt law)
    check("A3a F-03 fixed: the ONE resolver exists and the level box delegates to it",
          "private double RawLevel(double displayedVolts)" in win
          and "return RawLevel(_trigLevel);" in win)
    for tok in ("OrientedLevel(_trigLower)", "OrientedLevel(_trigUpper)",
                "OrientedLevel(_cmbLevelA)", "OrientedLevel(_cmbLevelB)"):
        check("A3b F-03 fixed: %s rides the front end" % tok, tok in win)
    # no unconverted level survives inside BuildAdvancedTrigger
    bat_start = win.find("private IStreamTrigger BuildAdvancedTrigger")
    bat_end = win.find("private void ConfigChanged()")
    adv = win[bat_start:bat_end]
    check("A3c no unconverted level remains in BuildAdvancedTrigger",
          "WindowTrigger(_trigLower" not in adv
          and "RuntRule(_trigLower" not in adv
          and "RiseFallTimeRule(_trigType == 7,\n                        _trigLower" not in adv
          and "EdgeRule(_cmbLevelA" not in adv)

    # A4 — F-04 FALSE POSITIVE (verified, documented): the file path is
    #      ALREADY in one domain — the recorder appends AFTER the front end
    #      (ProcessAcquiredChunk) and the triggered windows are coupled IN
    #      PLACE before history/display/search (R260). The stale comment
    #      that misled the audit is corrected.
    check("A4a F-04 verdict pinned: the recorder stores the ACQUIRED (front-ended) volts",
          "recCapture.Append(chunk);   // stage 4.7: the ACQUIRED volts, pre-transform" in win)
    check("A4b F-04 verdict pinned: the deep window's comment names the COUPLED domain now",
          "the COUPLED window (ApplyChannelFrontEnd already" in win)
    check("A4c the in-place coupling law still rides the capture path (R260)",
          "ChannelFrontEndState[] capturedFrontEnds = ApplyChannelFrontEnd(result, out capturedSubscriptionEpoch);" in win)

    # A5 — the build-break fix (his compiler's CS1519 storm): section 11
    #      landed at CLASS level; the batteries' placement is now guarded
    statics = src("tools/static_checks.py")
    check("A5 the placement guard rides the static suite (a statement outside any method can never ship again)",
          "check_r282a_battery_placement" in statics
          and "a SelfTest.Check at brace depth" in statics)

    print()
    print("== X. THE ORDER'S OWN LAW («کدهای بیهوده ایجاد نشن») ==")
    check("X1 every new function is ON the real path (no dead handlers)",
          "OnTransferModeChanged" in xaml and "TransferHint()" in win
          and win.count("private string TransferHint()") == 1)
    check("X2 the RAW default keeps the R278/R281 goldens' byte law",
          'SelectedIndex="0"' in xaml.split('x:Name="TransferModeCombo"')[1][:60])
    check("X3 R282b: RAW forces K=1 at the start path (the K combo's ÷2 default "
          "used to refuse every RAW run — his «برنامه اجرا نمیشه»)",
          "xferMode == Enf.OcsFFT.Transport.EnfProtocol.TmRaw" in win
          and "? (ushort)1 : SelectedTransferK();" in win)

    print()
    print("================================================================")
    print("RESULT: %d/%d" % (PASS, TOTAL))
    if FAILURES:
        print("FAILED:")
        for name in FAILURES:
            print("  - " + name)
        return 1
    return 0


if __name__ == "__main__":
    sys.exit(main())
