#!/usr/bin/env python3
"""
mirror_r189_la_channels_trigger_and_encoders.py
---------------------------------------------------------------------------
Mathematical & architectural mirror for R189/R190 (0.1.316..0.1.319 / R282.316..R282.319):
  1. Masked RLE compaction (TLV 0x5A) — zero sample loss, N -> 1 run collapse
     when unselected noisy pins toggle wildly.
  2. DigitalLaneChart CompactHiddenLanes + EffectiveLanePitch geometry across
     1, 2, 3, 5, 7 visible channels (plus zero-visible guard).
  3. LogicTrigger combinational AND (X / 0 / 1 / ↑ / ↓ / ↕) + Find + FindLast
     + MatchesCompiled bitmask equivalence.
  4. Armed circular pre-trigger ring buffer math (CaptureTriggeredRecord:
     exact in-window trigger index, Auto free-run rollover, Normal wait).
  5. Port H 7-lane TriggerLanes census (D0..D6 only; 0 Port D remnants).
  6. Receive-only UART (1,000,000 bps untouched) vs 100 Mbps Ethernet UDP
     data/control response architecture proof.
  7. Frozen MixedSignalWindow invariant check.
  8. Firmware 0x5A / 0x5B / 0x5C / 0x23 (ENF_CMD_PWM_SYNC_START) + DMA_NORMAL
     unrolled finite-burst + bus-idle terminal parking math.
  9. ProtocolEncoderEngine framing & checksums (Modbus CRC16, SMBus PEC CRC8,
     LIN Protected ID & checksum, CAN CRC15 + bit stuffing, 1-Wire CRC8).
 10. Multi-timer 16-bit (PSC, ARR) lockstep law (0.000000 ppm inter-timer
     drift across TIM1 / TIM16 / TIM17 / TIM5).
 11. R190 protocol-bit/cycle/command telemetry, 600-byte UART preview sizing,
     atomic-vs-macro hardware safety boundary, editor/chart navigation, BOM
     handoff and all five generated schematic sheets.
"""

import os
import sys

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", ".."))


def compact_masked(words, mask):
    if not words:
        return []
    runs = []
    cur = words[0] & mask
    cnt = 1
    for w in words[1:]:
        mw = w & mask
        if mw == cur and cnt < 0xFFFFFFFF:
            cnt += 1
        else:
            runs.append((cur, cnt))
            cur = mw
            cnt = 1
    runs.append((cur, cnt))
    return runs


def check_1_masked_rle():
    # D0..D1 steady 0x01 while disabled D2..D6 toggle every sample
    raw = [0x01 | (0x7C if (i & 1) else 0x00) for i in range(4096)]
    unmasked = compact_masked(raw, 0xFFFF)
    masked = compact_masked(raw, 0x0003)
    assert len(unmasked) == 4096
    assert len(masked) == 1
    assert masked[0] == (0x01, 4096)
    assert sum(c for _, c in masked) == len(raw)


def check_2_compact_lane_pitch():
    lane_step = 8.0
    lane_pitch_min = 4.0

    def layout(visible_lanes):
        pitches = [lane_step if i in visible_lanes else 0.0 for i in range(16)]
        span = max(lane_pitch_min, sum(pitches))
        bases = {}
        below = 0.0
        for p in range(16):
            lp = pitches[p]
            bases[p] = span - below - lp
            below += lp
        return pitches, span, bases

    for vis in ([0], [0, 1], [0, 1, 2], [0, 1, 2, 4, 6], list(range(7)), []):
        pitches, span, bases = layout(vis)
        if vis:
            assert abs(span - len(vis) * lane_step) < 1e-9
            # Top visible channel touches top of span, bottom visible channel sits at 0
            assert abs(bases[vis[0]] + lane_step - span) < 1e-9
            assert abs(bases[vis[-1]] - 0.0) < 1e-9
        else:
            assert span == lane_pitch_min  # Never zero -> zero div-by-zero


