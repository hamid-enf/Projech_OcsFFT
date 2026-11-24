/*
 * enf_ram_d2_la.ld — R718: upper RAM_D2 for the 96 KB Logic Analyzer DMA2 pool
 *
 * ============ WHY THIS IS SEPARATE FROM .dma_buffer ============
 *
 * The linker splits the 288 KB D2 SRAM into five exclusive windows:
 *
 *   0x30000000 .. 0x30005FFF    24 KB ETH descriptors + RX pool
 *   0x30006000 .. 0x30009FFF    16 KB lwIP heap (fixed heap pointer)
 *   0x3000A000 .. 0x3000BFFF     8 KB other D2 DMA buffers
 *   0x3000C000 .. 0x30023FFF    96 KB ADC DMA (three fixed 32 KB rings)
 *   0x30024000 .. 0x30047FFF   144 KB Logic Analyzer DMA2 pool region
 *
 * The lwIP heap and ADC pointers are fixed-address allocations, not C
 * section objects. The ready linker reserves them with the
 * `.lwip_heap_reserved` and `.adc_dma_reserved` NOLOAD output sections.
 *
 * HOW TO PASTE INTO STM32H743IITX_FLASH.ld:
 *
 *   1. In MEMORY { ... }, split D2 into five non-overlapping regions:
 *        RAM_D2      (xrw) : ORIGIN = 0x30000000, LENGTH = 24K
 *        RAM_D2_LWIP (xrw) : ORIGIN = 0x30006000, LENGTH = 16K
 *        RAM_D2_DMA  (xrw) : ORIGIN = 0x3000A000, LENGTH = 8K
 *        RAM_D2_ADC  (xrw) : ORIGIN = 0x3000C000, LENGTH = 96K
 *        RAM_D2_LA   (xrw) : ORIGIN = 0x30024000, LENGTH = 144K
 *
 *   2. Map ETH descriptors and RX pool to >RAM_D2, and `.dma_buffer`
 *      to >RAM_D2_DMA.
 *
 *   3. Reserve the fixed 16 KiB lwIP heap at 0x30006000:
 *        .lwip_heap_reserved (NOLOAD) : {
 *          _slwip_heap_reserved = .;
 *          . = ORIGIN(RAM_D2_LWIP) + LENGTH(RAM_D2_LWIP);
 *          _elwip_heap_reserved = .;
 *        } >RAM_D2_LWIP
 *
 *   4. Reserve the ADC rings:
 *        .adc_dma_reserved (NOLOAD) : {
 *          _sadc_dma_reserved = .;
 *          . = ORIGIN(RAM_D2_ADC) + LENGTH(RAM_D2_ADC);
 *          _eadc_dma_reserved = .;
 *        } >RAM_D2_ADC
 *
 *   5. Add the LA section below:
 */

  .ram_d2_la (NOLOAD) :
  {
    . = ALIGN(32);
    _sram_d2_la = .;          /* weak-checked by la_pool_probe() at boot */
    *(.ram_d2_la)
    *(.ram_d2_la*)
    . = ALIGN(32);
    _eram_d2_la = .;
  } >RAM_D2_LA
