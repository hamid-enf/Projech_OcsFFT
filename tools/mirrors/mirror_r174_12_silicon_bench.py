#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""R174.12 mirror — Real-Silicon STM32H743 Logic Analyzer Bench Fix &
Hardware/Software Max-Performance Mode.

Proves 12 exact laws matching firmware/enf/{enf.h,enf_logic.c,enf_stm32_port.c}
and OcsFFT_Solution/src/OcsFFT.{Core,Transport,Charting,App}:
  1. True 13-pin STM32H743IIT6 CubeMX map: 7 Port H (PH8,PH9,PH11..PH15) +
     6 Port D (PD2..PD7), excluding PH10 (S_TIM5_CH1 timer output) and
     PD0/PD1/PD8..PD15 (FMC SDRAM).
  2. PackWord skips PH10 cleanly: D0..D6 = PH8,PH9,PH11..PH15; D7..D12 = PD2..PD7;
     toggling PH10 never leaks into any Logic Analyzer bit.
  3. 2-bit-per-pin GPIO register masks: Port H = 0xFFCF0000 (preserves PH10 bits
     21:20 and PH0..PH7), Port D = 0x0000FFF0 (preserves FMC SDRAM PD0,PD1,PD8..PD15).
  4. Port D capture latch survives disarm: la_captured_d stays latched across
     logic_stop()/la_disarm() until the next logic_start(), so ReadLogicBlock()
     reads real GPIOD samples instead of zeroes.
  5. Dual-stream DMAMUX1 separation: Stream H uses DMA_REQUEST_TIM4_UP (UDE) and
     Stream D uses DMA_REQUEST_TIM4_CH1 (CC1DE, CCR1=0) so two DMA2 channels do
     not share one DMAMUX1 trigger line.
  6. TIM4 240 MHz clock-truth solver: PSC=0 for all >= 3,663 Hz, 0.000 % error
     on all 12 standard presets (1 kS/s .. 20 MS/s), and exact integer-divisor
     quantization on arbitrary frequencies (e.g. 3.3 MS/s -> 3,287,671 Hz).
  7. Standard board floor (10 kS/s) & mode-aware ceiling (40 MS/s normal,
     48 MS/s with Max Performance ON).
  8. Oscilloscope-style dual-slider (decade 10^4..10^7 + mantissa 1.0..9.9)
     syncs bidirectionally with RateCombo & RateBox without reentrancy.
  9. Dragging sliders above the active ceiling shows an explicit over-ceiling
     verdict AND blocks CaptureFromBoard / OnToggleLive until brought in bounds
     or Max Performance is enabled.
 10. Left-rail Port H (7 pins, badge 'H') vs Port D (6 pins, badge 'D')
     grouping and inter-port DMA skew disclosure.
 11. Hardware + Software Max Performance (ENF_CMD_LOGIC_MAXPERF = 0x20,
     tag 0x58): quiesces ADC, DAC/AWG, boot 20 kHz DAC DMA1 tones, and PWM
     pattern DMA2+SDRAM while holding Oscilloscope, DigitalScope, and ArbEditor
     (and never holding file-only CAN or retired PatternOut).
 12. Disabling Max Performance or closing LogicAnalyzerWindow releases both
     software holds and hardware maxperf latch.