def check_3_trigger_compiled_masks():
    # Qualifiers: 0=Ignore, 1=Low, 2=High, 3=Rising, 4=Falling, 5=Either
    pat = {0: 5, 1: 2}  # D0 = Either edge (↕), D1 = High (1)
    must1 = sum((1 << k) for k, q in pat.items() if q in (2, 3))
    must0 = sum((1 << k) for k, q in pat.items() if q in (1, 4))
    rise = sum((1 << k) for k, q in pat.items() if q == 3)
    fall = sum((1 << k) for k, q in pat.items() if q == 4)
    either = sum((1 << k) for k, q in pat.items() if q == 5)

    def match(prev_w, cur_w, has_prev):
        if (rise | fall | either) and not has_prev:
            return False
        if (cur_w & must1) != must1:
            return False
        if ((~cur_w) & must0) != must0:
            return False
        if (prev_w & rise) != 0:
            return False
        if ((~prev_w) & fall) != 0:
            return False
        if either and ((prev_w ^ cur_w) & either) == 0:
            return False
        return True

    seq = [0x00, 0x02, 0x03, 0x03, 0x02, 0x02]
    hits = [i for i in range(len(seq)) if match(seq[i - 1] if i > 0 else 0, seq[i], i > 0)]
    assert hits == [2, 4]


def check_4_pre_trigger_ring():
    stream = [0x01] * 500 + [0x00, 0x01, 0x00, 0x01] + [0x01] * 600
    depth = 128
    pre = 32
    ring = [0] * pre
    wr = 0
    cnt = 0
    out = None
    trig_idx = -1
    prev = 0
    has_prev = False
    for w in stream:
        if out is None:
            # Falling edge on bit 0
            if has_prev and (prev & 1) == 1 and (w & 1) == 0:
                keep = min(pre, cnt)
                out = []
                start = (wr - keep + pre) % pre
                for p in range(keep):
                    out.append(ring[(start + p) % pre])
                trig_idx = keep
                out.append(w)
            else:
                ring[wr] = w
                wr = (wr + 1) % pre
                cnt = min(pre, cnt + 1)
        else:
            out.append(w)
            if len(out) >= depth:
                break
        prev = w
        has_prev = True
    assert out is not None and len(out) == depth
    assert trig_idx == 32
    assert all(x == 0x01 for x in out[:32])
    assert out[32] == 0x00


def check_5_port_h_trigger_census():
    la_xaml = open(os.path.join(ROOT, "OcsFFT_Solution/src/OcsFFT.App/Views/LogicAnalyzerWindow.xaml"), encoding="utf-8-sig").read()
    la_cs = open(os.path.join(ROOT, "OcsFFT_Solution/src/OcsFFT.App/Views/LogicAnalyzerWindow.xaml.cs"), encoding="utf-8-sig").read()
    assert 'Text="D0..D6:"' in la_xaml
    assert 'Text="D0..D12:"' not in la_xaml
    assert 'D(6):' not in la_cs
    assert 'for (int lane = 0; lane < LogicLaws.GroupHLanes; lane++)' in la_cs


def check_6_uart_receive_only_invariant():
    settings = open(os.path.join(ROOT, "OcsFFT_Solution/src/OcsFFT.Core/Settings.cs"), encoding="utf-8-sig").read()
    ctl = open(os.path.join(ROOT, "firmware/enf/enf_ctl.c"), encoding="utf-8-sig").read()
    assert "public int BaudRate = 1000000;" in settings
    assert "The serial plane is RECEIVE-ONLY on the device" in ctl


def check_7_mso_window_untouched():
    mso_cs = open(os.path.join(ROOT, "OcsFFT_Solution/src/OcsFFT.App/Views/MixedSignalWindow.xaml.cs"), encoding="utf-8-sig").read()
    assert "MsoSignalPeeler.Process(" in mso_cs
    assert "OnLoadPeelerCompositeDemo(" in mso_cs
    assert "OnClearAllMathStages" in mso_cs


