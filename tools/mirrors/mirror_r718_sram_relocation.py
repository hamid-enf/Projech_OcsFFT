#!/usr/bin/env python3
"""mirror_r718_sram_relocation.py - Executable specification for R718:
STM32H743 SRAM relocation (FFT -> DTCMRAM @ N=4096, cold scan arrays ->
RAM_D3, LA RLE queues -> fast cached RAM_D1, LA DMA2 ring -> safe upper
RAM_D2 >= 0x30024000, ADC/Pattern/AWG remain in SDRAM).
"""
import os
import re
import subprocess
import sys
import tempfile

ROOT = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
FW = os.path.join(ROOT, "firmware", "enf")

_pass = 0
_fail = 0


def check(name, cond):
    global _pass, _fail
    if cond:
        _pass += 1
        print("PASS  %s" % name)
    else:
        _fail += 1
        print("FAIL  %s" % name)


def read_utf8(path):
    with open(path, "r", encoding="utf-8-sig") as f:
        return f.read()


def strip_c(text):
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


def main():
    print("== A. MEMORY MATH & BUS/DMA BUDGETS ==")
    # DTCMRAM = 128 KiB (CPU-only, no DMA1/DMA2)
    dtcm_cap = 128 * 1024
    n4096 = 4096
    b4096 = n4096 // 2 + 1
    fft_4096 = (n4096 * 4 * 2) + (b4096 * 8) + (b4096 * 4 * 2) + (2 * n4096 * 4) + 64
    n8192 = 8192
    b8192 = n8192 // 2 + 1
    fft_8192 = (n8192 * 4 * 2) + (b8192 * 8) + (b8192 * 4 * 2) + (2 * n8192 * 4) + 64
    check("N=4096 FFT arena+scratch+state fits 128 KiB DTCMRAM (%d B <= %d B)"
          % (fft_4096, dtcm_cap),
          fft_4096 == 98384 and fft_4096 < dtcm_cap)
    check("CONTROL: N=8192 FFT does NOT fit 128 KiB DTCMRAM (%d B > %d B)"
          % (fft_8192, dtcm_cap),
          fft_8192 == 196688 and fft_8192 > dtcm_cap)

    # RAM_D3 = 64 KiB
    d3_cap = 64 * 1024
    ctl_scans = 3 * 8192 * 2  # words_scan + stream_scan + decode_scan
    check("cold enf_ctl scan arrays fit 64 KiB RAM_D3 (%d B <= %d B)"
          % (ctl_scans, d3_cap),
          ctl_scans == 49152 and ctl_scans < d3_cap)

    # RAM_D2 = 288 KiB: 0x30000000..0x30023FFF (144 KiB) reserved for ETH + lwIP + ADC rings
    d2_base = 0x30000000
    lwip_heap = 0x30006000
    lwip_size = 16 * 1024
    adc_rings_end = 0x3001C000 + 32 * 1024  # 3 x 32 KiB
    d2_la_base = 0x30024000
    d2_la_size = 144 * 1024
    d2_end = d2_base + 288 * 1024
    la_pool_bytes = 96 * 1024
    check("RAM_D2 reservation ends right at 0x30024000 above lwIP heap & 3 ADC rings",
          lwip_heap + lwip_size <= 0x3000C000
          and adc_rings_end == d2_la_base
          and d2_la_base + d2_la_size == d2_end)
    check("96 KiB la_pool fits 144 KiB upper RAM_D2 window with 48 KiB headroom",
          la_pool_bytes + 48 * 1024 == d2_la_size)

    # RAM_D1 net headroom: freed 192.1 KB FFT + 48 KB scans = +240.1 KB; took 256 KB RLE
    # Remaining SDRAM tenants: adc_stage (384K) + awg_dma_buf (16K) = 400 KiB (pat_buf moved to RAM_D1 in R719)
    sdram_rem = 393216 + 16384
    check("remaining SDRAM tenants sum to 400 KiB (409600 B)",
          sdram_rem == 409600)

    print("\n== B. FIRMWARE SOURCES (COMMENTS STRIPPED) ==")
    enf_h = strip_c(read_utf8(os.path.join(FW, "enf.h")))
    eng = strip_c(read_utf8(os.path.join(FW, "enf_fft_engine.c")))
    ctl = strip_c(read_utf8(os.path.join(FW, "enf_ctl.c")))
    port = strip_c(read_utf8(os.path.join(FW, "enf_stm32_port.c")))

    check("enf.h sets ENF_FFT_MAX_LOG2 to 12u (4096-pt DTCM ceiling)",
          "#define ENF_FFT_MAX_LOG2 12u" in enf_h)
    check("enf_fft_engine.c auto-enables ENF_FFT_ARENA_DTCM when LOG2 <= 12",
          re.search(r"#\s*define\s+ENF_FFT_ARENA_DTCM\s+1", eng) is not None
          and "ENF_FFT_MAX_LOG2 > 12" in eng)
    # R284 raised the stage from 1 channel x 6 MiB to 3 channels x 8 MiB
    # (24 MiB), which is why the old literal 6291456 is gone. The law is that
    # the tenants figure is the STAGE plus the replay slots -- derived, never a
    # hand-typed total -- and that the stage really is the 3-channel figure.
    # Pinning either number again is how this mirror went stale in the first
    # place, so both sides are read from enf.h and the sum is checked.
    _stage = re.search(r"#define\s+ENF_SDRAM_ADSTAGE_BYTES\s+\(?\s*([0-9u]+)\s*\*\s*([0-9u]+)\s*\*\s*([0-9u]+)",
                       enf_h)
    _stage_bytes = None
    if _stage:
        _stage_bytes = 1
        for g in _stage.groups():
            _stage_bytes *= int(g.rstrip("u"))
    check("enf.h derives ENF_SDRAM_TENANTS_BYTES from the stage size plus replay",
          re.search(r"#define\s+ENF_SDRAM_TENANTS_BYTES\s+\(\s*ENF_SDRAM_ADSTAGE_BYTES\s*\+\s*ENF_REPLAY_BYTES\s*\)",
                    enf_h) is not None)
    check("the SDRAM stage is three channels of 8 MiB (R284's 24 MiB, not R166's 6 MiB)",
          _stage_bytes == 3 * 4194304 * 2)
    check("enf.h defines ENF_SECTION_RAM_D3 and ENF_SECTION_RAM_D2_LA + boundary macros",
          "#  define ENF_SECTION_RAM_D3" in enf_h
          and "#  define ENF_SECTION_RAM_D2_LA" in enf_h
          and "ENF_IN_RAM_D2_LA" in enf_h
          and "ENF_IN_RAM_D2_RESERVED" in enf_h)
    check("enf_ctl.c places all 3 cold scan buffers in ENF_SECTION_RAM_D3",
          all(re.search(rf"{sym}\[ENF_LOGIC_BLOCK_SCAN_MAX\]\s+ENF_SECTION_RAM_D3", ctl)
              for sym in ("words_scan", "stream_scan", "decode_scan")))
    check("enf_stm32_port.c moves la_pool to ENF_SECTION_RAM_D2_LA (never DTCM, never SDRAM)",
          "la_pool[LA_POOL_BYTES / 2u] ENF_SECTION_RAM_D2_LA" in port)
    check("enf_stm32_port.c moves la_rle_word and la_rle_run out of SDRAM into cached RAM_D1",
          all((m := re.search(rf"static\s+uint16_t\s+{arr}\[LA_RLE_Q_CAP\]([^;]*);", port)) is not None
              and "ENF_SECTION_SDRAM" not in m.group(1)
              and "ENF_SECTION_DTCM" not in m.group(1)
              for arr in ("la_rle_word", "la_rle_run")))
    # R284 spells the same two facts with adc_stage_ptr / adc_stage(0).
    check("la_pool_probe verifies both LA SRAM placement and SDRAM health via adc_stage",
          "ENF_IN_RAM_D2_LA(la_pool)" in port
          and "ENF_IN_RAM_D2_RESERVED(la_pool)" in port
          and ("ENF_IN_SDRAM(adc_stage)" in port or "ENF_IN_SDRAM(adc_stage_ptr)" in port)
          and re.search(r"adc_stage(?:\(0\)|\[0\])\[offs\[k\]\]\s*=\s*want\[k\];", port) is not None)

    print("\n== C. LINKER FRAGMENTS & ABLATION CONTROLS ==")
    d3_ld = read_utf8(os.path.join(FW, "enf_ram_d3.ld"))
    d2_ld = read_utf8(os.path.join(FW, "enf_ram_d2_la.ld"))
    check("enf_ram_d3.ld collects .ram_d3 into >RAM_D3 (NOLOAD)",
          "*(.ram_d3)" in d3_ld and ">RAM_D3" in d3_ld and "(NOLOAD)" in d3_ld)
    check("enf_ram_d2_la.ld collects .ram_d2_la into >RAM_D2_LA at 0x30024000 (NOLOAD)",
          "*(.ram_d2_la)" in d2_ld and ">RAM_D2_LA" in d2_ld and "0x30024000" in d2_ld and "(NOLOAD)" in d2_ld)

    linter = os.path.join(ROOT, "tools", "lint_linker_script.py")
    base_ld = read_utf8(os.path.join(FW, "reference", "LinkerScript_H743_owner.ld"))
    with tempfile.TemporaryDirectory() as td:
        good_ld = os.path.join(td, "good.ld")
        good_txt = base_ld.replace(
            "  RAM_D2 (xrw)   : ORIGIN = 0x30000000, LENGTH = 288K",
            "  RAM_D2 (xrw)   : ORIGIN = 0x30000000, LENGTH = 144K\n"
            "  RAM_D2_LA (xrw): ORIGIN = 0x30024000, LENGTH = 144K"
        ).replace(
            "  .ARM.attributes 0 : { *(.ARM.attributes) }",
            "  .ram_d3 (NOLOAD) : { . = ALIGN(32); *(.ram_d3) *(.ram_d3*) . = ALIGN(32); } >RAM_D3\n"
            "  .ram_d2_la (NOLOAD) : { . = ALIGN(32); _sram_d2_la = .; *(.ram_d2_la) *(.ram_d2_la*) . = ALIGN(32); } >RAM_D2_LA\n"
            "  .ARM.attributes 0 : { *(.ARM.attributes) }"
        )
        open(good_ld, "w", encoding="utf-8").write(good_txt)
        rg = subprocess.run([sys.executable, linter, good_ld], capture_output=True, text=True)
        check("complete R718 .ld passes lint_linker_script with 0 errors",
              rg.returncode == 0 and "ENF_SECTION_RAM_D3" in rg.stdout and "ENF_SECTION_RAM_D2_LA" in rg.stdout)

        # Ablation 1: placing .ram_d2_la into DTCMRAM must be rejected (DMA2 cannot access DTCM)
        bad_dtcm = os.path.join(td, "bad_dtcm.ld")
        open(bad_dtcm, "w", encoding="utf-8").write(
            good_txt.replace(">RAM_D2_LA", ">DTCMRAM")
        )
        r_dtcm = subprocess.run([sys.executable, linter, bad_dtcm], capture_output=True, text=True)
        check("ABLATION: .ram_d2_la in DTCMRAM is caught as an ERROR (DMA2 cannot access DTCM)",
              r_dtcm.returncode != 0 and "DMA2 CANNOT access DTCM" in r_dtcm.stdout)

        # Ablation 2: placing .ram_d2_la into unsplit RAM_D2 must be rejected (collides with lwIP/ADC rings)
        bad_d2 = os.path.join(td, "bad_d2.ld")
        open(bad_d2, "w", encoding="utf-8").write(
            good_txt.replace(">RAM_D2_LA", ">RAM_D2")
        )
        r_d2 = subprocess.run([sys.executable, linter, bad_d2], capture_output=True, text=True)
        check("ABLATION: .ram_d2_la in unsplit RAM_D2 is caught as an ERROR (collides with lwIP/ADC)",
              r_d2.returncode != 0 and "0x30024000" in r_d2.stdout)

    print("\nmirror_r718_sram_relocation: %d/%d" % (_pass, _pass + _fail))
    return 1 if _fail else 0


if __name__ == "__main__":
    sys.exit(main())
