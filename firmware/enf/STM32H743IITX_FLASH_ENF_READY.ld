/*
******************************************************************************
**
**  File        : STM32H743IITX_FLASH_ENF_READY.ld
**
**  Derived from: STM32H743IITX_FLASH.txt (STM32CubeIDE template)
**  Target      : STMicroelectronics STM32H743IITx
**
**  Ready-to-use ENF linker script combining CubeIDE defaults with:
**    - Corrected SDRAM ORIGIN (0xC0000000, 32768K) matching enf.h ENF_SDRAM_BASE
**    - Explicit D2 partition (288K total, no overlaps):
**        RAM_D2       24K at 0x30000000 — ETH descriptors + RX pool
**        RAM_D2_LWIP  16K at 0x30006000 — fixed lwIP heap
**        RAM_D2_DMA    8K at 0x3000A000 — other D2 DMA buffers
**        RAM_D2_ADC   96K at 0x3000C000 — three fixed 32K ADC DMA rings
**        RAM_D2_LA   144K at 0x30024000 — R718 96 KB LA DMA2 pool
**    - .lwip_heap_reserved and .adc_dma_reserved expose fixed allocations in the map
**    - .itcm, .dtcmram, .sdram, .ram_d3, .ram_d2_la output sections
**
******************************************************************************
*/

ENTRY(Reset_Handler)

_estack = ORIGIN(RAM_D1) + LENGTH(RAM_D1);
_Min_Heap_Size = 0x8000;
_Min_Stack_Size = 0x4000;

MEMORY
{
  FLASH     (rx)  : ORIGIN = 0x08000000, LENGTH = 2048K
  DTCMRAM   (xrw) : ORIGIN = 0x20000000, LENGTH = 128K
  RAM_D1    (xrw) : ORIGIN = 0x24000000, LENGTH = 512K
  RAM_D2      (xrw) : ORIGIN = 0x30000000, LENGTH = 24K
  RAM_D2_LWIP (xrw) : ORIGIN = 0x30006000, LENGTH = 16K
  RAM_D2_DMA  (xrw) : ORIGIN = 0x3000A000, LENGTH = 8K
  RAM_D2_ADC  (xrw) : ORIGIN = 0x3000C000, LENGTH = 96K
  RAM_D2_LA   (xrw) : ORIGIN = 0x30024000, LENGTH = 144K
  RAM_D3    (xrw) : ORIGIN = 0x38000000, LENGTH = 64K
  ITCMRAM   (xrw) : ORIGIN = 0x00000000, LENGTH = 64K
  SDRAM     (xrw) : ORIGIN = 0xC0000000, LENGTH = 32768K
}