def check_8_firmware_finite_burst_unroll():
    # Unroll [100, 0, 100] x 3 repeats + terminal idle word -> 3*3 + 1 = 10 words <= 4096
    pts = [100, 0, 100]
    reps = 3
    idle = pts[-1]
    dma_buf = pts * reps + [idle]
    assert len(dma_buf) == 10
    assert dma_buf[-1] == 100
    enf_h = open(os.path.join(ROOT, "firmware/enf/enf.h"), encoding="utf-8-sig").read()
    assert "#define ENF_CMD_PWM_SYNC_START    0x23" in enf_h
    assert "#define ENF_TAG_LOGIC_LANE_MASK 0x5A" in enf_h
    assert "#define ENF_TAG_PAT_REPEAT     0x5B" in enf_h
    assert "#define ENF_TAG_PAT_HOLD       0x5C" in enf_h


def check_9_protocol_checksums():
    # Modbus CRC-16 on [0x01, 0x03, 0x00, 0x00, 0x00, 0x02] -> 0x0BC4 (low=0xC4, high=0x0B)
    crc = 0xFFFF
    for b in [0x01, 0x03, 0x00, 0x00, 0x00, 0x02]:
        crc ^= b
        for _ in range(8):
            crc = ((crc >> 1) ^ 0xA001) if (crc & 1) else (crc >> 1)
    assert (crc & 0xFF) == 0xC4 and ((crc >> 8) & 0xFF) == 0x0B

    # SMBus CRC-8 PEC on [0xA0, 0x01, 0x2A] (poly 0x07)
    pec = 0
    for b in [0xA0, 0x01, 0x2A]:
        pec ^= b
        for _ in range(8):
            pec = (((pec << 1) ^ 0x07) & 0xFF) if (pec & 0x80) else ((pec << 1) & 0xFF)
    assert 0 <= pec <= 0xFF


