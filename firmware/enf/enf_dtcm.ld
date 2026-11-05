/*
 * enf_dtcm.ld — R606: the DTCM SCRATCH SECTION (paste-in linker fragment)
 *
 * Same contract as enf_sdram.ld and enf_itcm.ld: this repo never edits
 * your Cube files. You paste it, you own it.
 *
 * ============ THE RULE, BEFORE ANYTHING ELSE ============
 *
 * DMA1 AND DMA2 CANNOT ACCESS DTCM.
 *
 * They are on the AHB bus matrix in domain D2. The TCMs hang off the
 * Cortex-M7 core itself. A DMA pointed at a DTCM address does not
 * fault — it quietly transfers nothing useful. You get a stream of
 * zeroes or stale bytes, which looks exactly like a dead sensor, and
 * it will cost you a day.
 *
 * So nothing that a DMA touches goes in here. In this design that
 * means: not the ADC circular buffers (DMA1 Streams 1/4/5), not the
 * logic record pool (DMA2 from TIM4), not the DAC pattern tables
 * (DMA1 Stream 2).
 *
 * The MDMA is the exception — it reaches the TCMs through the
 * Cortex-M7's AHBS port. If you ever want a DMA-filled buffer in DTCM,
 * the master DMA is the only controller that can fill it. See
 * docs/MDMA_BANDWIDTH_R606.md.
 *
 * WHAT SHOULD GO HERE
 *   ENF_DecodeCtx — 512 bytes, four slots of 120 B plus the counters.
 *   It is read and written on EVERY sample of a capture and no DMA
 *   ever touches it. It is the single best DTCM candidate in the
 *   firmware.
 *
 *   Declare it in your port as:
 *       static ENF_DecodeCtx g_decode ENF_SECTION_DTCM;
 *
 * WHERE THIS GOES
 *   <project>/STM32H743IITX_FLASH.ld, inside the existing SECTIONS
 *   { ... } block. Anywhere after .bss is fine.
 *
 *   Your MEMORY block already declares DTCMRAM in every CubeIDE
 *   template for this part:
 *       DTCMRAM (xrw) : ORIGIN = 0x20000000, LENGTH = 128K
 *
 * NOLOAD, AND WHY THAT IS SAFE HERE
 *   Unlike .itcm, this section holds DATA, not code, and it is for
 *   SCRATCH only — buffers whose contents are written before they are
 *   read. Nothing is copied at startup, so there is no copy loop to
 *   forget and no HardFault waiting for you.
 *
 *   If you ever put something here that needs an initial value, this
 *   fragment is the wrong tool: that needs `AT> FLASH` plus a startup
 *   copy, exactly like enf_itcm.ld does for code.
 *
 * HOW TO KNOW IT WORKED
 *   Print &g_decode at boot. 0x20000000-0x2001FFFF is DTCM.
 *   0x24xxxxxx means the fragment did not take and you are still in
 *   RAM_D1 — the safe failure, not a crash.
 *
 * WHAT IT IS WORTH
 *   512 bytes out of RAM_D1, and a decode context that never waits on
 *   the AXI matrix while a DMA burst has it. Like the ITCM placement,
 *   expect it as a lower WORST CASE rather than a higher average.
 */

  .dtcmram (NOLOAD) :
  {
    . = ALIGN(8);
    _sdtcm = .;
    *(.dtcmram)
    *(.dtcmram*)
    . = ALIGN(8);
    _edtcm = .;
  } >DTCMRAM
