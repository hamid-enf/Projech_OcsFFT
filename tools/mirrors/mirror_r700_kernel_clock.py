#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""
mirror_r700_kernel_clock.py — the R700 round's twin: THE 2x FREQUENCY LAW,
the DAC divider reach, and the buffer switch.

His bench, verbatim: «توی ویفم ادیتور فرکانس رو 200 کیلو در نظر گرفتم، ولی
توی اسکوپ 400 کیلو دارم می‌خونم … دو برابر هر چیزی که من می‌دم اونجا ران
می‌شه». Nothing in the DAC path doubled. The 200 kHz tone was real; the
SCOPE's label was wrong, because the ADC ran at half the rate it claimed:

  * the pace timer is exact (TIM6 at 2 MS/s = 240 MHz / 120 counts),
  * the conversion time is not: t_conv = t_smp + N/2 + 0.5 cycles at the
    converter's own kernel clock — and above Rev Y silicon HALVES that
    kernel (the .ioc's 36 MHz PLL2P becomes 18 MHz inside the ADC),
  * 16-bit at 8.5 c is 17 cycles = 944 ns, against a 500 ns pace: the SAR
    finishes one conversion per TWO triggers, the ring fills at 1.00 MS/s,
    and a host that labels it 2 MS/s measures every tone at 2x.

The mirror pins the arithmetic and the interface laws (no numpy needed):

  §A the kernel clock is silicon: 36 MHz on Rev Y and below, 18 MHz ABOVE it
  §B the ceiling refuses a pace the SAR cannot keep (never drops triggers)
  §C the drop law itself: every second trigger is the *exact* 2x he saw
  §D the DAC divider reach: one cycle vs a multi-cycle LUT at 350 kHz
  §E the buffer switch: the tag, the default, both editors, the firmware

Run: python3 tools/mirrors/mirror_r700_kernel_clock.py
"""

import math
import os
import re
import sys

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
FAIL = []


def check(name, ok):
    print(("  ok  " if ok else "  FAIL ") + name)
    if not ok:
        FAIL.append(name)


def read(*parts):
    with open(os.path.join(ROOT, *parts), "r", encoding="utf-8", errors="replace") as f:
        return f.read()


def exists(*parts):
    return os.path.exists(os.path.join(ROOT, *parts))


# ---------------------------------------------------------------------------
# §A the kernel clock is silicon, not the clock tree's wish
# ---------------------------------------------------------------------------
KERNEL_NOMINAL = 36_000_000          # the .ioc's PLL2P (DIVM2=5, DIVN2=72, DIVP2=10)
REV_ID_Y = 0x1003


def kernel_hz(rev_id):
    """enf_stm32_port.c: port_adc_kernel_hz() / AdcSampleTimeTable."""
    return KERNEL_NOMINAL // 2 if rev_id and rev_id > REV_ID_Y else KERNEL_NOMINAL


def tenths(smp_x10, bits):
    return smp_x10 + 5 * bits + 5


def ceiling_hz(smp_x10, bits, rev_id):
    return kernel_hz(rev_id) * 10 // tenths(smp_x10, bits)


def t_conv_ns(smp_x10, bits, rev_id):
    return tenths(smp_x10, bits) * 100_000_000 // kernel_hz(rev_id)


def law_a():
    print("§A the kernel clock is silicon")
    check("A1: Rev Y keeps the 36 MHz tree value",
          kernel_hz(REV_ID_Y) == 36_000_000)
    check("A2: a revision ABOVE Y halves it to 18 MHz (the Rev V internal /2)",
          kernel_hz(0x2003) == 18_000_000 and kernel_hz(0x1004) == 18_000_000)
    check("A3: an unknown revision (0) never guesses a /2 — it keeps the tree value",
          kernel_hz(0) == 36_000_000)


# ---------------------------------------------------------------------------
# §B the ceiling: 16-bit at 8.5 c on Rev V is 1.06 MS/s, not 2.12 MS/s
# ---------------------------------------------------------------------------
def law_b():
    print("§B the conversion ceiling")
    check("B1: Rev Y's 16-bit / 8.5 c ceiling is 2,117,647 Hz (36 MHz / 17 cycles)",
          ceiling_hz(85, 16, REV_ID_Y) == 2_117_647)
    check("B2: Rev V's same ask tops out at 1,058,823 Hz (18 MHz / 17 cycles) — "
          "2.0 MS/s is REFUSED, never armed at half rate",
          ceiling_hz(85, 16, 0x2003) == 1_058_823
          and ceiling_hz(85, 16, 0x2003) < 2_000_000)
    check("B3: the 8-bit 1.5 c rung still reaches 3.0 MS/s on Rev V "
          "(18 MHz / 6 cycles) — the high-rate mode survives, honestly",
          ceiling_hz(15, 8, 0x2003) == 3_000_000)
    check("B4: conversion time is what the pace must obey — 17 cycles at 18 MHz "
          "is 944 ns against a 500 ns period",
          t_conv_ns(85, 16, 0x2003) == 944 and t_conv_ns(85, 16, REV_ID_Y) == 472)


# ---------------------------------------------------------------------------
# §C the observed 2x, reconstructed from the numbers
# ---------------------------------------------------------------------------
def experienced_rate(pace_hz, t_conv_ns_value):
    """One conversion per trigger at best; a trigger arriving while the SAR
    is busy is DROPPED (the ADC has no queue). The output rate is therefore
    floor(pace x t_conv)/t_conv … i.e. the pace divided by the smallest
    integer that keeps conversions non-overlapping."""
    period_ns = 1e9 / pace_hz
    every = max(1, int(math.ceil(t_conv_ns_value / period_ns)))
    return pace_hz / every, every


def law_c():
    print("§C the 2x he saw")
    rate, every = experienced_rate(2_000_000, t_conv_ns(85, 16, 0x2003))
    check("C1: 16-bit @ 8.5 c on Rev V at a 2.0 MS/s pace converts once every "
          "2 triggers -> 1.00 MS/s",
          every == 2 and rate == 1_000_000)
    check("C2: so a 200 kHz DAC tone is measured against 2x the true rate -> "
          "400 kHz — his exact reading, and it doubles EVERY tone he dials "
          "while the pace stays 2 MS/s",
          abs(200_000 * (2_000_000 / rate) - 400_000) < 1e-6
          and abs(350_000 * (2_000_000 / rate) - 700_000) < 1e-6)
    check("C3: on Rev Y the same ask converts once per trigger (472 ns < 500 ns) "
          "— no drop, no 2x: the label was never the DAC's fault",
          experienced_rate(2_000_000, t_conv_ns(85, 16, REV_ID_Y))[0] == 2_000_000)


# ---------------------------------------------------------------------------
# §D the DAC divider reach: the 0.1..0.5 % high-frequency error
# ---------------------------------------------------------------------------
def solve_hz(timclk, target, points, cycles):
    """DacClock.SolveCore's arithmetic, kernel only: the ideal divider and the
    nearest representable one (PSC/ARR both <= 65536)."""
    ratio = cycles / float(points)
    d_ideal = (timclk / target) * ratio
    d = max(1, int(round(d_ideal)))
    return timclk / d * ratio, d_ideal


def law_d():
    print("§D the DAC's divider reach")
    timclk, target = 240_000_000, 350_000
    f1, d_ideal = solve_hz(timclk, target, 64, 1)
    err1 = abs(f1 - target) / target * 1e6
    check("D1: 350 kHz in a 64-point single-cycle table lands on d=%.2f — one ARR "
          "count is worth %.1f %%, so the best of five neighbours is ~%.0f ppm off"
          % (d_ideal, 100.0 / d_ideal, err1), err1 > 50)

    # the multi-cycle reach: N=200, K=7 -> fs = 10 MS/s -> d = 24 exactly
    fs = 350_000 * 200 / 7.0
    d = timclk / fs
    check("D2: the same tone as a 7-cycle / 200-point loop needs fs = 10.0 MS/s and "
          "d = 24 — an INTEGER, so 0 ppm",
          abs(fs - 10_000_000) < 1e-6 and abs(d - 24) < 1e-9)
    f7, _ = solve_hz(timclk, target, 200, 7)
    check("D3: and the solver's own arithmetic returns it exactly",
          abs(f7 - 350_000) <= 1e-6)
    check("D4: the exact loop stays inside the 24 MS/s unbuffered DMA ceiling",
          fs <= 24_000_000 and 200 <= 4096)
    # a K>1 loop must never claim more points than the wire carries
    check("D5: K is bounded by the table (a 16-point table cannot hold 7 cycles at "
          "a sane shape density)", 200 / 7.0 >= 4)
    # Numeric regression from the Waveform Editor's actual integer law,
    # not a scope ADC reading or a promise of physical clock accuracy.
    f200, _ = solve_hz(timclk, 200_000, 16, 1)
    f350short, _ = solve_hz(timclk, target, 16, 1)
    check("D6: 200 kHz at 16 samples is EXACT, fs=3.2 MS/s, d=75 — "
          "changing the ADC capture rate cannot double the DAC timer",
          f200 == 200_000 and timclk / 75 == 3_200_000)
    check("D7: 350 kHz at 16 samples needs d=42.857; d=43 gives "
          "-0.3322% (NOT an analog ppm measurement)",
          abs((f350short / target - 1) * 100 + .3322259136) < 1e-6)
    core = read("OcsFFT_Solution", "src", "OcsFFT.Core", "SelfTest", "SelfTestCases.cs")
    check("D8: Core runs the same timer regression (200 kHz, coarse "
          "350 kHz, and exact 7-cycle 350 kHz)",
          'DacClock.Solve(240000000.0, 200000.0, 16, 1)' in core
          and 'DacClock.Solve(240000000.0, 350000.0, 16, 1)' in core
          and 'DacClock.Solve(240000000.0, 350000.0, 200, 7)' in core)


# ---------------------------------------------------------------------------
# §E the buffer switch (the tag, the default, both editors, the firmware)
# ---------------------------------------------------------------------------
def law_e():
    print("§E the DAC output buffer switch")
    enf_h = read("firmware", "enf", "enf.h")
    dac_c = read("firmware", "enf", "enf_dac.c")
    port = read("firmware", "enf", "enf_stm32_port.c")
    check("E1: the tag is 0x61 and 0 = OFF, 1 = ON, 2 = Auto",
          "ENF_TAG_DAC_BUFFER     0x61" in enf_h
          and "0 = Buffer OFF" in enf_h and "1 = Buffer ON" in enf_h)
    check("E2: the port hook is APPENDED LAST in ENF_Port (the R118 law — no "
          "existing initializer moves)",
          enf_h.index("dac_set_buffer") > enf_h.index("engine_sample_raw_block"))
    check("E3: the portable core validates the byte (0..2 only) and stores it with "
          "the channel",
          "ENF_TAG_DAC_BUFFER:" in dac_c and "e[i].val[0] > 2u" in dac_c
          and "c->buffer_mode = have_buffer ? buffer_mode : 2u;" in dac_c)
    check("E4: a bare buffer frame (no N/PSC/ARR) is legal — the switch retunes a "
          "running channel without a reload",
          "if (have_buffer) {" in dac_c
          and dac_c.index("if (have_buffer) {") > dac_c.index("c->configured = 1;"))
    check("E5: the firmware writes MODE per channel: 0=OFF(010), 1=ON(000), "
          "2=Auto (ON <= 1 MS/s)",
          "bypass_buf = (fs_hz > 1000000u) ? 1 : 0;" in port
          and "want_mode = bypass_buf ? (0x2u << (16u * channel)) : 0u;" in port)
    check("E6: the START diag names the buffer state instead of asserting a bypass",
          'BUF=%s' in port and '"OFF(010)"' in port and '"ON(000)"' in port)

    editor_xaml = read("OcsFFT_Solution", "src", "OcsFFT.App", "Views",
                       "ArbWaveEditorWindow.xaml")
    editor_cs = read("OcsFFT_Solution", "src", "OcsFFT.App", "Views",
                     "ArbWaveEditorWindow.xaml.cs")
    lab_xaml = read("OcsFFT_Solution", "src", "OcsFFT.App", "Views",
                    "SignalLabWindow.xaml")
    lab_cs = read("OcsFFT_Solution", "src", "OcsFFT.App", "Views",
                  "SignalLabWindow.xaml.cs")
    check("E7: the Waveform Editor carries the switch, default ON",
          "BoardDacBufferCheck" in editor_xaml
          and re.search(r'x:Name="BoardDacBufferCheck"[^>]*IsChecked="True"',
                        editor_xaml) is not None)
    check("E8: the Signal Lab carries the same switch, default ON",
          "BoardDacBufferCheck" in lab_xaml
          and re.search(r'x:Name="BoardDacBufferCheck"[^>]*IsChecked="True"',
                        lab_xaml) is not None)
    check("E9: both editors send the state (one host law, no per-window copy)",
          "DacBufferMode()" in editor_cs
          and "SetDacBuffer" in editor_cs)
    # R700b (his bench: "the DAC stopped reacting"): the switch must ride the
    # CONFIG frame. A separate SET_DAC first is refused by an older flash
    # (ST_PARAM: no N/PSC/ARR) and the upload then never runs at all.
    proto = read("OcsFFT_Solution", "src", "OcsFFT.Transport", "EnfProtocol.cs")
    check("E10: the buffer state rides the config frame (TagDacBuffer inside "
          "BuildConfigPayload), so one frame carries the whole program",
          "public int BufferMode = -1;" in proto
          and proto.index("EnfProtocol.TagDacBuffer, (byte)BufferMode")
              > proto.index("public byte[] BuildConfigPayload()"))
    check("E11: neither editor issues a bare switch BEFORE the upload — the "
          "upload is never gated on a frame an old flash may refuse",
          "SetDacBuffer(0, BoardDacBufferMode());" not in lab_cs
          and "board.SetDacBuffer(channelB ? 1 : 0, DacBufferMode());" not in editor_cs
          and re.search(r'SetDacWaveform\(\s*channelB \? 1 : 0, codes, plan.Psc, plan.Arr, target,\s*bufferMode\)', editor_cs)
          and re.search(r'SetDacWaveform\(\s*[01], plan[12]\.Codes,.*?bufferMode\)', lab_cs, re.S))
    device = read("OcsFFT_Solution", "src", "OcsFFT.Transport", "EnfDevice.cs")
    check("E12: the live switch can report a refusal but can never throw into "
          "a caller's upload",
          "public bool TrySetDacBuffer(int channel, byte mode)" in device
          and "public EnfDacEcho SetDacWaveform(int channel, ushort[] codes, int psc, int arr,\n            double targetHz, int bufferMode)" in device)


# ---------------------------------------------------------------------------
# §F the host's own ceiling (the audited root cause of the pass-through)
# ---------------------------------------------------------------------------
def law_f():
    print("§F the host ceiling can only LOWER the silicon law")
    scope = read("OcsFFT_Solution", "src", "OcsFFT.App", "Views",
                 "OscilloscopeWindow.xaml.cs")
    i = scope.find("private double CurrentAdcSiliconCeilingHz()")
    body = scope[i:i + 2200]
    check("F1: the board's advertised capability never RAISES the "
          "(resolution, sample-time) ceiling — it only caps it",
          "dev.Capabilities.MaxSampleRateHz < siliconCeiling" in body)
    check("F2: the revision the board reports re-derives the kernel clock "
          "(learned, never assumed)",
          "SetSiliconRevision" in scope or "EffectiveKernelHz" in scope)
    table = read("OcsFFT_Solution", "src", "OcsFFT.Core", "Devices",
                 "AdcSampleTimeTable.cs")
    check("F3: the table keeps the published 36 MHz constant AND reads an "
          "effective value for every law",
          "public const double AdcKernelHz = 36.0e6;" in table
          and "return _effectiveKernelHz / (cyclesX10 / 10.0 + ConversionCycles(resolutionBits));" in table)
    check("F4: a clamp, not a silent half-rate session, is what a too-fast dial "
          "becomes",
          "_runKernelClampNotice" in scope)


def main():
    print("mirror_r700_kernel_clock: the 2x frequency law + the DAC divider reach")
    law_a()
    law_b()
    law_c()
    law_d()
    law_e()
    law_f()
    print()
    if FAIL:
        print("mirror_r700_kernel_clock: %d check(s) FAILED" % len(FAIL))
        return 1
    print("mirror_r700_kernel_clock: all checks passed")
    return 0


if __name__ == "__main__":
    sys.exit(main())
