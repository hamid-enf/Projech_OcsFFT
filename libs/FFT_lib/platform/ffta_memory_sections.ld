/*
 * Linker script fragment for FFT Analyzer buffers.
 *
 * Copy the relevant output sections into your STM32 linker script and map them
 * to the memory regions available on your MCU.
 *
 * Example MEMORY names used below:
 *   DTCMRAM  - fast CPU-only RAM, good for FFT work buffers
 *   RAM_D2   - DMA-accessible RAM on some STM32H7 devices
 *   AXIRAM   - large RAM, cache considerations apply
 */

/* Fast work buffers */
.dtcmram (NOLOAD) :
{
    . = ALIGN(32);
    *(.dtcmram)
    *(.dtcmram*)
    . = ALIGN(32);
} >DTCMRAM

/* DMA buffers: make this region non-cacheable through MPU, or clean/invalidate cache. */
.dma_buffer (NOLOAD) :
{
    . = ALIGN(32);
    *(.dma_buffer)
    *(.dma_buffer*)
    . = ALIGN(32);
} >RAM_D2

/* Optional AXI SRAM placement */
.axisram (NOLOAD) :
{
    . = ALIGN(32);
    *(.axisram)
    *(.axisram*)
    . = ALIGN(32);
} >AXIRAM
