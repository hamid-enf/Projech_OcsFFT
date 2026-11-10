#!/usr/bin/env python3
# =====================================================================
# R630 - the 0x25 slot record: one layout, read from BOTH ends.
#
# WHAT WENT WRONG. R628 wired the three decode opcodes into the board
# for the first time and the battery went 494/494. It was still broken
# for four of the ten engines, and the reason is worth keeping:
#
#   ENF_DecodeConfig (firmware) and HwDecodeConfig (host) both carry
#   base_lane, lanes, ws_lane, tms_lane, tdo_lane and reset_q16. The
#   12-byte wire record carried NONE of them. So enf_ctl.c inferred
#   them from the SPI lane bytes -- base_lane from the clock, the bus
#   width from the word width, word-select and TDO from chip-select,
#   TMS from MISO -- and the host never agreed to any of it.
#
# The host's own HwDecodeConfig.Refusal() REQUIRES the strobe to sit
# outside the data field it latches. base_lane = clk_lane therefore made
# the firmware's own "the strobe would latch itself" test true for EVERY
# parallel bus; I2S got ws_lane = 0xFF whenever CS was unused; JTAG got
# no TMS and no TDO; 1-Wire got a zero reset threshold and so could not
# tell a reset from a write-0.
#
# WHY NOBODY SAW IT. Every 0x25 test R628 wrote was SPI, and SPI is the
# one protocol the short record describes completely. A test set that
# covers the easy case of a shared format proves the format works for
# the easy case and nothing else.
#
# WHAT THIS MIRROR DOES. It does not re-assert the layout in a third
# place -- that would just be a third thing to drift. It READS both
# ends: the C host builder in EnfDevice.Decode.cs and the C parser in
# enf_ctl.c, recovers which record offset each field is written to and
# read from, and demands they agree field by field. It also demands
# every field of ENF_DecodeConfig that the engines actually read is
# carried by the record, which is the law R628 broke.
# =====================================================================
import io
import os
import re
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.dirname(os.path.dirname(HERE))

CTL = io.open(os.path.join(ROOT, "firmware", "enf", "enf_ctl.c"),
              encoding="utf-8-sig").read()
ENF_H = io.open(os.path.join(ROOT, "firmware", "enf", "enf.h"),
                encoding="utf-8-sig").read()
HOST = io.open(os.path.join(ROOT, "OcsFFT_Solution", "src", "OcsFFT.Transport",
                            "EnfDevice.Decode.cs"), encoding="utf-8-sig").read()
PROTO = io.open(os.path.join(ROOT, "OcsFFT_Solution", "src", "OcsFFT.Transport",
                             "EnfProtocol.cs"), encoding="utf-8-sig").read()
TESTS = io.open(os.path.join(ROOT, "firmware", "enf", "tests", "test_host.c"),
                encoding="utf-8-sig").read()

FAILURES = []
PASSES = []


def check(claim, ok, evidence=""):
    if ok:
        PASSES.append(claim)
        print("   [ok]   %s" % claim)
    else:
        FAILURES.append(claim)
        print("   [FAIL] %s" % claim)
    if evidence:
        print("          %s" % evidence)


print("=" * 70)
print("R630 - the 0x25 slot record read from both ends")
print("=" * 70)

# ---------------------------------------------------------------------
# 1. the two sizes, taken from the two sources
# ---------------------------------------------------------------------
print("\n-- 1. the record size is one number in two places --")
m = re.search(r"#define\s+ENF_DEC_CFG_RECORD\s+(\d+)u", ENF_H)
fw_size = int(m.group(1)) if m else -1
m = re.search(r"DecodeConfigRecordBytes\s*=\s*(\d+)\s*;", PROTO)
host_size = int(m.group(1)) if m else -1
check("L1 firmware and host agree on the record size",
      fw_size == host_size and fw_size > 0,
      "ENF_DEC_CFG_RECORD = %d, DecodeConfigRecordBytes = %d"
      % (fw_size, host_size))

