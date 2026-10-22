#!/usr/bin/env python3
# =====================================================================
# mirror_r163_record_budget.py — R163: the record lives where it fits
# ---------------------------------------------------------------------------
# His board link, verbatim:
#   `projeh_ocs_fft.elf' section `.bss' will not fit in region `RAM_D1'
#   region `RAM_D1' overflowed by 129376 bytes
# Cause: R160/R161 put TWO 128 KB records in .bss (262,144 B). RAM_D1 has no
# second 128 KB to spare.
#
# The law this mirror pins:
#   pool          = 98,304 B (96 KB) in .bss, ONE array, two views
#   one group     = 49,152 samples (the whole pool)
#   both groups   = 24,576 samples per port (half the pool each)
#   the budget is REPORTED (port capacity hook -> SET_LOGIC echo, tag 0x57)
#   and the HOST clamps with that number — it never guesses one.
# =====================================================================
import struct
import sys

POOL_BYTES = 98304
ONE_GROUP = 49152
TWO_GROUP = 24576
TAG_DEPTH_MAX = 0x57
TAG_GROUP = 0x56
GROUP_H = 0x01
GROUP_D = 0x02
GROUP_BOTH = 0x03
PORTABLE_CEILING = 262144

# what his linker reported, and what the old build put in .bss
OLD_BSS = 2 * 65536 * 2          # two 128 KB records
OVERFLOW = 129376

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


def capacity(groups):
    if groups not in (GROUP_H, GROUP_D, GROUP_BOTH):
        return 0
    return TWO_GROUP if groups == GROUP_BOTH else ONE_GROUP


def echo_tlvs(cfg):
    """The six TLVs the firmware's SET_LOGIC echo carries, in order."""
    out = b""
    out += bytes([0x50, 4]) + struct.pack("<I", cfg["rate"])
    out += bytes([0x51, 4]) + struct.pack("<I", cfg["depth"])
    out += bytes([0x52, 4]) + struct.pack("<HH", cfg["mask"], cfg["value"])
    out += bytes([0x53, 2]) + struct.pack("<H", cfg["pre"])
    out += bytes([TAG_GROUP, 1, cfg["groups"]])
    out += bytes([TAG_DEPTH_MAX, 4]) + struct.pack("<I", capacity(cfg["groups"]))
    return out


def accepts(depth, groups):
    """The SET_LOGIC law: the portable window AND the port's own budget."""
    return 16 <= depth <= PORTABLE_CEILING and depth <= capacity(groups)


def main():
    print("R163 record-budget mirror")

    # 1) the pool and its two readings
    check("the pool is 96 KB", POOL_BYTES, 96 * 1024)
    check("one group reads the whole pool",
          ONE_GROUP * 2, POOL_BYTES)
    check("two groups split it evenly",
          2 * (TWO_GROUP * 2), POOL_BYTES)
    check("capacity(one group)", capacity(GROUP_H), ONE_GROUP)
    check("capacity(both)", capacity(GROUP_BOTH), TWO_GROUP)
    check("a mask with no port behind it has no record", capacity(0x04), 0)

    # 2) his linker arithmetic, checked instead of remembered
    check("the old .bss cost 256 KB", OLD_BSS, 262144)
    freed = OLD_BSS - POOL_BYTES
    check("the new pool frees 160 KB", freed, 163840)
    check("that clears his 129,376-byte overflow", freed > OVERFLOW, True)
    check("with real headroom left (>= 32 KB)", freed - OVERFLOW >= 32 * 1024, True)

    # 3) the SET law now refuses the impossible AT ONCE
    check("98,304 at two groups is refused by the port's budget",
          accepts(98304, GROUP_BOTH), False)
    check("24,576 at two groups is exactly the line",
          accepts(24576, GROUP_BOTH), True)
    check("24,577 is one sample too far",
          accepts(24577, GROUP_BOTH), False)
    check("49,152 at one group fits",
          accepts(49152, GROUP_H), True)
    check("49,152 at two groups does NOT fit",
          accepts(49152, GROUP_BOTH), False)
    check("the portable ceiling still applies above",
          accepts(262145, GROUP_H), False)

    # 4) the echo carries the budget, last, as a u32
    cfg = dict(rate=1000000, depth=24576, mask=0x03, value=0x01, pre=64,
               groups=GROUP_BOTH)
    echo = echo_tlvs(cfg)
    check("six TLVs", len(echo), 6 + 6 + 6 + 4 + 3 + 6)
    check("order ends with 0x56 then 0x57", [echo[0], echo[6], echo[12], echo[18],
                                             echo[22], echo[25]], [0x50, 0x51, 0x52, 0x53, 0x56, 0x57])
    check("the group is one byte", echo[23], 1)
    check("the budget is four bytes", echo[26], 4)
    check("the budget value is the port's", struct.unpack("<I", echo[27:31])[0], TWO_GROUP)
    check("echo + its CRC fits the 96-byte echo buffer", 2 + len(echo) <= 96, True)

    # 5) the host clamps with the ECHO, and says so
    def plan(requested, groups):
        cap = capacity(groups)
        depth = min(requested, cap) if cap else requested
        return dict(depth=depth, clamped=cap > 0 and requested > cap, cap=cap)

    p1 = plan(5_000_000, GROUP_BOTH)
    check("a 5M ask becomes the port's 24,576", p1["depth"], TWO_GROUP)
    check("and it is reported as CLAMPED", p1["clamped"], True)
    p2 = plan(16384, GROUP_BOTH)
    check("an ask inside the budget is untouched", p2["depth"], 16384)
    check("and is not called a clamp", p2["clamped"], False)
    p3 = plan(49152, GROUP_H)
    check("one group may use the whole pool", p3["depth"], ONE_GROUP)

    # 6) what the host must NEVER print as a capture length
    check("no capture can exceed its budget", plan(999999, GROUP_BOTH)["depth"], TWO_GROUP)
    check("the planning constants match the firmware", (ONE_GROUP, TWO_GROUP), (49152, 24576))

    print("\n%d passed, %d failed" % (_pass, _fail))
    return 0 if _fail == 0 else 1


if __name__ == "__main__":
    sys.exit(main())
