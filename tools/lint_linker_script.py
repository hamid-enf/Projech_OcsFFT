#!/usr/bin/env python3
"""lint_linker_script.py - check a real CubeIDE .ld against what this
firmware actually emits.

The firmware places things by section NAME. The linker script collects
things by section GLOB. Nobody checks that the two agree, and when they
disagree NOTHING FAILS: the orphan section is quietly placed next to
.bss in whatever region came last, and the fast memory you thought you
were using stays empty. The CubeIDE memory view then reports 0 % and
gives you no clue why.

This tool reads the attributes out of firmware/enf/enf.h, reads the
globs out of the .ld you point it at, and tells you whether a variable
or function would really land where you meant it to.

    python3 tools/lint_linker_script.py firmware/enf/reference/LinkerScript_H743_owner.ld

Exit code 0 = no ERRORs (warnings and notes may still be printed).
"""
import os
import re
import sys

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
ERRORS = []
WARNS = []
NOTES = []


def err(m):
    ERRORS.append(m)


def warn(m):
    WARNS.append(m)


def note(m):
    NOTES.append(m)


def strip_comments(t):
    return re.sub(r"/\*.*?\*/", " ", t, flags=re.S)


def emitted_sections(hdr):
    """Section names the firmware's placement macros actually emit."""
    out = {}
    for macro, pat in (
        ("ENF_SECTION_DTCM", r'define\s+ENF_SECTION_DTCM\s+__attribute__\(\(section\("([^"]+)"\)'),
        ("ENF_DECODE_HOT", r'define\s+ENF_DECODE_HOT\s+__attribute__\(\(section\("([^"]+)"\)'),
        ("ENF_SECTION_SDRAM", r'define\s+ENF_SECTION_SDRAM\s+__attribute__\(\(section\("([^"]+)"\)'),
        ("ENF_SECTION_RAM_D3", r'define\s+ENF_SECTION_RAM_D3\s+__attribute__\(\(section\("([^"]+)"\)'),
        ("ENF_SECTION_RAM_D2_LA", r'define\s+ENF_SECTION_RAM_D2_LA\s+__attribute__\(\(section\("([^"]+)"\)'),
        ("ENF_SECTION_RAM_D1", r'define\s+ENF_SECTION_RAM_D1\s+__attribute__\(\(section\("([^"]+)"\)'),
    ):
        m = re.search(pat, hdr)
        if m:
            out[macro] = m.group(1)
    return out


def secs_preview(ld):
    """Output-section names, cheaply, before the full parse below."""
    return [(m.group(1),) for m in
            re.finditer(r"(?m)^[ \t]*(\.[\w.]+)[ \t]*(?:\([^)]*\))?[ \t]*:", ld)]


def glob_matches(glob, name):
    """GNU ld input-section globbing: * and ? only."""
    rx = "^" + re.escape(glob).replace(r"\*", ".*").replace(r"\?", ".") + "$"
    return re.match(rx, name) is not None


