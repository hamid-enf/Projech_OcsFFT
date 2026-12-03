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
 * section can make it an ORPHAN. The current tenants are the 6 MiB ADC
 * staging ring and 8192 x 1480-byte UDP replay slots (~11.56 MiB), both
 * CPU-owned and placed here through ENF_SECTION_SDRAM. They cannot fit in
 * the MCU's 512 KiB RAM_D1: a build without the mapped section should fail
 * rather than pretending to offer replay. The boot `DBG mem:` probe checks
 * the ADC stage address and selected read/write locations. Earlier logic
 * and pattern pools have been moved to internal RAM separately.
 *
 * THE REGION'S ORIGIN IS ALREADY OFF BY 1 MB in the template
 * (docs/HW_TEMPLATE_REVIEW.md §⑥): `SDRAM ORIGIN = 0xC0100000` while the
 * chip's bank 1 starts at 0xC0000000, so the region's last megabyte falls
 * past the end of the part. The current <18 MiB section placed at the
 * region's START remains inside real memory, but correct the origin before
 * adding tenants so the whole 32 MiB is honestly addressable:
 *
 *     SDRAM (xrw) : ORIGIN = 0xC0000000, LENGTH = 32768K
 *
 * CACHE LAW: the ADC DMA writes the small RAM_D2 front-end, which the port
 * invalidates BEFORE the CPU copies surviving spans to SDRAM. Stage slots
 * and replay bytes are then written/read by the CPU only; no DMA touches
 * either SDRAM resident. The Ethernet port memcpy's replay bytes into an
 * owned lwIP PBUF_RAM before sending. The default FMC memory map is cached;
 * if the MPU attributes change, recheck both CPU access and DMA coherence.
 *
 * NOLOAD: buffers must not be zero-filled or copied at startup — RAM_D1 has
 * no room and SDRAM is not initialized that early. ADC slots are written
 * before use; replay slot lengths are reset on each negotiated START, so
 * stale NOLOAD bytes are never returned as a session datagram.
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