m = re.search(r"#define\s+ENF_DEC_WIRE_VERSION\s+(\d+)u", ENF_H)
fw_ver = int(m.group(1)) if m else -1
m = re.search(r"DecodeWireVersion\s*=\s*(\d+)\s*;", PROTO)
host_ver = int(m.group(1)) if m else -1
check("L2 firmware and host agree on the wire version",
      fw_ver == host_ver and fw_ver >= 2,
      "ENF_DEC_WIRE_VERSION = %d, DecodeWireVersion = %d" % (fw_ver, host_ver))

# ---------------------------------------------------------------------
# 2. the HOST's layout, recovered from the order of its payload.Add calls
# ---------------------------------------------------------------------
print("\n-- 2. the host's layout, read from its builder --")
start = HOST.index("var payload = new List<byte>(")
end = HOST.index("EnfCtlResponse response", start)
builder = HOST[start:end]
adds = re.findall(r"payload\.Add\(([^;]+)\);", builder)
check("L3 the host writes exactly one record's worth of bytes",
      len(adds) == fw_size,
      "%d payload.Add calls for a %d-byte record" % (len(adds), fw_size))

# name each offset from what the host put there
def host_field(expr):
    e = " ".join(expr.split())
    table = [
        ("cfg.Slot", "slot"), ("cfg.Protocol", "proto"),
        ("cfg.ClockLane", "clk_lane"), ("cfg.DataLane", "data_lane"),
        ("cfg.MisoLane", "miso_lane"), ("cfg.CsLane", "cs_lane"),
        ("bits &", "bits"), ("opts", "opts"),
        ("cfg.BaseLane", "base_lane"), ("cfg.Lanes", "lanes"),
        ("cfg.WsLane", "ws_lane"), ("cfg.TmsLane", "tms_lane"),
        ("cfg.TdoLane", "tdo_lane"),
        # R660: offset 17 stopped being reserved and now carries the
        # idle timeout, log-scaled into one byte.
        ("cfg.IdleTimeoutSamples", "idle_shift"),
    ]
    for needle, name in table:
        if needle in e:
            return name
    if re.search(r"\bcell\b", e):
        return "cell_q16"
    if re.search(r"\breset\b", e):
        return "reset_q16"
    if e.strip() == "0":
        return "reserved"
    return "?" + e


host_layout = [host_field(a) for a in adds]
print("          host: " + ", ".join(
    "%d:%s" % (i, n) for i, n in enumerate(host_layout)))
check("L4 no host byte is unaccounted for",
      not any(n.startswith("?") for n in host_layout),
      "unrecognised: %r" % [n for n in host_layout if n.startswith("?")])

# ---------------------------------------------------------------------
# 3. the FIRMWARE's layout, recovered from its r[...] reads
# ---------------------------------------------------------------------
print("\n-- 3. the firmware's layout, read from its parser --")
start = CTL.index("case ENF_CMD_DECODE_CONFIG:")
end = CTL.index("case ENF_CMD_DECODE_READ:", start)
parser = CTL[start:end]

fw_layout = {}
for field, off in re.findall(r"cfg\.(\w+)\s*=\s*r\[(\d+)\]\s*;", parser):
    fw_layout.setdefault(int(off), field)
# the two little-endian u32s
for field in ("cell_q16", "reset_q16"):
    m = re.search(r"cfg\.%s\s*=\s*\(uint32_t\)r\[(\d+)\]" % field, parser)
    if m:
        base = int(m.group(1))
        for k in range(4):
            fw_layout.setdefault(base + k, field)
# R660: what used to be the reserved byte's refusal is now the idle
# timeout's range check, and it names the same offset.
m = re.search(r"if\s*\(r\[(\d+)\]\s*>\s*12u\)", parser)
if m:
    fw_layout.setdefault(int(m.group(1)), "idle_shift")
m = re.search(r"if\s*\(r\[(\d+)\]\s*!=\s*0u\)", parser)
if m:
    fw_layout.setdefault(int(m.group(1)), "reserved")
# the opts byte is read into a local, then unpacked
m = re.search(r"opts\s*=\s*r\[(\d+)\]\s*;", parser)
if m:
    fw_layout.setdefault(int(m.group(1)), "opts")

