/*
 * enf_ram_d2_la.ld — R718: upper RAM_D2 for the 96 KB Logic Analyzer DMA2 pool
 *
 * ============ WHY THIS IS SEPARATE FROM .dma_buffer ============
 *
 * CubeIDE reports ~270 KB free in RAM_D2 (288 KB total), because the linker
 * only sees ETH descriptors and Rx_PoolSection (~18 KB at 0x30000000).
 * However, two FIXED-ADDRESS allocations live in the lower 144 KB of RAM_D2
 * and are invisible to the linker:
 *
 *   0x30000000 .. 0x300049C0   ETH RX/TX descriptors + Rx_PoolSection (~18 KB)
 *   0x30006000 .. 0x3000A000   LWIP_RAM_HEAP_POINTER (16 KB, in .ioc)
 *   0x3000C000 .. 0x30023FFF   ENF_ADC_RING_PTR1/2/3 (3 x 32 KB = 96 KB)
 *   --------------------------------------------------------------------------
 *   0x30024000 .. 0x30047FFF   144 KB genuinely free (SRAM2 top + SRAM3)
 *
 * Placing la_pool into `.dma_buffer` (>RAM_D2) would drop it at ~0x300049C0
 * and collide directly with lwIP heap and the ADC DMA rings!
 *
 * HOW TO PASTE INTO STM32H743IITX_FLASH.ld:
 *
 *   1. In MEMORY { ... }, split RAM_D2 at 0x30024000 so overlap is a link error:
 *        RAM_D2    (xrw) : ORIGIN = 0x30000000, LENGTH = 144K
 *        RAM_D2_LA (xrw) : ORIGIN = 0x30024000, LENGTH = 144K
 *
 *   2. Inside SECTIONS { ... }, add:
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
