/*
 * enf_sdram.ld — R166: the SDRAM SECTION (paste-in linker fragment)
 *
 * His order: «از حافظه sdram به صورت پوینتری استفاده نکن از سکشنش استفاده کن»
 * — SDRAM through its section, never through a hand-written pointer.
 *
 * WHERE THIS GOES (a Cube file — this repo never edits it for you):
 *   the generated linker script of the CubeIDE project, e.g.
 *   <project>/STM32H743IITX_FLASH.ld, INSIDE the existing SECTIONS { ... }
 *   block, AFTER .bss and BEFORE the ._user_heap_stack block. Nothing else
 *   in that file changes.
 *
 * WHY IT IS REQUIRED: `ENF_SECTION_SDRAM` in enf.h only *requests* a section
 * named `.sdram`. A linker script that does not define such an output
 * section makes it an ORPHAN, and GNU ld's orphan rule tends to drop it
 * straight back into RAM_D1 — the buffers keep their bytes and the budget
 * does not move, silently. With this fragment the two big buffers (the
 * 96 KB logic record pool and the 64 KB pattern tables) really leave RAM_D1,
 * and the port's `DBG mem:` line at boot confirms it by address.
 *
 * WHAT IT MOVES (and what it costs): 160 KB out of RAM_D1's 512 KB.
 *   before: RAM_D1 478.33 KB used / 93.42 %  (his own memory card, R163)
 *   after : RAM_D1 318.33 KB used / 62.17 %  (+160 KB of headroom)
 *
 * THE REGION'S ORIGIN IS ALREADY OFF BY 1 MB in the template
 * (docs/HW_TEMPLATE_REVIEW.md §⑥): `SDRAM ORIGIN = 0xC0100000` while the
 * chip's bank 1 starts at 0xC0000000, so the region's last megabyte falls
 * past the end of the part. A fragment placed at the region's START is
 * inside real memory either way, so this works today — but correct the
 * origin when convenient and the whole 32 MB becomes honestly addressable:
 *
 *     SDRAM (xrw) : ORIGIN = 0xC0000000, LENGTH = 32768K
 *
 * CACHE LAW (unchanged by the move, but stated because the addresses are new):
 *   - the logic pool is WRITTEN by DMA and read by the CPU -> invalidate
 *     before the read (the port does, line ~2414 of enf_stm32_port.c);
 *   - the pattern tables are WRITTEN by the CPU and read by DMA -> clean the
 *     used span at apply (line ~1240).
 *   SDRAM at 0xC0000000 is outside every region the Cube MPU_Config declares
 *   by default, so it is CACHED by the default memory map; both calls stay
 *   necessary. A build that maps SDRAM non-cacheable keeps them harmless.
 *
 * NOLOAD: the buffers must not be zero-filled or copied at startup — RAM_D1
 * has no room for the image, SDRAM is not initialised that early, and the
 * content is scratch by contract (a record is written before it is read; a
 * pattern table is copied before its DMA starts).
 */

  .sdram (NOLOAD) :
  {
    . = ALIGN(32);
    _ssdram = .;              /* the port's weak probe looks for exactly this */
    *(.sdram)
    *(.sdram*)
    . = ALIGN(32);
    _esdram = .;
  } >SDRAM