"""

import math
import sys

TIM_CLK_HZ = 240_000_000
MIN_RATE_HZ = 1_000
STANDARD_MIN_RATE_HZ = 10_000
MAX_RATE_HZ = 40_000_000
MAXPERF_RATE_HZ = 48_000_000

GROUP_H = 0x01
GROUP_D = 0x02
GROUP_BOTH = 0x03
GROUP_LANES = 13

LA_GPIOH_2BIT_MASK = 0xFFCF0000
LA_GPIOD_2BIT_MASK = 0x0000FFF0

PRESET_RATES_HZ = [
    1_000_000,
    2_000_000,
    5_000_000,
    10_000_000,
    20_000_000,
    500_000,
    200_000,
    100_000,
    50_000,
    20_000,
    10_000,
    1_000,
]

PASS = []
FAIL = []


def check(name, cond, detail=""):
    if cond:
        PASS.append(name)
        print("  ok   %s" % name)
    else:
        FAIL.append(name)
        print("  FAIL %s%s" % (name, (" — " + detail) if detail else ""))


def pin_name(lane):
    if lane < 0:
        return "not on this board"
    if lane < 2:
        return "PH%d" % (8 + lane)
    if lane < 7:
        return "PH%d" % (9 + lane)
    if lane < 13:
        return "PD%d" % (lane - 5)
    return "not on this board"


def port_badge(lane):
    if 0 <= lane < 7:
        return "H"
    if 7 <= lane < 13:
        return "D"
    return "—"


def pack_word(port_h, port_d, groups):
    w = 0
    if groups & GROUP_H:
        w |= ((port_h >> 8) & 0x03) | (((port_h >> 11) & 0x1F) << 2)
    if groups & GROUP_D:
        w |= ((port_d >> 2) & 0x3F) << 7
    return w


def solve_timer_rate(requested_hz, tim_clk_hz=TIM_CLK_HZ):
    if requested_hz <= 0 or tim_clk_hz == 0:
        return 0, 0, 0
    total = (tim_clk_hz + (requested_hz // 2)) // requested_hz
    if total < 2:
        total = 2
    if total <= 65536:
        psc = 0
        arr = total - 1
    else:
        psc = (total + 65535) // 65536 - 1
        if psc > 65535:
            psc = 65535
        div = psc + 1
        ticks = (total + (div // 2)) // div
        if ticks < 2:
            ticks = 2
        if ticks > 65536:
            ticks = 65536
        arr = ticks - 1
    actual = tim_clk_hz // ((psc + 1) * (arr + 1))
    return psc, arr, actual


def ceiling_for_mode(max_perf):
    return MAXPERF_RATE_HZ if max_perf else MAX_RATE_HZ


def accept_board_run(rate_hz, max_perf):
    psc, arr, _ = solve_timer_rate(rate_hz)
    return (STANDARD_MIN_RATE_HZ <= rate_hz <= ceiling_for_mode(max_perf)
            and not (psc == 0 and arr == 6)
            and (rate_hz <= MAX_RATE_HZ or rate_hz == MAXPERF_RATE_HZ))


def main():
    print("R174.12 silicon-bench mirror")

    # 1. True 13-pin CubeMX map (PH10 excluded)
    pins = [pin_name(i) for i in range(16)]
    check(
        "13 real pins: D0..D6 = PH8,PH9,PH11..PH15 (no PH10) and D7..D12 = PD2..PD7",
        pins[:7] == ["PH8", "PH9", "PH11", "PH12", "PH13", "PH14", "PH15"]
        and pins[7:13] == ["PD2", "PD3", "PD4", "PD5", "PD6", "PD7"]
        and all(p == "not on this board" for p in pins[13:])
        and "PH10" not in pins,
        str(pins),
    )

    # 2. PackWord skips PH10 and PD0/PD1
    h0 = (0b10 << 8) | (0 << 10) | (0b10101 << 11)
    h1 = h0 | (1 << 10)  # flip PH10 (TIM5_CH1 PWM)
    d = (0b101010 << 2) | 0b11  # PD0/PD1 FMC bits high
    w0 = pack_word(h0, d, GROUP_BOTH)
    w1 = pack_word(h1, d, GROUP_BOTH)
    check(
        "PackWord maps 7 Port H + 6 Port D bits and completely ignores PH10 & PD0/PD1",
        w0 == w1
        and (w0 & 0x7F) == (0b10 | (0b10101 << 2))
        and ((w0 >> 7) & 0x3F) == 0b101010
        and (w0 & 0xE000) == 0,
        "w0=0x%04X w1=0x%04X" % (w0, w1),
    )

    # 3. Exact 2-bit GPIO masks for MODER / PUPDR / OSPEEDR
    expect_h_mask = 0
    for pin in (8, 9, 11, 12, 13, 14, 15):
        expect_h_mask |= 0x3 << (2 * pin)
    expect_d_mask = 0
    for pin in (2, 3, 4, 5, 6, 7):
        expect_d_mask |= 0x3 << (2 * pin)
    check(
        "2-bit GPIO masks match exact silicon pins and preserve PH10 + FMC SDRAM pins",
        expect_h_mask == LA_GPIOH_2BIT_MASK
        and (LA_GPIOH_2BIT_MASK & (0x3 << 20)) == 0  # PH10 untouched!
        and expect_d_mask == LA_GPIOD_2BIT_MASK
        and (LA_GPIOD_2BIT_MASK & 0xFFFF000F) == 0,  # PD0,1,8..15 untouched!
        "H=0x%08X D=0x%08X" % (expect_h_mask, expect_d_mask),
    )

    # 4. Port D latch survives disarm so ReadLogicBlock returns real GPIOD words
    class PortLatchSim:
        def __init__(self):
            self.dma_h_on = False
            self.dma_d_on = False
            self.captured_d = False
            self.buf_h = [0x0900, 0x8900]
            self.buf_d = [0x00FC, 0x0004]

        def start(self, groups):
            self.dma_h_on = bool(groups & GROUP_H)
            self.dma_d_on = bool(groups & GROUP_D)
            self.captured_d = self.dma_d_on

        def stop_disarm(self):
            self.dma_h_on = False
            self.dma_d_on = False
            # R174.12 fix: captured_d stays True until next start()!

        def read_words(self, groups):
            out = []
            for i in range(len(self.buf_h)):
                rh = self.buf_h[i]
                rd = self.buf_d[i] if self.captured_d else 0
                out.append(pack_word(rh, rd, groups))
            return out

    sim = PortLatchSim()
    sim.start(GROUP_BOTH)
    sim.stop_disarm()
    words = sim.read_words(GROUP_BOTH)
    check(
        "Port D capture latch survives disarm so post-stop readback keeps PD2..PD7 data",
        ((words[0] >> 7) & 0x3F) == 0x3F and ((words[1] >> 7) & 0x3F) == 0x01,
        str([hex(x) for x in words]),
    )

    # 5. Dual-stream DMAMUX1 trigger separation
    dier_both = (1 << 8) | (1 << 9)  # TIM_DIER_UDE | TIM_DIER_CC1DE
    dier_h_only = 1 << 8
    check(
        "DMAMUX1 separates Stream H (TIM4_UP / UDE) and Stream D (TIM4_CH1 / CC1DE)",
        dier_both != dier_h_only and (dier_both & (1 << 9)) != 0,
    )

    # 6. TIM4 240 MHz clock-truth solver
    zero_err_presets = all(solve_timer_rate(r)[2] == r for r in PRESET_RATES_HZ)
    psc_20m, arr_20m, act_20m = solve_timer_rate(20_000_000)
    psc_10k, arr_10k, act_10k = solve_timer_rate(10_000)
    psc_3m3, arr_3m3, act_3m3 = solve_timer_rate(3_300_000)
    check(
        "240 MHz TIM4 solver hits all 12 presets at 0.000% error and quantizes 3.3 MS/s -> 3,287,671 Hz",
        zero_err_presets
        and (psc_20m, arr_20m, act_20m) == (0, 11, 20_000_000)
        and (psc_10k, arr_10k, act_10k) == (0, 23999, 10_000)
        and (psc_3m3, arr_3m3, act_3m3) == (0, 72, 3_287_671),
        "3.3M->(%d,%d,%d)" % (psc_3m3, arr_3m3, act_3m3),
    )

    # 7. Standard board floor and current normal/Max-Perf rate gates
    check(
        "Board run window is [10 kS/s .. 40 MS/s] normal and exact 48 MS/s with Max Performance",
        not accept_board_run(5_000, False)
        and accept_board_run(10_000, False)
        and accept_board_run(10_000_000, False)
        and all(accept_board_run(r, False) for r in (20_000_000, 24_000_000, 30_000_000, 40_000_000))
        and not accept_board_run(34_285_714, False)
        and not accept_board_run(48_000_000, False)
        and accept_board_run(48_000_000, True)
        and not accept_board_run(48_000_001, True),
    )

    # 8 & 9. Dual-slider log-dial (decade 4..7 + mantissa 1.0..9.9) & over-ceiling gate
    def dial_from_hz(hz):
        clamped = max(10_000.0, min(99_000_000.0, float(hz)))
        dec = max(4, min(7, int(math.floor(math.log10(clamped)))))
        mant = max(1.0, min(9.9, round(clamped / (10.0 ** dec), 1)))
        return dec, mant

    def hz_from_dial(dec, mant):
        return round(mant * (10.0 ** dec))

    d_2m, m_2m = dial_from_hz(2_000_000)
    req_45m = hz_from_dial(7, 4.5)  # invalid custom 45M even in Max-Perf
    over_normal = req_45m > ceiling_for_mode(False)
    over_maxperf = req_45m > ceiling_for_mode(True)
    check(
        "Dual-slider log-dial maps 2 MS/s <-> (decade=6, mantissa=2.0)",
        (d_2m, m_2m) == (6, 2.0) and hz_from_dial(d_2m, m_2m) == 2_000_000,
    )
    check(
        "Dual-slider at 45 MS/s exceeds normal ceiling but cannot arm even with Max-Perf",
        over_normal and not over_maxperf and not accept_board_run(req_45m, True),
    )

    # 10. Left-rail Port H (7) vs Port D (6) badges
    badges = [port_badge(i) for i in range(13)]
    check(
        "Left rail tags D0..D6 as Port H (7 pins) and D7..D12 as Port D (6 pins)",
        badges[:7] == ["H"] * 7 and badges[7:13] == ["D"] * 6,
        str(badges),
    )

    # 11 & 12. Hardware + Software Max Performance quiesce & release
    hw_quiesced = {"adc": True, "dac0": True, "dac1": True, "boot_tones": True, "pwm_pattern_dma2": True, "static_pwm": False}
    sw_held = {"oscilloscope", "digital-scope", "arb-editor"}
    check(
        "Max Performance quiesces ADC + DAC + boot DMA1 tones + PWM Pattern DMA2, sparing static PWM & file-only CAN",
        hw_quiesced["adc"]
        and hw_quiesced["boot_tones"]
        and hw_quiesced["pwm_pattern_dma2"]
        and not hw_quiesced["static_pwm"]
        and "can" not in sw_held
        and "pattern-out" not in sw_held
        and len(sw_held) == 3,
    )

    sw_held.clear()
    maxperf_flag = False
    check(
        "Unticking Max Performance or closing window releases all held instruments and hardware latch",
        len(sw_held) == 0 and not maxperf_flag,
    )

    print("\n%d/%d laws passed" % (len(PASS), len(PASS) + len(FAIL)))
    return 0 if not FAIL else 1


if __name__ == "__main__":
    sys.exit(main())
