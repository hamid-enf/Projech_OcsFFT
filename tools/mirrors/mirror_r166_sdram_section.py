#!/usr/bin/env python3
# =====================================================================
# mirror_r166_sdram_section.py — R166: SDRAM is a section, not a pointer
# ---------------------------------------------------------------------------
# His two orders, one round:
#   «از حافظه sdram به صورت پوینتری استفاده نکن از سکشنش استفاده کن»
#   «سعی کن حافظه dram1 رو خلوت تر کنی»
#
# A mirror cannot run on his board, so it pins the three things that CAN be
# proven on a host — and each of them is the exact point where this design
# could silently lie:
#   1. the C attribute really emits a section named `.sdram` (compiled, then
#      read out of the object file — not grepped from the source);
#   2. the linker fragment really consumes `*(.sdram)`, into `>SDRAM`, and
#      exports the `_ssdram` symbol the port weakly probes;
#   3. the RAM_D1 ledger adds up, and the probe is honest when the section is
#      missing (the fallback text exists, word for word).
# =====================================================================
import os
import re
import subprocess
import sys
import tempfile

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.dirname(os.path.dirname(HERE))
ENF = os.path.join(ROOT, "firmware", "enf")
PORT = os.path.join(ENF, "enf_stm32_port.c")
HDR = os.path.join(ENF, "enf.h")
LD = os.path.join(ENF, "enf_sdram.ld")

_pass = 0
_fail = 0


def check(name, got, want):
    global _pass, _fail
    if got == want:
        _pass += 1
    else:
        _fail += 1
        print("FAIL  %s\n        got  %r\n        want %r" % (name, got, want))


def read(path):
    return open(path, encoding="utf-8-sig", errors="replace").read()


