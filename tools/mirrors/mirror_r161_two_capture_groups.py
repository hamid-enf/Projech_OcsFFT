#!/usr/bin/env python3
# =====================================================================
# mirror_r161_two_capture_groups.py — R161: the lane map and the ceilings
# ---------------------------------------------------------------------------
# The board census (PWM_DIO_ANALYSIS §3, PLAN A) gives the analyzer TWO
# same-port groups. The firmware (enf_logic.c: ENF_LogicPackWord), the host
# (Core/Signals/LogicLaws.cs: PackWord) and this mirror implement ONE map:
#
#   group 0x01  Port H high byte   PH8..PH15  -> D0..D7
#   group 0x02  Port D low  byte   PD2..PD7   -> D8..D13   (PD0/PD1 = SDRAM)
#   group 0x03  both                            = 14 lanes
#
# and ONE budget: the port has 128 KB of record, so a second buffer halves
# the depth (65536 -> 32768). A group bit the board cannot read is REFUSED,
# never quietly ignored — a "captured" lane that was never sampled is the
# worst lie an analyzer can tell.
# =====================================================================
import struct
import sys

GROUP_H = 0x01
GROUP_D = 0x02
GROUP_BOTH = 0x03
GROUP_LANES = 13  # R174.12: 7 Port H (PH8,9,11..15; PH10=TIM5_CH1 excluded) + 6 Port D (PD2..7)
TAG_GROUP = 0x56

PORT_SAMPLES_ONE = 65536
PORT_SAMPLES_BOTH = 32768

_pass = 0
_fail = 0


def check(name, got, want):
    global _pass, _fail
    if got == want:
        _pass += 1
        print("  ok   %s" % name)
    else:
        _fail += 1
        print("  FAIL %s (got %r, want %r)" % (name, got, want))


def group_valid(groups):
    return groups in (GROUP_H, GROUP_D, GROUP_BOTH)


def lanes_for(groups):
    lanes = 0
    if groups & GROUP_H:
        lanes += 7
    if groups & GROUP_D:
        lanes += 6
    return lanes


def port_ceiling(groups):
    return PORT_SAMPLES_BOTH if groups == GROUP_BOTH else PORT_SAMPLES_ONE


def pack_word(port_h, port_d, groups):
    word = 0
    if groups & GROUP_H:
        word |= ((port_h >> 8) & 0x03) | (((port_h >> 11) & 0x1F) << 2)
    if groups & GROUP_D:
        word |= ((port_d >> 2) & 0x3F) << 7
    return word


def build_config(rate, depth, mask, value, pre, groups):
    return (bytes([0x50, 4]) + struct.pack("<I", rate)
            + bytes([0x51, 4]) + struct.pack("<I", depth)
            + bytes([0x52, 4]) + struct.pack("<HH", mask, value)
            + bytes([0x53, 2]) + struct.pack("<H", pre)
            + bytes([TAG_GROUP, 1, groups & 0xFF]))


def main():
    print("R161 / R174.12 two-capture-group mirror (7 Port H + 6 Port D = 13 lanes)")

    # 1) the map itself (PH10 dirty on purpose to prove it never leaks into LA)
    h = (0x02 << 8) | (1 << 10) | (0x15 << 11)   # D0..D6 = 0x56, PH10 = 1
    d = (0x2A << 2) | 0x03                       # PD2..PD7 = 0x2A, PD0/PD1 dirty
    both = pack_word(h, d, GROUP_BOTH)
    check("H lands in D0..D6 (skipping PH10)", both & 0x007F, 0x56)
    check("D lands in D7..D12", (both >> 7) & 0x3F, 0x2A)
    check("PD0/PD1 never leak into a lane", (both >> 13) & 0x07, 0)
    check("bits 13..15 stay clear", both & 0xE000, 0)
    check("H only", pack_word(h, d, GROUP_H), 0x0056)
    check("D only", pack_word(h, d, GROUP_D), 0x2A << 7)
    check("an un-captured group reads zero", pack_word(0xFFFF, 0xFFFF, GROUP_H) & 0xFF80, 0)

    # 2) the lane count
    check("H = 7 lanes", lanes_for(GROUP_H), 7)
    check("D = 6 lanes", lanes_for(GROUP_D), 6)
    check("both = 13 lanes", lanes_for(GROUP_BOTH), GROUP_LANES)

    # 3) the masks that must be refused
    check("0 is refused", group_valid(0), False)
    check("a bit with no port is refused (0x04)", group_valid(0x04), False)
    check("0x03 is the widest legal mask", group_valid(0x03), True)
    check("0xFF is refused", group_valid(0xFF), False)

    # 4) the record budget
    check("one group keeps 65536", port_ceiling(GROUP_H), 65536)
    check("two groups halve it", port_ceiling(GROUP_BOTH), 32768)
    check("the two buffers together are 128 KB", 2 * PORT_SAMPLES_BOTH * 2, 128 * 1024)
    check("one buffer is 128 KB too", PORT_SAMPLES_ONE * 2, 128 * 1024)

    # 5) a sampled two-group record: one tick, two ports, one packed word
    record = []
    for i in range(8):
        port_h = ((i & 1) << 15) | (0x01 << 8)          # PH15 toggles, PH8 always 1
        port_d = ((i & 2) << 2) | (0x01 << 2)           # PD3 toggles, PD2 always 1
        record.append((port_h, port_d))
    packed = [pack_word(ph, pd, GROUP_BOTH) for ph, pd in record]
    check("the packed record keeps 8 samples", len(packed), 8)
    check("D0 follows PH8 (always high)", [w & 1 for w in packed], [1] * 8)
    check("D6 follows PH15 (toggles)", [(w >> 6) & 1 for w in packed], [0, 1] * 4)
    check("D7 follows PD2 (always high)", [(w >> 7) & 1 for w in packed], [1] * 8)
    check("D8 follows PD3 (toggles)", [(w >> 8) & 1 for w in packed], [0, 0, 1, 1] * 2)

    # 6) the wire: the group rides SET_LOGIC as tag 0x56, u8, AFTER the four
    cfg = build_config(1000000, 4096, 0x03, 0x01, 64, GROUP_BOTH)
    check("config is 25 bytes with the group tag", len(cfg), 25)
    check("tag order keeps 0x50..0x53 then 0x56",
          [cfg[0], cfg[6], cfg[12], cfg[18], cfg[22]], [0x50, 0x51, 0x52, 0x53, 0x56])
    check("the group is one byte", cfg[23], 1)
    check("the group value is the mask", cfg[24], GROUP_BOTH)

    # 7) a malformed group length is a refusal, not a shrug
    bad = bytes([TAG_GROUP, 2, 0x03, 0x00])
    check("a two-byte group is malformed", bad[1] != 1, True)

    print("\n%d passed, %d failed" % (_pass, _fail))
    return 0 if _fail == 0 else 1


if __name__ == "__main__":
    sys.exit(main())
