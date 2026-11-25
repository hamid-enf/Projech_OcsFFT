#!/usr/bin/env python3
"""Measure the ARM build: flash/RAM by section, and the cost of `double`.

Input is the directory produced by libs/FFT_lib/tools/arm_build.mjs
(.o objects, .s assembly, .su stack-usage files).

    python libs/FFT_lib/tools/arm_measure.py build/arm

Stack *paths* are not computed here -- that is the law gate's job:

    python tools/ffta_stack_budget.py --arm-dir build/arm

The ELF section reader is written out rather than shelling to `size`,
because there is no native arm-none-eabi `size` in this environment and
the relevant part of an ELF32 section header table is twenty lines of
struct unpacking.
"""
import collections
import os
import re
import struct
import sys

# SHF_* bits we care about
SHF_WRITE = 0x1
SHF_ALLOC = 0x2
SHT_NOBITS = 8

# Every __aeabi_ helper below is a software double-precision operation.
# A Cortex-M4F has a SINGLE precision FPU, so each of these is a function
# call where `float` would have been one instruction.
DOUBLE_HELPER = re.compile(
    r"^__aeabi_("
    r"dadd|dsub|dmul|ddiv|dneg|dcmp\w+|"
    r"d2f|d2iz|d2uiz|d2lz|d2ulz|"
    r"f2d|i2d|ui2d|l2d|ul2d"
    r")$")
# MULTILINE matters: without it `^` only anchors at the start of the
# whole file and the census silently reports zero.
BL = re.compile(r"^\s*bl(?:\.w|\.n)?\s+([A-Za-z_][\w.]*)", re.MULTILINE)


def elf32_sections(path):
    with open(path, "rb") as fh:
        blob = fh.read()
    if blob[:4] != b"\x7fELF" or blob[4] != 1:
        raise ValueError("not an ELF32 object: " + path)
    (e_shoff,) = struct.unpack_from("<I", blob, 0x20)
    e_shentsize, e_shnum, e_shstrndx = struct.unpack_from("<HHH", blob, 0x2E)

    def header(i):
        off = e_shoff + i * e_shentsize
        return struct.unpack_from("<IIIIII", blob, off)   # name,type,flags,addr,offset,size

    stroff = header(e_shstrndx)[4]
    out = []
    for i in range(e_shnum):
        name, typ, flags, _addr, _off, size = header(i)
        end = blob.index(b"\0", stroff + name)
        out.append((blob[stroff + name:end].decode(), typ, flags, size))
    return out


def main(objdir):
    if not os.path.isdir(objdir):
        print("no such directory: " + objdir)
        return 2
    objs = sorted(f for f in os.listdir(objdir) if f.endswith(".o"))
    if not objs:
        print("no .o files in %s -- run arm_build.mjs first" % objdir)
        return 2

    per_unit = {}
    total = collections.Counter()
    for fn in objs:
        text = data = bss = 0
        for name, typ, flags, size in elf32_sections(os.path.join(objdir, fn)):
            if not flags & SHF_ALLOC:
                continue
            if typ == SHT_NOBITS:
                bss += size
            elif flags & SHF_WRITE:
                data += size
            else:
                text += size            # code and rodata both sit in flash
        per_unit[fn[:-2]] = (text, data, bss)
        total["text"] += text
        total["data"] += data
        total["bss"] += bss

    print("=" * 70)
    print("FFTA on Cortex-M4F  (-Os, -mfpu=fpv4-sp-d16, -mfloat-abi=hard)")
    print("=" * 70)
    print("\nFlash by module, heaviest first:\n")
    ranked = sorted(per_unit.items(), key=lambda kv: -kv[1][0])
    for name, (text, _d, _b) in ranked[:14]:
        print("  %-28s %7d" % (name, text))
    print("  %-28s %7d" % ("... %d more units" % max(0, len(ranked) - 14),
                           sum(t for _n, (t, _d, _b) in ranked[14:])))
    print("\n  text %d B   data %d B   bss %d B   across %d units"
          % (total["text"], total["data"], total["bss"], len(objs)))
    if total["bss"] == 0:
        print("  .bss is zero on the target too, not just on the host.")

    # ---- frames ------------------------------------------------------
    frames = []
    dynamic = []
    for fn in sorted(os.listdir(objdir)):
        if not fn.endswith(".su"):
            continue
        for line in open(os.path.join(objdir, fn), encoding="utf-8"):
            parts = line.rstrip("\n").split("\t")
            if len(parts) < 3:
                continue
            try:
                size = int(parts[1])
            except ValueError:
                continue
            name = parts[0].split(":")[-1]
            frames.append((size, name, fn[:-3]))
            if "dynamic" in parts[2]:
                dynamic.append((name, parts[2]))
    frames.sort(reverse=True)
    print("\nDeepest single frames (call PATHS: tools/ffta_stack_budget.py "
          "--arm-dir):\n")
    for size, name, unit in frames[:8]:
        print("  %6d B  %s   [%s]" % (size, name, unit))
    print("  dynamic frames: %d%s"
          % (len(dynamic),
             "" if not dynamic else " -- " + ", ".join(n for n, _k in dynamic)))

    # ---- the cost of double -------------------------------------------
    helpers = collections.Counter()
    per_unit_dbl = collections.Counter()
    for fn in sorted(os.listdir(objdir)):
        if not fn.endswith(".s"):
            continue
        text = open(os.path.join(objdir, fn), encoding="utf-8").read()
        for match in BL.finditer(text):
            sym = match.group(1)
            if DOUBLE_HELPER.match(sym):
                helpers[sym] += 1
                per_unit_dbl[fn[:-2]] += 1

    print("\nSoftware double-precision calls (the FPU is single precision,")
    print("so each of these is a libgcc call where float would be inline):\n")
    print("  total call sites: %d" % sum(helpers.values()))
    for sym, count in helpers.most_common(8):
        print("    %-24s %5d" % (sym, count))
    print("\n  heaviest units:")
    for name, count in per_unit_dbl.most_common(8):
        print("    %-24s %5d" % (name, count))
    print("\n  This is the measurement behind UNFINISHED.md U-1's warning "
          "about\n  `double` intermediates. It is a cost, not a defect: the "
          "library uses\n  double deliberately where single precision would "
          "lose accuracy.")
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1] if len(sys.argv) > 1 else "build/arm"))