SECTIONS
{
  .isr_vector : {
    . = ALIGN(4);
    KEEP(*(.isr_vector))
    . = ALIGN(4);
  } >FLASH

  .text : {
    . = ALIGN(4);
    *(.text)
    *(.text*)
    *(.glue_7)
    *(.glue_7t)
    *(.eh_frame)
    KEEP (*(.init))
    KEEP (*(.fini))
    . = ALIGN(4);
    _etext = .;
  } >FLASH

  .rodata : {
    . = ALIGN(4);
    *(.rodata)
    *(.rodata*)
    . = ALIGN(4);
  } >FLASH

  .ARM.extab (READONLY) : {
    *(.ARM.extab* .gnu.linkonce.armextab.*)
  } >FLASH

  .ARM (READONLY) : {
    __exidx_start = .;
    *(.ARM.exidx*)
    __exidx_end = .;
  } >FLASH

  .preinit_array (READONLY) : {
    PROVIDE_HIDDEN (__preinit_array_start = .);
    KEEP (*(.preinit_array*))
    PROVIDE_HIDDEN (__preinit_array_end = .);
  } >FLASH

  .init_array (READONLY) : {
    PROVIDE_HIDDEN (__init_array_start = .);
    KEEP (*(SORT(.init_array.*)))
    KEEP (*(.init_array*))
    PROVIDE_HIDDEN (__init_array_end = .);
  } >FLASH

  .fini_array (READONLY) : {
    PROVIDE_HIDDEN (__fini_array_start = .);
    KEEP (*(SORT(.fini_array.*)))
    KEEP (*(.fini_array*))
    PROVIDE_HIDDEN (__fini_array_end = .);
  } >FLASH

  _sidata = LOADADDR(.data);

  .data : {
    . = ALIGN(4);
    _sdata = .;
    *(.data)
    *(.data*)
    *(.RamFunc)
    *(.RamFunc*)
    . = ALIGN(4);
    _edata = .;
  } >RAM_D1 AT> FLASH

  /* ITCM hot code (R606; copied by ENF_CopyItcm when ENF_DECODE_IN_ITCM=1) */
  .itcm : {
    . = ALIGN(8);
    _sitcm = .;
    *(.itcm)
    *(.itcm*)
    . = ALIGN(8);
    _eitcm = .;
  } >ITCMRAM AT> FLASH

  _siitcm = LOADADDR(.itcm);

  . = ALIGN(4);
  .bss : {
    _sbss = .;
    __bss_start__ = _sbss;
    *(.bss)
    *(.bss*)
    *(COMMON)
    . = ALIGN(4);
    _ebss = .;
    __bss_end__ = _ebss;
  } >RAM_D1

  /* DTCM scratch + R718 FFT N=4096 arena (CPU-only, never DMA1/DMA2) */
  .dtcmram (NOLOAD) : {
    . = ALIGN(8);
    _sdtcm = .;
    *(.dtcmram)
    *(.dtcmram*)
    . = ALIGN(8);
    _edtcm = .;
  } >DTCMRAM

  /* SDRAM scratch (R166; ADC stage + AWG/PWM tables) */
  .sdram (NOLOAD) : {
    . = ALIGN(32);
    _ssdram = .;
    *(.sdram)
    *(.sdram*)
    . = ALIGN(32);
    _esdram = .;
  } >SDRAM

  /* RAM_D3 cold command-only scan arrays (R718; 48 KB) */
  .ram_d3 (NOLOAD) : {
    . = ALIGN(32);
    _sram_d3 = .;
    *(.ram_d3)
    *(.ram_d3*)
    . = ALIGN(32);
    _eram_d3 = .;
  } >RAM_D3

  /* ETH / lwIP coherent-DMA descriptors and RX pool (must live in non-cacheable RAM_D2, NEVER cached RAM_D1) */
  .RxDecripSection (NOLOAD) : {
    . = ALIGN(32);
    *(.RxDecripSection)
    . = ALIGN(32);
  } >RAM_D2

  .TxDecripSection (NOLOAD) : {
    . = ALIGN(32);
    *(.TxDecripSection)
    . = ALIGN(32);
  } >RAM_D2

  .Rx_PoolSection (NOLOAD) : {
    . = ALIGN(32);
    *(.Rx_PoolSection)
    . = ALIGN(32);
  } >RAM_D2

  /* lwIP's heap is a fixed pointer, not a linker-managed object.
   * firmware/cube/projeh_ocs_fft.ioc selects 0x30006000 and lwipopts.h
   * uses a 16 KiB heap. Reserve it so no D2 output section can overlap. */
  .lwip_heap_reserved (NOLOAD) : {
    . = ALIGN(32);
    _slwip_heap_reserved = .;
    . = ORIGIN(RAM_D2_LWIP) + LENGTH(RAM_D2_LWIP);
    _elwip_heap_reserved = .;
  } >RAM_D2_LWIP

  /* ADC DMA rings are fixed-address objects in enf_stm32_port.c, not C
   * section objects. Reserve their complete 96 KiB here so the linker map
   * shows them and no future section can be placed over them. Addresses:
   * ADC1 0x3000C000, ADC2 0x30014000, ADC3 0x3001C000; each is 32 KiB. */
  .adc_dma_reserved (NOLOAD) : {
    . = ALIGN(32);
    _sadc_dma_reserved = .;
    . = ORIGIN(RAM_D2_ADC) + LENGTH(RAM_D2_ADC);
    _eadc_dma_reserved = .;
  } >RAM_D2_ADC

  /* RAM_D2_LA above ETH/lwIP/ADC fixed allocations (R718; 96 KB LA DMA2 pool) */
  .ram_d2_la (NOLOAD) : {
    . = ALIGN(32);
    _sram_d2_la = .;
    *(.ram_d2_la)
    *(.ram_d2_la*)
    . = ALIGN(32);
    _eram_d2_la = .;
  } >RAM_D2_LA

  /* RAM_D1 DMA buffers placed BEFORE heap/stack so stack descending from _estack cannot collide with static DMA buffers */
  .dma_buffer_d1 (NOLOAD) : {
    . = ALIGN(32);
    _sdma_buffer_d1 = .;
    *(.dma_buffer_d1)
    *(.dma_buffer_d1*)
    . = ALIGN(32);
    _edma_buffer_d1 = .;
  } >RAM_D1

  ._user_heap_stack : {
    . = ALIGN(8);
    PROVIDE ( end = . );
    PROVIDE ( _end = . );
    _s_heap_stack = .;
    . = . + _Min_Heap_Size;
    . = . + _Min_Stack_Size;
    . = ALIGN(8);
    _e_heap_stack = .;
  } >RAM_D1

  ASSERT(_e_heap_stack <= ORIGIN(RAM_D1) + LENGTH(RAM_D1), "FW-01: RAM_D1 static + DMA + heap + stack exceeds 512 KB RAM_D1")

  /DISCARD/ : {
    libc.a ( * )
    libm.a ( * )
    libgcc.a ( * )
  }

  .sdram_buffers (NOLOAD) : {
    . = ALIGN(32);
    *(.sdram_buffers)
    . = ALIGN(32);
  } >SDRAM

  .dma_buffer (NOLOAD) : {
    . = ALIGN(32);
    *(.dma_buffer)
    *(.dma_buffer*)
    . = ALIGN(32);
    _edma_buffer_d2 = .;
  } >RAM_D2_DMA

  /* FW-01: keep the five non-overlapping D2 windows in lock-step with
   * the fixed addresses in the Cube .ioc and enf_stm32_port.c. */
  _enf_fixed_adc_rings_base = ORIGIN(RAM_D2_ADC);
  ASSERT(ORIGIN(RAM_D2) == 0x30000000 && LENGTH(RAM_D2) == 24K,
         "FW-01: RAM_D2 must be the 24 KB ETH descriptor/RX-pool window")
  ASSERT(ORIGIN(RAM_D2_LWIP) == 0x30006000 && LENGTH(RAM_D2_LWIP) == 16K,
         "FW-01: RAM_D2_LWIP must reserve the 16 KB heap at 0x30006000")
  ASSERT(ORIGIN(RAM_D2_DMA) == 0x3000A000 && LENGTH(RAM_D2_DMA) == 8K,
         "FW-01: RAM_D2_DMA must be the 8 KB spare DMA window")
  ASSERT(ORIGIN(RAM_D2_ADC) == 0x3000C000 && LENGTH(RAM_D2_ADC) == 96K,
         "FW-01: RAM_D2_ADC must reserve 96 KB at 0x3000C000")
  ASSERT(ORIGIN(RAM_D2_LA) == 0x30024000 && LENGTH(RAM_D2_LA) == 144K,
         "FW-01: RAM_D2_LA must be 144 KB at 0x30024000")
  ASSERT(ORIGIN(RAM_D2_LWIP) == ORIGIN(RAM_D2) + LENGTH(RAM_D2),
         "FW-01: ETH window must end exactly where lwIP heap begins")
  ASSERT(ORIGIN(RAM_D2_DMA) == ORIGIN(RAM_D2_LWIP) + LENGTH(RAM_D2_LWIP),
         "FW-01: lwIP heap window must end exactly where spare DMA begins")
  ASSERT(ORIGIN(RAM_D2_ADC) == ORIGIN(RAM_D2_DMA) + LENGTH(RAM_D2_DMA),
         "FW-01: spare DMA window must end exactly where ADC rings begin")
  ASSERT(ORIGIN(RAM_D2_LA) == ORIGIN(RAM_D2_ADC) + LENGTH(RAM_D2_ADC),
         "FW-01: ADC rings must end exactly where LA window begins")
  ASSERT(_slwip_heap_reserved == 0x30006000 && _elwip_heap_reserved == 0x3000A000,
         "FW-01: lwIP heap reservation does not match 0x30006000 / 16 KB")
  ASSERT(_edma_buffer_d2 <= ORIGIN(RAM_D2_ADC),
         "FW-01: D2 DMA buffers overlap the fixed ADC DMA rings")
  ASSERT(_sadc_dma_reserved == 0x3000C000 && _eadc_dma_reserved == 0x30024000,
         "FW-01: ADC DMA reservation does not match the three fixed 32 KB rings")
  ASSERT(_enf_fixed_adc_rings_base + 32K == 0x30014000,
         "FW-01: ADC2 ring address mismatch")
  ASSERT(_enf_fixed_adc_rings_base + 64K == 0x3001C000,
         "FW-01: ADC3 ring address mismatch")

  .ARM.attributes 0 : { *(.ARM.attributes) }
}
