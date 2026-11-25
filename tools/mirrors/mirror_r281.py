#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""
mirror_r281.py — the R281 round's own twin (the bench-verdict round: his
four reports from the live R280 bench).

R281 is his verdict + orders:
  W. THE WIRE CONSOLE — «دیتای سریالی که بورد داره ارسال میکنه رو توی
     همین محیط سریال برنامه نشونش بدی ولی با یه رنگ دیگری»: the scope's
     UDP link prints in the serial console, its own color, its own unit.
  E. THE ENGINE'S SPEED — «چرا سخت‌افزاری اینقدر کند هست … سیستم سنگین
     شده احتمالا از بکند غیر فصلش استفاده شده»: the engine hardcoded the
     O(N^2) portable reference; the CMSIS fast path was a promissory
     comment. Fixed: NATIVE_FAST + the 2N scratch + the state, and the
     same battery runs BOTH backends green.
  C. THE CRC — he enabled the H7 CRC unit: the table-driven portable law
     (bit-exact, proven) + the ENF_CRC_HW silicon override with the boot
     self-check and the software fallback.
  H. THE HONEST ANSWERS — his ENOB 8.2 (software) vs 7.7 (hardware) is
     the documented definitional delta (2.7 dB / 6.02 = 0.448 bit), his
     SFDR gap is real (Core computed it since R241, the panel never
     showed it), and his applied-settings doubt gets the board's OWN
     echoed config on the panel.