print("          board: " + ", ".join(
    "%d:%s" % (i, fw_layout.get(i, "-")) for i in range(fw_size)))

# ---------------------------------------------------------------------
# 4. THE LAW: the same offset means the same field at both ends
# ---------------------------------------------------------------------
print("\n-- 4. offset by offset, the two ends must mean the same thing --")
mismatch = []
for off in range(fw_size):
    h = host_layout[off] if off < len(host_layout) else "-"
    f = fw_layout.get(off, "-")
    if h != f:
        mismatch.append((off, h, f))
check("L5 every one of the %d offsets carries the same field at both ends"
      % fw_size,
      not mismatch,
      "mismatches (offset, host, board): %r" % (mismatch,))

# ---------------------------------------------------------------------
# 4b. an offset agreeing is not the same as the right VALUE arriving
# ---------------------------------------------------------------------
# L5 proves the two ends NAME the same field at each offset. It cannot
# see where the host got the value, so wiring a field to a constant --
# `long reset = 0;` instead of `cfg.ResetQ16` -- sails straight past it.
# That is precisely the shape of the R628 bug, a field that is present
# on the wire and meaningless in it, so the locals are pinned to their
# sources too.
print("\n-- 4b. and the host must SOURCE each value from the config --")
sourced = []
for local, src in (("cell", "cfg.ResolvedCellQ16"),
                   ("reset", "cfg.ResetQ16")):
    m = re.search(r"long\s+%s\s*=\s*([^;]+);" % local, builder)
    sourced.append((local, m.group(1).strip() if m else "<absent>", src))
check("L5b the two 16.16 words are read from the config, not from a constant",
      all(src in got for _, got, src in sourced),
      "; ".join("%s = %s" % (n, got) for n, got, _ in sourced))

bare = [a for a in adds if re.match(r"^\s*\d+\s*$", a)]
# R660 took the last reserved byte for the idle timeout, so the record
# now has NO literals at all: every one of the 22 offsets is sourced
# from the caller's configuration. That is a strictly stronger law than
# the one it replaces -- there is no longer any byte whose value the
# host decides on the caller's behalf.
check("L5c no byte of the record is a literal - every offset is sourced "
      "from the configuration",
      len(bare) == 0,
      "literal payload bytes: %r" % (bare,))

# ---------------------------------------------------------------------
# 5. nothing the engines read may be missing from the wire
# ---------------------------------------------------------------------
print("\n-- 5. no engine field may be left off the wire (the R628 bug) --")
start = ENF_H.index("typedef struct {", ENF_H.index("A decoder slot as the host configures it"))
struct = ENF_H[start:ENF_H.index("} ENF_DecodeConfig;", start)]
struct_fields = re.findall(r"^\s*uint(?:8|16|32)_t\s+(\w+)\s*;", struct, re.M)
# samples_per_bit is DERIVED from cell_q16 on the board, by R605's contract
derived = set(["samples_per_bit"])
# the opts byte expands into these on arrival
packed = set(["cpol", "cpha", "msb_first", "cs_active_high", "ieee",
              # R660: the I2S frame format rides bit 0x80 of opts -- the
              # last free bit, which is why the record stayed 22 bytes
              # and the wire version did not move.
              "i2s_philips",
              # R660: idle_q16 is the ENGINE's unit (16.16 samples); the
              # WIRE carries it as idle_shift in the byte at offset 17,
              # on a log scale. Carried, not inferred.
              "idle_q16",
              "active_low", "rising"])
carried = set(fw_layout.values())
missing = [f for f in struct_fields
           if f not in carried and f not in derived and f not in packed]
check("L6 every ENF_DecodeConfig field is carried, derived or packed - "
      "none is silently left at zero",
      not missing,
      "%d struct fields; uncarried: %r" % (len(struct_fields), missing))
check("L7 ... and the six fields R628 inferred are now genuinely on the wire",
      all(f in carried for f in ("base_lane", "lanes", "ws_lane",
                                 "tms_lane", "tdo_lane", "reset_q16")),
      "carried: %r" % (sorted(carried),))

