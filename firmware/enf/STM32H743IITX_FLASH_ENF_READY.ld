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
**    - Split RAM_D2 (144K at 0x30000000 for ETH/lwIP/ADC) and
**      RAM_D2_LA (144K at 0x30024000 for R718 96 KB LA DMA2 pool)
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
  RAM_D2    (xrw) : ORIGIN = 0x30000000, LENGTH = 144K
  RAM_D2_LA (xrw) : ORIGIN = 0x30024000, LENGTH = 144K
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
  } >RAM_D2

  /* FW-01: fixed ADC DMA rings in D2 live at 0x3000C000, 0x30014000, 0x3001C000 (3 x 32 KB) */
  _enf_fixed_adc_rings_base = 0x3000C000;
  ASSERT(_edma_buffer_d2 <= _enf_fixed_adc_rings_base, "FW-01: RAM_D2 linker sections overlap fixed ADC DMA rings at 0x3000C000")
  ASSERT(ORIGIN(RAM_D2_LA) >= 0x30024000, "FW-01: RAM_D2_LA overlaps fixed ADC DMA rings (0x3000C000..0x30023FFF)")

  .ARM.attributes 0 : { *(.ARM.attributes) }
}