def main():
    if len(sys.argv) != 2:
        print(__doc__)
        return 2
    ld_path = sys.argv[1]
    raw = open(ld_path, encoding="utf-8", errors="replace").read()
    ld = strip_comments(raw)
    hdr = open(os.path.join(ROOT, "firmware/enf/enf.h"), encoding="utf-8").read()

    print("== lint_linker_script ==")
    print("script : %s" % ld_path)

    # ---- MEMORY regions -------------------------------------------------
    mem = {}
    mblock = re.search(r"MEMORY\s*\{(.*?)\n\}", ld, re.S)
    if not mblock:
        err("no MEMORY { } block found - is this a linker script?")
        return report()
    for name, origin, length in re.findall(
        r"(\w+)\s*\([^)]*\)\s*:\s*ORIGIN\s*=\s*(0x[0-9A-Fa-f]+|\d+)\s*,"
        r"\s*LENGTH\s*=\s*(\d+[KM]?)", mblock.group(1)):
        n = int(length[:-1]) * (1024 if length.endswith("K") else 1048576) \
            if length[-1] in "KM" else int(length)
        mem[name] = (int(origin, 16) if origin.startswith("0x") else int(origin), n)
    print("regions: %s" % ", ".join(sorted(mem)))

    for want, addr in (("DTCMRAM", 0x20000000), ("ITCMRAM", 0x00000000),
                       ("RAM_D1", 0x24000000)):
        if want not in mem:
            err("MEMORY has no %s region - the H7 template declares it; "
                "without it nothing can be placed there" % want)
        elif mem[want][0] != addr:
            err("%s ORIGIN is 0x%08X, expected 0x%08X" % (want, mem[want][0], addr))

    # ---- R670 (A-FW-08): the region this tool used to skip -------------
    #
    # The loop above checked three of the four regions this firmware
    # places into. The fourth is SDRAM, and SDRAM is the ONLY one with a
    # known-wrong origin: docs/HW_TEMPLATE_REVIEW.md section 6 and the
    # header of enf_sdram.ld have both recorded, for many rounds, that
    # the template says 0xC0100000 while FMC bank 1 begins at
    # 0xC0000000. Two documents describing an error, a linter that runs
    # on exactly this file, and the linter looked at every region except
    # that one.
    #
    # The numbers are not repeated here. enf.h already names the bank
    # (ENF_SDRAM_BASE / ENF_SDRAM_BYTES) and the port's ENF_IN_SDRAM
    # probe decides at runtime whether a buffer really landed in it from
    # those same two constants. If the script and the header disagree,
    # the board's own boot report is answering a different question from
    # the one the linker was asked - so the header is the authority and
    # this reads it rather than restating it.
    base = re.search(r"define\s+ENF_SDRAM_BASE\s+(0x[0-9A-Fa-f]+)", hdr)
    bank_base = int(base.group(1), 16) if base else None
    bank_len = None
    # R682e: the header stopped spelling the size as a literal. R1's last
    # unread region was "the SDRAM width", and the answer was already in
    # the project's own pin map, so enf.h now DERIVES the size from the
    # geometry (bus bits, row bits, column bits, banks) instead of
    # repeating 32 MiB beside it. This reader follows it there rather
    # than hard-coding the number back - the header is still the
    # authority, it just states the number one level further down.
    geometry = {}
    for macro in ("ENF_SDRAM_BUS_BITS", "ENF_SDRAM_ROW_BITS",
                  "ENF_SDRAM_COL_BITS", "ENF_SDRAM_BANKS"):
        hit = re.search(r"define\s+%s\s+(\d+)u" % macro, hdr)
        if hit:
            geometry[macro] = int(hit.group(1))
    if len(geometry) == 4:
        bank_len = ((1 << geometry["ENF_SDRAM_ROW_BITS"])
                    * (1 << geometry["ENF_SDRAM_COL_BITS"])
                    * geometry["ENF_SDRAM_BANKS"]
                    * (geometry["ENF_SDRAM_BUS_BITS"] // 8))
    else:
        size = re.search(r"define\s+ENF_SDRAM_BYTES\s+\(([^)]*)\)", hdr)
        if size:
            try:
                bank_len = int(eval(size.group(1).replace("u", "")))  # noqa: S307
            except Exception:
                bank_len = None
    if bank_base is None or bank_len is None:
        err("enf.h no longer names ENF_SDRAM_BASE/ENF_SDRAM_BYTES - this "
            "check reads the bank from the header on purpose; without them "
            "it would have to hard-code the number the header owns.")
    elif "SDRAM" not in mem:
        if any(v[0] == ".sdram" or ".sdram" in v[0] for v in secs_preview(ld)):
            err("a .sdram output section exists but MEMORY declares no SDRAM "
                "region")
        else:
            note("MEMORY declares no SDRAM region (nothing is placed there "
                 "in this script)")
    else:
        o, n = mem["SDRAM"]
        if o != bank_base:
            err("SDRAM ORIGIN is 0x%08X but enf.h says the bank starts at "
                "0x%08X (ENF_SDRAM_BASE). Every address the linker hands out "
                "is %+d bytes from where the firmware believes the bank is, "
                "and ENF_IN_SDRAM - the port's boot probe - answers from the "
                "HEADER, so the two can disagree about whether a buffer "
                "'reached SDRAM' at all."
                % (o, bank_base, o - bank_base))
        if o + n > bank_base + bank_len:
            over = (o + n) - (bank_base + bank_len)
            err("SDRAM region ends at 0x%08X, which is %u KB past the end of "
                "the %u MB bank (0x%08X). The linker will place into that "
                "tail without complaint; the chip has nothing there. Today "
                "only the first %u KB of the region is occupied, so this is "
                "latent, not live - which is precisely why nothing has ever "
                "caught it."
                % (o + n, over // 1024, bank_len // (1024 * 1024),
                   bank_base + bank_len, 816))
        if o == bank_base and o + n <= bank_base + bank_len:
            print("  OK  SDRAM 0x%08X +%u MB agrees with enf.h's bank"
                  % (o, n // (1024 * 1024)))

    # ---- output sections and their globs --------------------------------
    # name -> (globs, region, is_noload, has_AT, body)
    secs = {}
    # NOTE: the trailing region groups must NOT use \s - \s eats the
    # newline that starts the next section, and finditer then resumes
    # past it, silently skipping every OTHER section. That bug made this
    # tool's first run report .dtcmram and .itcm as missing when both
    # were plainly there. Use [ \t] so line starts stay intact.
    for m in re.finditer(
            r"(?m)^[ \t]*(\.[\w.]+)[ \t]*(\(\s*(?:NOLOAD|READONLY)\s*\))?[ \t]*:"
            r"[ \t]*(?:AT[ \t]*\([^)]*\)[ \t]*)?\{(.*?)\}"
            r"(?:[ \t]*(>[ \t]*\w+))?(?:[ \t]*(AT[ \t]*>[ \t]*\w+))?",
            ld, re.S):
        name, attr, body, region, at = m.groups()
        globs = re.findall(r"\*\(([^)]*)\)", body)
        flat = []
        for g in globs:
            flat.extend(g.split())
        secs[name] = (flat, (region or "").replace(">", "").strip(),
                      bool(attr and "NOLOAD" in attr), bool(at), body)

    emitted = emitted_sections(hdr)

    # ---- the cross-check this tool exists for ---------------------------
    print()
    print("-- does the firmware's output land where you meant it to? --")
    plan = [
        ("ENF_SECTION_DTCM", "DTCMRAM", True,
         "CPU-hot scratch, e.g. ENF_DecodeCtx (512 B)"),
        ("ENF_DECODE_HOT", "ITCMRAM", False,
         "the decode hot path, only when ENF_DECODE_IN_ITCM=1"),
        ("ENF_SECTION_SDRAM", "SDRAM", True, "the big capture record"),
    ]
    for macro, want_region, want_noload, what in plan:
        sect = emitted.get(macro)
        if sect is None:
            note("%-18s inactive in enf.h right now (%s)" % (macro, what))
            continue
        hit = [s for s, v in secs.items()
               if any(glob_matches(g, sect) for g in v[0])]
        if not hit:
            err("%s emits section \"%s\" but NO output section in this script "
                "collects it. It becomes an orphan and GNU ld drops it beside "
                ".bss - you silently never reach %s."
                % (macro, sect, want_region))
            cands = [s for s in secs if want_region == secs[s][1]]
            if cands:
                err("   -> %s collects %s; either rename the macro or add "
                    "*(%s) there." % (cands[0], secs[cands[0]][0], sect))
            continue
        for h in hit:
            globs, region, noload, has_at, _ = secs[h]
            if region != want_region:
                err("%s -> section \"%s\" -> %s, but that is >%s, not >%s"
                    % (macro, sect, h, region, want_region))
            else:
                print("  OK  %-18s -> \"%s\" -> %s >%s" % (macro, sect, h, region))
            if not want_noload and noload:
                err("   %s is (NOLOAD) but holds code/initialised data - "
                    "nothing is copied in and you execute garbage." % h)
            if not want_noload and not has_at:
                err("   %s has no 'AT> FLASH' - there is no flash image to "
                    "copy from at startup." % h)

    # R718 optional-fallback SRAM sections (.ram_d3 and .ram_d2_la)
    for macro, want_regions, frag, what in (
        ("ENF_SECTION_RAM_D3", ("RAM_D3",), "enf_ram_d3.ld",
         "cold command scan arrays (48 KB out of RAM_D1)"),
        ("ENF_SECTION_RAM_D2_LA", ("RAM_D2_LA",), "enf_ram_d2_la.ld",
         "LA DMA2 pool (96 KB at 0x30024000..0x30047FFF, above ETH/lwIP/ADC rings)"),
        ("ENF_SECTION_RAM_D1", ("RAM_D1",), "CubeIDE .dma_buffer_d1",
         "pattern DMA2 pool (64 KB zero-wait-state AXI SRAM, off slow FMC SDRAM)"),
    ):
        sect = emitted.get(macro)
        if sect is None:
            continue
        hit = [s for s, v in secs.items()
               if any(glob_matches(g, sect) for g in v[0])]
        if not hit:
            warn("%s emits \"%s\" (%s) which is not collected in this .ld; "
                 "GNU ld falls back to RAM_D1 .bss (paste %s to move it)."
                 % (macro, sect, what, frag))
            continue
        for h in hit:
            globs, region, noload, has_at, _ = secs[h]
            if region == "DTCMRAM":
                err("%s -> %s is >DTCMRAM, but DMA2 CANNOT access DTCM!" % (macro, h))
            elif macro == "ENF_SECTION_RAM_D2_LA" and region == "RAM_D2":
                err("%s -> %s is >RAM_D2 without splitting at 0x30024000 (collides "
                    "with lwIP heap 0x30006000 and ENF_ADC_RING_PTR1..3 0x3000C000)! "
                    "Use >RAM_D2_LA from enf_ram_d2_la.ld." % (macro, h))
            elif region not in want_regions:
                err("%s -> section \"%s\" -> %s >%s, expected >%s"
                    % (macro, sect, h, region, "/".join(want_regions)))
            else:
                if macro == "ENF_SECTION_RAM_D2_LA" and "RAM_D2_LA" in mem:
                    o, n = mem["RAM_D2_LA"]
                    if o < 0x30024000 or o + n > 0x30048000:
                        err("RAM_D2_LA (0x%08X +%uK) overlaps reserved lower RAM_D2 "
                            "(0x30000000..0x30023FFF) or exceeds 0x30048000"
                            % (o, n // 1024))
                print("  OK  %-18s -> \"%s\" -> %s >%s" % (macro, sect, h, region))
            if not noload:
                err("   %s should be (NOLOAD) scratch" % h)

    # ---- ETH / lwIP descriptors & RX pool (must live in non-cacheable RAM_D2) ----
    if "RAM_D2" in mem:
        for eth_sec in (".RxDecripSection", ".TxDecripSection", ".Rx_PoolSection"):
            if eth_sec not in secs:
                err("missing '%s' (>RAM_D2) - GNU ld drops ETH/lwIP DMA buffers "
                    "into cached RAM_D1 (pool=0x24xxxxxx), breaking Ethernet/UDP!" % eth_sec)
            else:
                _, eth_region, _, _, _ = secs[eth_sec]
                if eth_region != "RAM_D2":
                    err("%s is >%s, expected >RAM_D2 (non-cacheable MPU region)" % (eth_sec, eth_region))
                else:
                    print("  OK  %-18s -> >RAM_D2" % eth_sec)

    # ---- ITCM: the copy loop, and why the view says 0 % -----------------
    print()
    print("-- ITCM --")
    if ".itcm" in secs:
        globs, region, noload, has_at, _ = secs[".itcm"]
        syms = set(re.findall(r"(_s?i?itcm|_eitcm|_sitcm)\s*=", ld))
        for s in ("_sitcm", "_eitcm"):
            if s not in syms:
                err(".itcm exists but does not define %s - the startup copy "
                    "loop has no bounds." % s)
        if not re.search(r"_siitcm\s*=\s*LOADADDR\s*\(\s*\.itcm\s*\)", ld):
            err("missing '_siitcm = LOADADDR(.itcm);' - the copy loop cannot "
                "find the flash image.")
        if region == "ITCMRAM" and has_at and not noload and not ERRORS:
            print("  OK  .itcm >ITCMRAM AT> FLASH, bounds symbols present")
        hot = re.search(r"#\s*define\s+ENF_DECODE_IN_ITCM\s+(\d+)", hdr)
        if hot and hot.group(1) == "0":
            warn("the script is CORRECT but ENF_DECODE_IN_ITCM defaults to 0, "
                 "so ENF_DECODE_HOT expands to nothing, so .itcm is EMPTY. "
                 "That - not a script bug - is why the memory view shows "
                 "ITCMRAM 0 %. Build with -DENF_DECODE_IN_ITCM=1, and only "
                 "after the startup copy loop exists.")
        note("a .ld cannot prove the copy loop runs. Before enabling the "
             "switch, confirm main() copies _siitcm -> _sitcm.._eitcm and "
             "then calls __DSB(); __ISB();  Without it: HardFault.")
    else:
        err("no .itcm output section - ENF_DECODE_IN_ITCM=1 would place code "
            "into an orphan section and jump into it.")

    # ---- the stack ------------------------------------------------------
    print()
    print("-- stack --")
    m = re.search(r"_estack\s*=\s*ORIGIN\s*\(\s*(\w+)\s*\)\s*\+\s*LENGTH", ld)
    if m:
        where = m.group(1)
        print("  _estack is at the top of %s" % where)
        if where != "DTCMRAM" and "DTCMRAM" in mem:
            dtcm_users = [s for s in secs if secs[s][1] == "DTCMRAM"]
            warn("the stack lives in %s while DTCMRAM (%d KB) holds only %s. "
                 "The stack is the hottest data in any program and DTCM is "
                 "single-cycle with no DMA contention. Moving it there also "
                 "takes the heap+stack reservation out of %s."
                 % (where, mem["DTCMRAM"][1] // 1024,
                    ", ".join(dtcm_users) or "nothing at all", where))
            # Conditional precondition, not a defect in the script:
            # it only bites if he takes the advice above. WARN, so the
            # exit code keeps meaning "this script is broken".
            warn("BEFORE moving the stack: any HAL call handed a LOCAL buffer "
                "(HAL_UART_Transmit_DMA(&h, buf, n) with buf on the stack) "
                "breaks silently, because DMA1/DMA2 cannot see DTCM. Audit "
                "those call sites first - this is the one change here that "
                "can cost you a day.")
    return report()


def report():
    print()
    for m in NOTES:
        print("NOTE  " + m)
    for m in WARNS:
        print("WARN  " + m)
    for m in ERRORS:
        print("ERR   " + m)
    print()
    print("RESULT: %d error(s), %d warning(s)" % (len(ERRORS), len(WARNS)))
    return 1 if ERRORS else 0


if __name__ == "__main__":
    sys.exit(main())
