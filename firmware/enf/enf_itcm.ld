/*
 * enf_itcm.ld — R606: the ITCM CODE SECTION (paste-in linker fragment)
 *
 * Same contract as enf_sdram.ld: this repo never edits your Cube files.
 * You paste it, you own it, and the board tells you at boot whether it
 * took.
 *
 * WHAT IT IS FOR
 *   ENF_DECODE_IN_ITCM=1 puts the decode engine's three hot functions
 *   (slot_step, ENF_DecodeFeed, ENF_DecodeFeedRun) into a section named
 *   `.itcm`. The Cortex-M7 fetches ITCM in ONE cycle, with no bus
 *   contention and no cache to miss. Flash on this part runs at 2-3
 *   wait states at 480 MHz; the I-cache hides that right up until a
 *   capture's data traffic evicts it, which is precisely when the
 *   decode path is hottest. 64 KB of ITCM sits unused in this design.
 *
 * ============ READ THIS BEFORE YOU PASTE IT ============
 *
 * `.sdram` was a NOLOAD scratch section: nothing had to be copied into
 * it and a missing fragment only meant the buffers stayed in RAM_D1.
 * `.itcm` IS NOT LIKE THAT. It holds CODE, and code has to be copied
 * from flash into ITCM before anything calls it. If you declare the
 * section WITHOUT the copy, the first decoded edge jumps into
 * uninitialised RAM and the board HardFaults.
 *
 * That is why ENF_DECODE_IN_ITCM defaults to 0 in enf.h, and why
 * nothing in this repository turns it on for you.
 *
 * WHERE THIS GOES
 *   <project>/STM32H743IITX_FLASH.ld, inside the existing SECTIONS
 *   { ... } block. Put it immediately AFTER the .data block, so the
 *   startup copy loop that already exists for .data is the model you
 *   are following.
 *
 *   Your MEMORY block almost certainly already declares ITCMRAM:
 *     ITCMRAM (xrw) : ORIGIN = 0x00000000, LENGTH = 64K
 *   If it does not, add that line too.
 *
 * THE COPY — the part people forget
 *   CubeIDE's generated startup_stm32h743xx.s copies .data using
 *   _sidata / _sdata / _edata. It knows nothing about .itcm. Add the
 *   same three symbols for this section and copy them in SystemInit or
 *   at the very top of main(), BEFORE ENF_Init:
 *
 *     extern uint32_t _siitcm, _sitcm, _eitcm;
 *     void ENF_CopyItcm(void)
 *     {
 *         uint32_t *src = &_siitcm, *dst = &_sitcm;
 *         while (dst < &_eitcm) { *dst++ = *src++; }
 *         __DSB(); __ISB();          // the pipeline must see new code
 *     }
 *
 *   __DSB/__ISB are not decoration. The M7 may have prefetched from
 *   those addresses already.
 *
 * HOW TO KNOW IT WORKED
 *   Put a breakpoint on ENF_DecodeFeed and read its address. Below
 *   0x00010000 means ITCM. Anywhere in 0x08xxxxxx means the fragment
 *   did not take and you are still running from flash — which is the
 *   safe failure, not a crash.
 *
 * WHAT IT IS WORTH
 *   The decode path is a switch over a handful of small engines; its
 *   cost is dominated by instruction fetch, not arithmetic. Expect the
 *   benefit to show up as a REDUCED WORST CASE rather than a higher
 *   average: the average was already fine because the I-cache was
 *   warm. See docs/MDMA_BANDWIDTH_R606.md §6 for why the worst case is
 *   the number that decides whether a capture survives.
 *
 * COST: ~2-4 KB of ITCM, and the same bytes again in flash for the
 * load image. Nothing else in the map moves.
 */

  .itcm :
  {
    . = ALIGN(8);
    _sitcm = .;               /* the copy loop's destination start */
    *(.itcm)
    *(.itcm*)
    . = ALIGN(8);
    _eitcm = .;               /* ...and its end */
  } >ITCMRAM AT> FLASH

  _siitcm = LOADADDR(.itcm);  /* where the image sits in flash */

/* ===================================================================
 * WHY THE CUBEIDE MEMORY VIEW MAY SAY "ITCMRAM 0 %"
 *
 * Almost always: because the section is EMPTY, not because this
 * fragment is wrong. ENF_DECODE_IN_ITCM defaults to 0, which makes
 * ENF_DECODE_HOT expand to nothing, which means no function carries
 * section(".itcm"), which means .itcm has zero bytes in it. The script
 * is fine; the switch is off. Build with -DENF_DECODE_IN_ITCM=1.
 *
 * Run tools/lint_linker_script.py against your real .ld and it will
 * tell you which of the two it is, without guessing.
 *
 * PROOF AT RUNTIME, once the switch is on:
 *     printf("%p\n", (void *)ENF_DecodeFeed);
 *   below 0x00010000 - ITCM, it took.
 *   0x08xxxxxx       - still flash. The safe failure, not a crash.
 * =================================================================== */