# ---------------------------------------------------------------------
# 6. the overloading must never come back
# ---------------------------------------------------------------------
print("\n-- 6. the inference itself is forbidden --")
for bad, why in (
        (r"cfg\.base_lane\s*=\s*r\[2\]", "base_lane from the clock byte"),
        (r"cfg\.lanes\s*=\s*r\[6\]", "the bus width from the word width"),
        (r"cfg\.ws_lane\s*=\s*r\[5\]", "word-select from chip-select"),
        (r"cfg\.tms_lane\s*=\s*r\[4\]", "TMS from MISO"),
        (r"cfg\.tdo_lane\s*=\s*r\[5\]", "TDO from chip-select")):
    check("L8 the board no longer infers " + why,
          re.search(bad, parser) is None,
          "")

# ---------------------------------------------------------------------
# 7. a host and a board of different versions cannot half-parse
# ---------------------------------------------------------------------
print("\n-- 7. a version mismatch is refused, never guessed --")
m = re.search(r"#define\s+ENF_DEC_SLOTS\s+(\d+)u", ENF_H)
slots = int(m.group(1)) if m else 4
old = 12
collisions = [n for n in range(1, slots + 1) if (old * n) % fw_size == 0]
check("L9 no legal body of v1 records divides into v2 records",
      not collisions,
      "v1 bodies %r bytes, none divisible by %d"
      % ([old * n for n in range(1, slots + 1)], fw_size))
collisions = [n for n in range(1, slots + 1) if (fw_size * n) % old == 0]
check("L10 ... and the reverse holds too, so an old board refuses a new host",
      not collisions,
      "v2 bodies %r bytes, none divisible by %d"
      % ([fw_size * n for n in range(1, slots + 1)], old))

check("L11 the host refuses a board whose wire version is not its own",
      "caps.Version != EnfProtocol.DecodeWireVersion" in HOST
      and "laid out differently" in HOST,
      "")
check("L12 ... and names which end is behind rather than blaming the user",
      "board needs its firmware updated" in HOST
      and "host is older than the board" in HOST,
      "")
# R660 took offset 17, which was the reserved byte, for the idle
# timeout. The old law said the board must refuse a NON-ZERO reserved
# byte; the new one says it must refuse a timeout it cannot honour.
# These are the same law: a flash that does not implement the timeout
# refuses the record instead of decoding without one, because decoding
# without one is what fabricates a byte out of a stalled master's
# leftover bits.
check("L13 the board refuses an idle-timeout setting it cannot honour",
      "ENF_ST_PARAM" in parser and re.search(r"r\[17\]\s*>\s*12u", parser)
      is not None,
      "")
check("L13b and the timeout is carried in SAMPLES, not derived from the "
      "bit cell - the engines that need it most are the clocked ones, "
      "and a clocked slot may have no cell at all",
      re.search(r"cfg\.idle_q16\s*=\s*\(r\[17\]\s*==\s*0u\)", parser)
      is not None,
      "")

# ---------------------------------------------------------------------
# 8. the four engines that were unreachable now have tests
# ---------------------------------------------------------------------
print("\n-- 8. the protocols the all-SPI test set never reached --")
for proto in ("PARALLEL", "I2S", "JTAG", "1-Wire"):
    check("L14 the battery now configures %s over the wire" % proto,
          ("r630" in TESTS) and (proto in TESTS),
          "")
check("L15 and the parallel case uses a strobe OUTSIDE the data field, "
      "which is the only shape the host will ever build",
      "d_cfg[2]  = 6u;" in TESTS and "d_cfg[12] = 0u;" in TESTS
      and "d_cfg[13] = 4u;" in TESTS,
      "")

print()
print("=" * 70)
if FAILURES:
    print("mirror_r630_decode_record_contract: %d FAILED of %d"
          % (len(FAILURES), len(FAILURES) + len(PASSES)))
    for f in FAILURES:
        print("   - " + f)
    sys.exit(1)
print("mirror_r630_decode_record_contract: %d/%d laws hold"
      % (len(PASSES), len(PASSES)))
print("=" * 70)