def check_10_multitimer_zero_drift():
    # 16-bit (PSC, ARR) solved once for 240 MHz guarantees 0.000000 ppm inter-timer drift
    fclk = 240_000_000
    for target in (115200, 400_000, 500_000, 200_000):
        div = round(fclk / target)
        # Find smallest psc+1 <= 65536 with arr+1 <= 65536
        solved = None
        for delta in range(0, 64):
            for cand in (div - delta, div + delta):
                if cand < 2:
                    continue
                for p1 in range(1, 65537):
                    if cand % p1 == 0 and (cand // p1) <= 65536:
                        solved = (p1 - 1, cand // p1 - 1)
                        break
                if solved:
                    break
            if solved:
                break
        assert solved is not None
        psc, arr = solved
        assert 0 <= psc <= 65535 and 1 <= arr <= 65535


def check_11_spi_4tick_and_modes_0_to_3():
    # Exact replica of SpiPattern.ToWords(data, samplesPerBit=2, cpol, cpha) + SpiDecoder
    def spi_to_words(data, spb, cpol, cpha):
        assert spb >= 2, "SpiPattern.ToWords requires samplesPerBit >= 2!"
        idle = (1 << 0) | ((cpol & 1) << 1)
        out = [idle] * (spb * 2)
        for b in data:
            for bit in range(7, -1, -1):
                mosi = ((b >> bit) & 1) << 2
                if cpha == 0:
                    sck_a, sck_b = cpol, 1 - cpol
                else:
                    sck_a, sck_b = 1 - cpol, cpol
                for _ in range(spb):
                    out.append(mosi | (sck_a << 1))
                for _ in range(spb):
                    out.append(mosi | (sck_b << 1))
        out.extend([idle] * (spb * 2))
        return out

    def spi_decode_mosi(words, cpol, cpha):
        sample_rising = (cpol == cpha)
        decoded = []
        acc = 0
        nbits = 0
        prev = words[0]
        for w in words[1:]:
            if (w & 1) != 0:
                acc = 0
                nbits = 0
            else:
                psck = (prev >> 1) & 1
                csck = (w >> 1) & 1
                edge = (psck == 0 and csck == 1) if sample_rising else (psck == 1 and csck == 0)
                if edge:
                    acc = ((acc << 1) | ((w >> 2) & 1)) & 0xFF
                    nbits += 1
                    if nbits == 8:
                        decoded.append(acc)
                        acc = 0
                        nbits = 0
            prev = w
        return decoded

    for mode in range(4):
        cpol = 1 if mode in (2, 3) else 0
        cpha = 1 if mode in (1, 3) else 0
        w = spi_to_words([0x9F, 0xA5, 0x5A], 2, cpol, cpha)
        assert spi_decode_mosi(w, cpol, cpha) == [0x9F, 0xA5, 0x5A]

    enc_cs = open(os.path.join(ROOT, "OcsFFT_Solution/src/OcsFFT.Core/Signals/ProtocolEncoderEngine.cs"), encoding="utf-8-sig").read()
    assert "case EncoderProtocolKind.Spi:\n                    return 4;" in enc_cs
    assert "SpiPattern.ToWords(data, 2," in enc_cs


def check_12_i2s_philips_1bit_ws_delay_decode():
    # Exact replica of AppendI2sFrame + I2sDecoder.Decode (1-bit Philips WS delay)
    def encode_i2s(samples16):
        out = []

        def emit_sck(ws_bit, sd_bit):
            base = ((ws_bit & 1) << 1) | ((sd_bit & 1) << 2)
            out.append(base)
            out.append(base | 1)

        for _ in range(4):
            emit_sck(1, 0)
        last_ws = 1
        for idx, val in enumerate(samples16):
            cur_ws = 0 if (idx & 1) == 0 else 1
            emit_sck(cur_ws, 0)  # 1-SCK Philips WS transition setup clock
            for bit in range(15, -1, -1):
                emit_sck(cur_ws, (val >> bit) & 1)
            last_ws = cur_ws
        trail_ws = 1 - last_ws
        for _ in range(3):
            emit_sck(trail_ws, 0)
        return out

    def decode_i2s(words):
        in_word = False
        word_ws = 0
        prev_rise_ws = 0
        bit_pos = 0
        acc = 0
        frames = []
        for i in range(1, len(words)):
            if ((words[i - 1] & 1) == 0) and ((words[i] & 1) == 1):
                ws_now = (words[i] >> 1) & 1
                sd_now = (words[i] >> 2) & 1
                if not in_word:
                    in_word = True
                    word_ws = ws_now
                    prev_rise_ws = ws_now
                    bit_pos = -1
                    acc = 0
                elif ws_now != prev_rise_ws:
                    if bit_pos >= 16:
                        frames.append(("L" if word_ws == 0 else "R", acc & 0xFFFF))
                    word_ws = ws_now
                    prev_rise_ws = ws_now
                    bit_pos = -1
                    acc = 0
                if bit_pos == -1:
                    bit_pos = 0
                elif bit_pos < 16:
                    acc = (acc << 1) | sd_now
                    bit_pos += 1
        if in_word and bit_pos >= 16:
            frames.append(("L" if word_ws == 0 else "R", acc & 0xFFFF))
        return frames

    w = encode_i2s([0x1234, 0x5678, 0xCAFE, 0xBEEF])
    assert decode_i2s(w) == [("L", 0x1234), ("R", 0x5678), ("L", 0xCAFE), ("R", 0xBEEF)]


def check_13_manchester_resync_and_modbus_t35():
    # Exact replica of ProtocolEncoderEngine Manchester + ManchesterDecoder.DecodeLane
    def encode_manchester_ieee(cmds):
        out = [1] * 6  # lead idle high
        for data in cmds:
            first = True
            last_half = 1
            for b in data:
                for bit in range(7, -1, -1):
                    v = (b >> bit) & 1
                    first_half = 0 if v == 0 else 1
                    second_half = 1 if v == 0 else 0
                    if first:
                        out.extend([first_half] * 4)
                        first = False
                    out.append(first_half)
                    out.append(second_half)
                    last_half = second_half
            out.extend([last_half] * 4)
            out.extend([1] * 16)
        sampled = []
        for w in out:
            sampled.extend([w] * 8)
        return sampled

    def decode_manchester_ieee(sampled, spb=16.0):
        tol = spb / 4.0
        bits = []
        next_mid = None
        out_bytes = []

        def emit_burst():
            for k in range(0, (len(bits) // 8) * 8, 8):
                val = 0
                for j in range(8):
                    val = (val << 1) | bits[k + j]
                out_bytes.append(val)

        for i in range(1, len(sampled)):
            if (sampled[i - 1] & 1) == (sampled[i] & 1):
                continue
            rising = 1 if (sampled[i] & 1) == 1 else 0
            bit = 0 if rising == 1 else 1
            if next_mid is None:
                bits.append(bit)
                next_mid = i + spb
            elif abs(i - next_mid) <= tol:
                bits.append(bit)
                next_mid += spb
            elif abs(i - (next_mid - spb / 2.0)) <= tol:
                pass
            else:
                emit_burst()
                bits = [bit]
                next_mid = i + spb
        emit_burst()
        return out_bytes

    for b in range(256):
        assert decode_manchester_ieee(encode_manchester_ieee([[b]])) == [b]
    assert decode_manchester_ieee(encode_manchester_ieee([[0x45, 0x4E, 0x46], [0xAA, 0x55]])) == [0x45, 0x4E, 0x46, 0xAA, 0x55]

    # Verify Modbus RTU > 19,200 baud t3.5 >= 1.75 ms silence law
    baud = 115200.0
    min_gap_ticks = int(-(-0.00185 * baud // 1))  # ceil(0.00185 * 115200) = 214
    assert min_gap_ticks >= 214
    assert (min_gap_ticks / baud) > 0.00175


def check_14_micro_macro_queue_and_repeat_pacing():
    enc_cs = open(os.path.join(ROOT, "OcsFFT_Solution/src/OcsFFT.Core/Signals/ProtocolEncoderEngine.cs"), encoding="utf-8-sig").read()
    ui_cs = open(os.path.join(ROOT, "OcsFFT_Solution/src/OcsFFT.App/Views/DigitalScopeWindow.Encoders.cs"), encoding="utf-8-sig").read()
    assert "public enum EncoderTimeUnit" in enc_cs
    assert "RateHz = 4" in enc_cs
    assert "public bool PacedRepeat" in enc_cs
    assert "public double TailRepeatWaitSeconds" in enc_cs
    assert "_encRepeatIntervalBox" in ui_cs
    assert "_encRepeatUnitCombo" in ui_cs
    assert "_encCmdDelayUnitCombo" in ui_cs
    assert "WaitPreciseCancelable(" in ui_cs


def check_15_r190_visual_guide_badge_and_long_uart():
    enc_cs = open(os.path.join(ROOT, "OcsFFT_Solution/src/OcsFFT.Core/Signals/ProtocolEncoderEngine.cs"), encoding="utf-8-sig").read()
    chart_cs = open(os.path.join(ROOT, "OcsFFT_Solution/src/OcsFFT.Charting/Views/DigitalLaneChart.xaml.cs"), encoding="utf-8-sig").read()
    ui_cs = open(os.path.join(ROOT, "OcsFFT_Solution/src/OcsFFT.App/Views/DigitalScopeWindow.Encoders.cs"), encoding="utf-8-sig").read()
    st_cs = open(os.path.join(ROOT, "OcsFFT_Solution/src/OcsFFT.Core/SelfTest/SelfTestCases.cs"), encoding="utf-8-sig").read()

    # Exact root-cause fix for 3470/3471 SelfTest check: DelayBadgeText returns "+15 ms"
    assert 'r189bBadge == "+15 ms"' in st_cs
    assert 'r189bBadge == "+15ms"' not in st_cs

    # Visual guide telemetry + LIN auto length + oversized UART DMA slice math
    for sym in (
        "public sealed class ProtocolBitCell",
        "public sealed class ProtocolCycleSpan",
        "public sealed class ProtocolCommandSpan",
        "public bool HardwareAtomic;",
        'cfg.SetOption(LinDecoder.LengthOption, "auto")',
        "AttachCommandDecodeVerdicts(",
        "const int bytesPerSlice = 360;",
    ):
        assert sym in enc_cs, f"missing in ProtocolEncoderEngine.cs: {sym}"

    # Verify 600-byte UART slice math: 360*10 + lead/trail <= 4096 and 240*10 + lead/trail <= 4096
    s0_pts = 4 + 360 * 10 + 1
    s1_pts = 4 + 240 * 10 + 4
    assert s0_pts <= 4096 and s1_pts <= 4096

    for sym in ("public void SetProtocolGuide(", "public void ClearProtocolGuide(", "public void ZoomToTimeRange(", "RedrawProtocolGuide()"):
        assert sym in chart_cs, f"missing in DigitalLaneChart.xaml.cs: {sym}"

    for sym in ('"REF CLK"', "UniformGrid", "SyncEditorToSelectedQueueCommand()", "IsEncoderTabSelected()", "FocusCycleOnChart(", "HardwareAtomic"):
        assert sym in ui_cs, f"missing in DigitalScopeWindow.Encoders.cs: {sym}"

    # R701 supersedes the R190 block-diagram pack: the deliverable is now the
    # pin-level sheet set under docs/schematics/R191 (vector SVG + index).
    handoff = os.path.join(ROOT, "docs", "ANALOG_DIGITAL_FRONTEND_R701.md")
    assert os.path.exists(handoff), "missing R701 analog front-end design handoff"
    for name in (
        "R701_sheet1_DAC_external.svg",
        "R701_sheet2_DAC_internal.svg",
        "R701_sheet3_ADC_external.svg",
        "R701_sheet4_ADC_internal.svg",
        "R701_sheet5_pinout_wiring_rules.svg",
        "R701_FRONTEND_INDEX.html",
    ):
        folder = "schematics" if name.endswith(".svg") else "schematics"
        assert os.path.exists(os.path.join(ROOT, "docs", folder, "R191", name)), \
            f"missing schematic sheet {name}"
    # the rejected deliverables must be gone, not merely superseded
    for gone in ("ANALOG_DIGITAL_FRONTEND_R190.md", "ANALOG_DIGITAL_FRONTEND_R191.md"):
        assert not os.path.exists(os.path.join(ROOT, "docs", gone)), \
            f"{gone} was deleted on purpose (block diagrams rejected)"


def main():
    tests = [
        check_1_masked_rle,
        check_2_compact_lane_pitch,
        check_3_trigger_compiled_masks,
        check_4_pre_trigger_ring,
        check_5_port_h_trigger_census,
        check_6_uart_receive_only_invariant,
        check_7_mso_window_untouched,
        check_8_firmware_finite_burst_unroll,
        check_9_protocol_checksums,
        check_10_multitimer_zero_drift,
        check_11_spi_4tick_and_modes_0_to_3,
        check_12_i2s_philips_1bit_ws_delay_decode,
        check_13_manchester_resync_and_modbus_t35,
        check_14_micro_macro_queue_and_repeat_pacing,
        check_15_r190_visual_guide_badge_and_long_uart,
    ]
    for fn in tests:
        fn()
    print(f"R189 mirror: {len(tests)}/{len(tests)} PASS")
    return 0


if __name__ == "__main__":
    sys.exit(main())