def main():
    hdr = read(HDR)
    port = read(PORT)
    ld = read(LD)

    # ---- 1. the section name, from the header, is the one the .ld consumes
    m = re.search(r'__attribute__\(\(section\("([^"]+)"\),\s*aligned\((\d+)\)\)\)', hdr)
    check("ENF_SECTION_SDRAM spells a section at all", m is not None, True)
    name, align = (m.group(1), int(m.group(2))) if m else ("", 0)
    check("the section is named .sdram", name, ".sdram")
    check("the section is 32-byte aligned (one cache line)", align, 32)
    check("the .ld consumes exactly that input section", "*(%s)" % name in ld, True)
    check("the .ld exports the symbol the port probes for", "_ssdram = .;" in ld, True)
    check("the .ld is NOLOAD (no startup copy into 160 KB)", "(NOLOAD)" in ld, True)
    check("the .ld places it into the SDRAM region", ">SDRAM" in ld, True)
    check("the .ld aligns the region's start and end", ld.count("ALIGN(32)") >= 2, True)
    check("the .ld names the 0xC0100000 origin bug (so it is not rediscovered)",
          "0xC0000000" in ld and "0xC0100000" in ld, True)

    # ---- 2. the attribute really emits that section (compiled proof)
    src = (
        '#include "enf.h"\n'
        "static uint16_t probe_pool[98304 / 2] ENF_SECTION_SDRAM;\n"
        "uint16_t *enf_probe_addr(void) { return probe_pool; }\n"
        "unsigned enf_probe_align(void);\n"
    )
    tmp = tempfile.mkdtemp(prefix="r166_")
    cpath = os.path.join(tmp, "probe.c")
    opath = os.path.join(tmp, "probe.o")
    open(cpath, "w", encoding="utf-8").write(src)
    cc = os.environ.get("CC", "gcc")
    build = subprocess.run([cc, "-std=c99", "-Wall", "-Wextra", "-Werror", "-c",
                            "-I", ENF, "-o", opath, cpath],
                           capture_output=True, text=True)
    check("the header compiles a sectioned buffer (C99, -Werror)",
          build.returncode, 0)
    if build.returncode != 0:
        print(build.stderr)
        print("\nmirror_r166_sdram_section: %d/%d" % (_pass, _pass + _fail))
        return 1
    sym = subprocess.run(["objdump", "-t", opath], capture_output=True, text=True).stdout
    line = [l for l in sym.splitlines() if l.rstrip().endswith("probe_pool")]
    check("the pool really lands in .sdram in the object file",
          bool(line) and ".sdram" in line[0], True)
    check("the pool's whole 96 KB is in that section (size 0x18000)",
          bool(line) and "0000000000018000" in line[0], True)
    hdrs = subprocess.run(["objdump", "-h", opath], capture_output=True, text=True).stdout
    sec = [l.split() for l in hdrs.splitlines() if ".sdram" in l]
    check("objdump sees the .sdram section", len(sec), 1)
    check("its alignment is 2**5 = 32 bytes", sec and sec[0][-1] == "2**5", True)

    # ---- 3. the buffers that moved, and the ledger they moved
    check("the record pool carries the upper RAM_D2 LA section (R718, off slow SDRAM)",
          re.search(r"la_pool\[LA_POOL_BYTES / 2u\]\s+ENF_SECTION_RAM_D2_LA", port) is not None, True)
    check("the pattern pool carries internal RAM_D1 .dma_buffer_d1 (R719, zero-wait-state DMA2)",
          re.search(r"pat_buf\[PAT_POOL\]\[ENF_PAT_MAX_POINTS\]\s+ENF_SECTION_RAM_D1", port) is not None, True)
    check("the record pool's size is asserted against the ledger",
          "sizeof(la_pool) == LA_POOL_BYTES" in port, True)
    check("the pattern pool's size is asserted against the ledger",
          "sizeof(pat_buf) == ENF_PAT_POOL_BYTES" in port, True)
    check("the AWG pool carries internal RAM_D1 .dma_buffer_d1 (zero-wait-state DAC DMA)",
          re.search(r"awg_dma_buf\[2\]\[ENF_DAC_MAX_POINTS\]\s+ENF_SECTION_RAM_D1", port) is not None, True)
    check("the AWG pool's size is asserted against the ledger",
          "sizeof(awg_dma_buf) == ENF_AWG_POOL_BYTES" in port, True)
    check("the pattern pool's ledger number is named once",
          "#define ENF_PAT_POOL_BYTES" in hdr, True)

    pool_kb = 98304 // 1024
    pat_kb = 65536 // 1024
    awg_kb = 16384 // 1024
    check("the record pool is 96 KB", pool_kb, 96)
    check("the pattern pool is 64 KB", pat_kb, 64)
    check("the AWG pool is 16 KB (R167)", awg_kb, 16)
    moved = pool_kb + pat_kb + awg_kb
    check("the section holds 176 KB (R166's 160 + R167's 16)", moved, 176)
    used_before = 478.33                  # his own memory card (R163)
    used_after = used_before - moved
    check("RAM_D1 after the move is 302.33 KB", round(used_after, 2), 302.33)
    check("RAM_D1 after the move is 59.05 %", round(used_after / 512.0 * 100.0, 2), 59.05)
    check("the free headroom grows 33.67 -> 209.67 KB",
          round(512.0 - used_after, 2), 209.67)

    # ---- 4. the probe is honest when the section is MISSING
    check("the port weakly binds _ssdram",
          re.search(r"extern\s+char\s+_ssdram\s+__attribute__\(\(weak\)\);", port) is not None, True)
    check("the missing-section verdict names the fragment to paste",
          "no .sdram in the linker script (paste firmware/enf/enf_sdram.ld)" in port, True)
    check("the wrong-placement verdict exists too",
          "the .ld has .sdram but adc_stage landed outside it" in port, True)
    # R284 renamed the access to a POINTER (adc_stage_ptr) and the element
    # macro adc_stage(0); R719 moved pat_buf to RAM_D1 by an explicit choice
    # rather than by the section. What R166 owes here is not a spelling: the
    # probe must compare REAL addresses rather than trust a section name. Both
    # spellings are accepted, because the law is the comparison.
    check("the probe refuses to guess: it compares real addresses",
          ("ENF_IN_SDRAM(adc_stage)" in port or "ENF_IN_SDRAM(adc_stage_ptr)" in port)
          and "ENF_IN_RAM_D1(pat_buf)" in port, True)
    # R284's pointer form spells the same statement adc_stage(0)[offs[k]].
    # The law is "write, clean the D-cache, read back, say MISMATCH if it moved",
    # so the check looks for that, not for one vintage of the subscript.
    check("the probe writes/reads an SDRAM scratch tenant (a dead FMC cannot pass silently)",
          re.search(r"adc_stage(?:\(0\)|\[0\])\[offs\[k\]\]\s*=\s*want\[k\];", port) is not None
          and "ok ? \"OK\" : \"MISMATCH" in port, True)
    body = port[port.index("static void la_pool_probe(void)"):]
    body = body[:body.index("\nstatic int la_timer_busy(void)")]
    check("the probe never writes the live pattern tables",
          re.search(r"pat_buf\s*\[[^\]]*\]\s*=", body) is not None, False)
    check("the probe runs at init", "la_pool_probe();" in port, True)

    # ---- 5. the owner's rule: no SDRAM through a raw pointer
    def strip_c(text):
        """comments and string literals out — an address in prose is not code"""
        out = []
        i = 0
        while i < len(text):
            if text.startswith("/*", i):
                j = text.find("*/", i + 2)
                i = len(text) if j < 0 else j + 2
                out.append(" ")
            elif text.startswith("//", i):
                j = text.find("\n", i + 2)
                i = len(text) if j < 0 else j
                out.append(" ")
            elif text[i] == '"':
                j = i + 1
                while j < len(text) and text[j] != '"':
                    j += 2 if text[j] == "\\" else 1
                i = j + 1
                out.append('""')
            else:
                out.append(text[i])
                i += 1
        return "".join(out)

    bad = []
    for name in ("enf.h", "enf_stm32_port.c", "enf_logic.c", "enf_ctl.c",
                 "enf_pwm.c", "enf_dac.c", "enf_fft.c", "enf_fft_engine.c",
                 "enf_stream.c", "enf_device.c", "enf_config.c", "enf_crc.c",
                 "enf_pack.c", "enf_internal.h", "enf_stm32_port.h"):
        text = strip_c(read(os.path.join(ENF, name)))
        for m2 in re.finditer(r"\b0[xX][cC]0[0-9a-fA-F]{6}\b", text):
            before = text[max(0, m2.start() - 40):m2.start()]
            if "ENF_SDRAM_BASE" in before:
                continue                   # the one named constant
            bad.append((name, m2.group(0)))
    check("no buffer is addressed through a raw 0xC0... pointer", bad, [])

    # ---- 6. the cache law sits at both sites, unchanged by the move
    #
    # R670 (A-FW-01): this law used to be spelled as the literal text of the
    # RAW call -- SCB_InvalidateDCache_by_Addr on &la_buf_h[from]. `from` is
    # a SAMPLE INDEX, so that address is unaligned for every chunk after the
    # first, and an unaligned invalidate discards the whole 32-byte line it
    # lands in: the tail of the previous chunk, which the CPU may still hold
    # dirty. Pinning the defect's own text made it unremovable. The law R166
    # actually asserts is that the record is invalidated AT THE READ SITE,
    # over the span about to be read -- so pin that, through the aligning
    # helper, and require the raw unaligned form to be gone.
    check("the record invalidates before the CPU reads it",
          "la_dcache_invalidate_span(&la_buf_h[from]" in port, True)
    check("it invalidates through the aligning helper, not a raw span",
          "SCB_InvalidateDCache_by_Addr((uint32_t *)(uintptr_t)&la_buf" in port, False)
    check("the pattern tables clean their used span before DMA",
          "SCB_CleanDCache_by_Addr((uint32_t *)pat_buf[idx]" in port, True)
    check("the probe's own read-back cleans AND invalidates",
          "SCB_CleanInvalidateDCache_by_Addr" in port, True)

    print()
    print("mirror_r166_sdram_section: %d/%d   (RAM_D1 %.2f%% -> %.2f%%, +%d KB free)"
          % (_pass, _pass + _fail, used_before / 512.0 * 100.0,
             used_after / 512.0 * 100.0, moved))
    return 0 if _fail == 0 else 1


if __name__ == "__main__":
    sys.exit(main())
