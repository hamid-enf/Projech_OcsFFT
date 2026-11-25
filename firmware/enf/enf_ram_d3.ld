/*
 * enf_ram_d3.ld — R718: the RAM_D3 SECTION (paste-in linker fragment)
 *
 * Moves the cold/command-only 48 KB scan arrays in enf_ctl.c
 * (words_scan, stream_scan, decode_scan) out of RAM_D1 into the
 * previously unused 64 KB RAM_D3 (0x38000000..0x3800FFFF).
 *
 * WHERE THIS GOES:
 *   <project>/STM32H743IITX_FLASH.ld, inside the existing SECTIONS { ... }
 *   block. Your CubeIDE MEMORY block already declares:
 *       RAM_D3 (xrw) : ORIGIN = 0x38000000, LENGTH = 64K
 *
 * SAFE FALLBACK:
 *   If you omit this fragment, GNU ld treats .ram_d3 as an orphan and
 *   drops the 48 KB back into RAM_D1 — it compiles and runs identically,
 *   just without the +48 KB RAM_D1 savings.
 */

  .ram_d3 (NOLOAD) :
  {
    . = ALIGN(32);
    _sram_d3 = .;
    *(.ram_d3)
    *(.ram_d3*)
    . = ALIGN(32);
    _eram_d3 = .;
  } >RAM_D3