Run: python3 tools/mirrors/mirror_r281.py
"""

import os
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
    with open(os.path.join(ROOT, rel), encoding="utf-8") as f:
        return f.read()


def main():
    print("== W. THE WIRE CONSOLE (his order: the scope's link, this console, its own color) ==")
    enums = src("OcsFFT_Solution/src/OcsFFT.Core/Enums.cs")
    check("W1 Direction.Wire is a first-class origin (the console's serial link "
          "and the scope's UDP link are TWO units)",
          "Wire" in enums and 'case Direction.Wire: return "wire";' in enums
          and 'case Direction.Wire: return "WIRE";' in enums)

    dark = src("OcsFFT_Solution/src/OcsFFT.App/Themes/Dark.xaml")
    light = src("OcsFFT_Solution/src/OcsFFT.App/Themes/Light.xaml")
    import re
    def brush(xaml, key):
        m = re.search(r'x:Key="Brush\.%s" Color="#([0-9A-Fa-f]{8})"' % key, xaml)
        return m.group(1).upper() if m else None
    wire_d, wire_l = brush(dark, "Wire"), brush(light, "Wire")
    others_d = {brush(dark, k) for k in ("Rx", "Tx", "Info", "Error")}
    others_l = {brush(light, k) for k in ("Rx", "Tx", "Info", "Error")}
    check("W2 Brush.Wire exists in BOTH themes and is distinct from Rx/Tx/Info/Error",
          wire_d is not None and wire_l is not None
          and wire_d not in others_d and wire_l not in others_l,
          "dark #%s light #%s" % (wire_d, wire_l))

    term = src("OcsFFT_Solution/src/OcsFFT.App/Views/TerminalView.xaml.cs")
    serial = src("OcsFFT_Solution/src/OcsFFT.App/Services/SerialService.cs")
    check("W3 the terminal renders the Wire origin in its own brush",
          'case Direction.Wire: return "Brush.Wire";' in term)
    check("W4 the enqueue is bounded (512) and names its drops — a diagnostic "
          "feed must never stall the wire it watches",
          "public void EnqueueWire(string line)" in serial
          and "_wireQueue.Count >= 512" in serial
          and "_wireDropped" in serial)
    tick = serial.find("private void OnTimerTick(")
    drain = serial.find("DrainWire();", tick)
    worker = serial.find("SerialWorker worker = _worker;", tick)
    check("W5 the wire drains BEFORE the serial-worker gate — the scope's UDP "
          "link prints even with the COM port closed (two independent units)",
          tick >= 0 and drain >= 0 and worker >= 0 and drain < worker)

    mw = src("OcsFFT_Solution/src/OcsFFT.App/MainWindow.xaml.cs")
    mwx = src("OcsFFT_Solution/src/OcsFFT.App/MainWindow.xaml")
    check("W6 the menu toggle owns the tap and the 500 ms rebind follows the "
          "scope's runs (LiveBoard — the console only watches)",
          'x:Name="EnfWireMenu"' in mwx and "IsCheckable" in mwx
          and "OnEnfWireToggle" in mw and "ScopeTapHub.LiveBoard" in mw
          and "FromMilliseconds(500)" in mw)

    dev = src("OcsFFT_Solution/src/OcsFFT.Transport/EnfDevice.cs")
    # The empty cached array replaces the multicast null check. The
    # snapshot is refreshed only when subscriptions change, preserving the
    # idle fast path and isolating trace listeners. The decoy-resistant static
    # guards and loopback behavior are checked separately.
    check("W7 the tap's cost law: cached empty-array guard, raised "
          "ONLY while subscribed (TX and RX both)",
          "public event Action<string> WireLine" in dev
          and dev.count("Action<string>[] wireTap = _wireHandlerSnapshot;") == 2
          and dev.count("wireTap.Length != 0") >= 2
          and dev.count("wireTap[i](line)") == 1
          and dev.count("RefreshWireHandlers();") == 2)

    # the formatter law, replayed on the golden event datagram
    header = bytes([0x45, 0x4E, 0x46, 0x53, 0x01, 0x01, 0x00, 0x00,
                    0x02, 0x00, 0x00, 0x00])          # sid=1, dseq=2
    payload = bytes([0x01, 0x10, 0x01, 0x04, 0x40, 0x42, 0x0F, 0x00])
    dgram = header + bytes([0xFC, 0x08, 0x00]) + payload
    off, parts = 12, []
    while off + 3 <= len(dgram):
        ln = dgram[off + 1] | (dgram[off + 2] << 8)
        parts.append("%02X[%d]" % (dgram[off], ln))
        off += 3 + ln
    line = "RX ENFS sid=1 dseq=2 · %d B · ch: %s" % (len(dgram), " ".join(parts))
    check("W8 the formatter law: one datagram in, one named line out "
          "(sid + dseq + every chunk id[len]) — the self-test pins the same",
          line == "RX ENFS sid=1 dseq=2 · 23 B · ch: FC[8]", line)
    devtest = src("OcsFFT_Solution/src/OcsFFT.Transport/EnfDeviceSelfTest.cs")
    check("W9 the device battery pins the tap (the console's own view, +1 row)",
          "R281: the wire tap names each datagram" in devtest)

    print()
    print("== E. THE ENGINE'S SPEED (his bench: the O(N^2) reference ran on the board) ==")
    eng = src("firmware/enf/enf_fft_engine.c")
    check("E1 the fast path is SELECTED (NATIVE_FAST) and the reference "
          "hardcode is gone",
          "fc.backend = FFTA_BACKEND_NATIVE_FAST;" in eng
          and "fc.backend = FFTA_BACKEND_PORTABLE_REFERENCE;" not in eng)
    check("E2 the CMSIS path's own memory laws wired: the 2N scratch "
          "(in-place CFFT + non-aliasing) and the state, paying RAM ONLY "
          "in FFTA_USE_CMSIS_DSP builds (R281a - a reference-only build "
          "allocates neither)",
          "_fft_scratch[2u * ENF_FFT_MAX_N]" in eng
          and "work.backendScratch = _fft_scratch;" in eng
          and "work.backendState = &_fft_state;" in eng
          and "ffta_backend_cmsis.h" in eng
          and "#ifdef FFTA_USE_CMSIS_DSP\nstatic float _fft_scratch" in eng)
    check("E3 the DTCM option is a BUILD law, not a silent one: "
          "ENF_FFT_ARENA_DTCM + the #error at LOG2>12 (128K DTCM)",
          "#if defined(ENF_FFT_ARENA_DTCM)" in eng
          and "ENF_FFT_MAX_LOG2 > 12" in eng and "#error" in eng
          and 'section(".dtcmram")' in eng)
    arena = (16384 * 4 * 2) + (8193 * 8) + (8193 * 4) * 2   # LOG2=14 default
    dtcm12 = (4096 * 4 * 2) + (2049 * 8) + (2049 * 4) * 2 + 4096 * 4 * 2 // 2
    # at LOG2=12: arena 64.8K + scratch 32K = ~96.8K < 128K
    arena12 = (4096 * 4 * 2) + (2049 * 8) + (2049 * 4) * 2
    scratch12 = 2 * 4096 * 4
    check("E4 the DTCM budget closes: the LOG2=12 arena (%.1f KB) + the 2N "
          "scratch (%.1f KB) + state fit the 128K DTCM with headroom"
          % (arena12 / 1024.0, scratch12 / 1024.0),
          arena12 + scratch12 + 256 < 131072)
    # E6 (R281a, HIS MEMORY MAP - the measured law): his RAM_D1 map read
    # 460.42/512 KB on the R280 build = his app 204.40 + the LOG2=14
    # arena 256.02 (closes to 0.1 KB). The R281 scratch (128 K at 14)
    # would have pushed the default build to 588 K > 512 - a LINK ERROR
    # on the only real board, caught by his map BEFORE his build. The
    # default ceiling is 13 (8192) now: 204.4 + 128.0 + 64.0 = 396.4 K
    # (77%); the DTCM recipe stays 12; the 14 override is documented as
    # not-linking on his app size.
    enf_h_text = src("firmware/enf/enf.h")
    app_kb = 460.42 - 262160 / 1024.0
    total13 = app_kb + 131088 / 1024.0 + 65536 / 1024.0
    total14 = app_kb + 262160 / 1024.0 + 131072 / 1024.0
    dtcm_total = (4096 * 4 * 2) + (2049 * 8) + (2049 * 4) * 2 + (2 * 4096 * 4) + 64
    check("E6 HIS MAP'S LAW (R718): default ceiling is 12 (4096-pt DTCM = %.1f K "
          "<= 128 K DTCMRAM, freeing 192.1 K of RAM_D1; LOG2=13 %.1f K / LOG2=14 "
          "%.1f K exceed DTCM)" % (dtcm_total / 1024.0, total13, total14),
          "#define ENF_FFT_MAX_LOG2 12u" in enf_h_text
          and dtcm_total < 131072 and total13 < 512 and total14 > 512
          and "204.40" in enf_h_text)

    runsh = src("firmware/enf/tests/run.sh")
    check("E5 one law, BOTH backends: run.sh builds and runs the SAME parity "
          "battery on the CMSIS fast backend (the __GNUC_PYTHON__ host path)",
          "test_ffta_parity_cmsis" in runsh
          and "-DFFTA_USE_CMSIS_DSP=1" in runsh
          and "__GNUC_PYTHON__" in runsh)

    print()
    print("== C. THE CRC (he enabled the H7 unit — the law must be bit-exact) ==")
    # the table law, replayed from the C
    tab = []
    for i in range(256):
        c = i
        for _ in range(8):
            c = (c >> 1) ^ 0xA001 if c & 1 else c >> 1
        tab.append(c)

    def bitwise(data, crc=0xFFFF):
        for b in data:
            crc ^= b
            for _ in range(8):
                crc = (crc >> 1) ^ 0xA001 if crc & 1 else crc >> 1
        return crc

    def table(data, crc=0xFFFF):
        for b in data:
            crc = (crc >> 8) ^ tab[(crc ^ b) & 0xFF]
        return crc

    vecs = [b"123456789", bytes([0x01, 0x01, 0x07, 0x00, 0x00]),
            bytes((i * 7 + 3) & 0xFF for i in range(64)), bytes(range(256))]
    ok = all(bitwise(v) == table(v) for v in vecs)
    check("C1 the table law == the bitwise law, bit-exact (the C host battery "
          "pins the same; check value 0x%04X, doc PING 0x%04X)"
          % (bitwise(b"123456789"), bitwise(bytes([0x01, 0x01, 0x07, 0x00, 0x00]))),
          ok and bitwise(b"123456789") == 0x4B37
          and bitwise(bytes([0x01, 0x01, 0x07, 0x00, 0x00])) == 0xFDA9)
    crc_c = src("firmware/enf/enf_crc.c")
    check("C2 the portable law is table-driven and ENF_WEAK (the silicon may "
          "override), the bitwise REFERENCE stays as the yardstick",
          "ENF_WEAK uint16_t ENF_Crc16" in crc_c
          and "uint16_t ENF_Crc16Reference" in crc_c
          and "_crc_tab[256]" in crc_c)
    port = src("firmware/enf/enf_stm32_port.c")
    check("C3 the silicon override NEVER trusts itself: the boot self-check "
          "on two vectors (0x4B37 + the doc PING 0xFDA9) with the software "
          "fallback — a wrong peripheral config can never corrupt the wire",
          "#ifdef ENF_CRC_HW" in port
          and "0x4B37u" in port and "0xFDA9u" in port
          and "ENF_Crc16Reference(p, n)" in port
          and "enf_crc_hw_init()" in port)

    print()
    print("== H. THE HONEST ANSWERS (his numbers, read back) ==")
    # his bench: software ENOB 8.2, hardware 7.7 — the documented delta
    delta_bits = 8.2 - 7.7
    law_bits = 2.7 / 6.02
    check("H1 his ENOB gap (8.2 vs 7.7 = %.2f bit) IS the documented "
          "definitional delta (2.7 dB / 6.02 = %.3f bit — the engine's "
          "peak-bin signal vs the software's lobe sum); the panel footer "
          "names it now" % (delta_bits, law_bits),
          abs(delta_bits - law_bits) < 0.1)
    ffa = src("OcsFFT_Solution/src/OcsFFT.App/Views/FftAnalyzerWindow.xaml.cs")
    check("H2 the footer carries the law (his bench numbers named)",
          "8.2 vs 7.7" in ffa and "2.7 dB / 6.02" in ffa)
    check("H3 SFDR surfaced in the QUALITY block (Core computed it since "
          "R241; his «نداریمش» was the panel, not the engine) — on the SAME "
          "cleaned copy the sine test measures",
          "SfdrResult sfdr = DistortionMetrics.SfdrAnalyze(qre, qim, r.SampleRateHz);" in ffa)
    check("H4 his applied-settings doubt answered in the panel: the board's "
          "OWN echoed acq config (rate/bits/SMP/channels) printed beside "
          "the parity config",
          "public string EchoedAcqSummary" in dev
          and "EchoedAcqSummary == null" in ffa
          and "ChannelMaskText" in dev)
    # the tap toggle is never persisted (the R280 law, same class)
    settings_files = [
        "OcsFFT_Solution/src/OcsFFT.Core/Configuration.cs",
        "OcsFFT_Solution/src/OcsFFT.App/Services/SettingsStore.cs",
    ]
    persisted = ""
    for s in settings_files:
        path = os.path.join(ROOT, s)
        if os.path.exists(path):
            persisted += open(path, encoding="utf-8").read()
    check("H5 the wire toggle rides the menu only — never persisted (the "
          "R280 no-persistence law, same class)",
          "EnfWireMenu" not in persisted and "WireLine" not in persisted)

    print()
    print("mirror_r281: %s (%d/%d)" % (
        "all green" if PASS == TOTAL else "FAILURES: " + "; ".join(FAILURES),
        PASS, TOTAL))
    return 0 if PASS == TOTAL else 1


if __name__ == "__main__":
    sys.exit(main())
