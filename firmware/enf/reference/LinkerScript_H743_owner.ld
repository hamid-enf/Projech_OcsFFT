/* Owner's STM32CubeIDE LinkerScript.ld — pasted 2026-11-05, verbatim.
   Read-only snapshot. See reference/README.md. */
ENTRY(Reset_Handler)
_estack = ORIGIN(RAM_D1) + LENGTH(RAM_D1);    /* end of RAM */
_Min_Heap_Size = 0x1000;
_Min_Stack_Size = 0x1000;
MEMORY
{
  FLASH (rx)     : ORIGIN = 0x08000000, LENGTH = 2048K
  DTCMRAM (xrw)  : ORIGIN = 0x20000000, LENGTH = 128K
  RAM_D1 (xrw)   : ORIGIN = 0x24000000, LENGTH = 512K
  RAM_D2 (xrw)   : ORIGIN = 0x30000000, LENGTH = 288K
  RAM_D3 (xrw)   : ORIGIN = 0x38000000, LENGTH = 64K
  ITCMRAM (xrw)  : ORIGIN = 0x00000000, LENGTH = 64K
  /* R670 (A-FW-08): FMC SDRAM bank 1 begins at 0xC0000000, which is what
     enf.h's ENF_SDRAM_BASE says and what ENF_IN_SDRAM tests against at
     boot. The template shipped 0xC0100000 -- one megabyte in -- so the
     declared region also ran 1 MB past the end of the 32 MB part. Only
     816 KB is tenanted today, so nothing had yet been placed in that
     phantom tail; the error was latent, not quiet. docs/HW_TEMPLATE_
     REVIEW.md section 6 and enf_sdram.ld's header both recorded it, and
     tools/lint_linker_script.py ran on this very file without looking
     at SDRAM. It looks now. */
  SDRAM (xrw) 	 : ORIGIN = 0xC0000000, LENGTH = 32768K
}
SECTIONS
{
  .isr_vector : { . = ALIGN(4); KEEP(*(.isr_vector)) . = ALIGN(4); } >FLASH
  .text : { . = ALIGN(4); *(.text) *(.text*) *(.glue_7) *(.glue_7t) *(.eh_frame)
    KEEP (*(.init)) KEEP (*(.fini)) . = ALIGN(4); _etext = .; } >FLASH
  .rodata : { . = ALIGN(4); *(.rodata) *(.rodata*) . = ALIGN(4); } >FLASH
  .ARM.extab (READONLY) : { *(.ARM.extab* .gnu.linkonce.armextab.*) } >FLASH
  .ARM (READONLY) : { __exidx_start = .; *(.ARM.exidx*) __exidx_end = .; } >FLASH
  .preinit_array (READONLY) : { PROVIDE_HIDDEN (__preinit_array_start = .); KEEP (*(.preinit_array*)) PROVIDE_HIDDEN (__preinit_array_end = .); } >FLASH
  .init_array (READONLY) : { PROVIDE_HIDDEN (__init_array_start = .); KEEP (*(SORT(.init_array.*))) KEEP (*(.init_array*)) PROVIDE_HIDDEN (__init_array_end = .); } >FLASH
  .fini_array (READONLY) : { PROVIDE_HIDDEN (__fini_array_start = .); KEEP (*(SORT(.fini_array.*))) KEEP (*(.fini_array*)) PROVIDE_HIDDEN (__fini_array_end = .); } >FLASH
  _sidata = LOADADDR(.data);
  .data : { . = ALIGN(4); _sdata = .; *(.data) *(.data*) *(.RamFunc) *(.RamFunc*)
    . = ALIGN(4); _edata = .; } >RAM_D1 AT> FLASH
  . = ALIGN(4);
  .bss : { _sbss = .; __bss_start__ = _sbss; *(.bss) *(.bss*) *(COMMON)
    . = ALIGN(4); _ebss = .; __bss_end__ = _ebss; } >RAM_D1
  ._user_heap_stack : { . = ALIGN(8); PROVIDE ( end = . ); PROVIDE ( _end = . );
    . = . + _Min_Heap_Size; . = . + _Min_Stack_Size; . = ALIGN(8); } >RAM_D1
  /DISCARD/ : { libc.a ( * ) libm.a ( * ) libgcc.a ( * ) }
  .RxDecripSection (NOLOAD) : { . = ALIGN(32); *(.RxDecripSection) . = ALIGN(32); } >RAM_D2
  .TxDecripSection (NOLOAD) : { . = ALIGN(32); *(.TxDecripSection) . = ALIGN(32); } >RAM_D2
  .Rx_PoolSection  (NOLOAD) : { . = ALIGN(32); *(.Rx_PoolSection)  . = ALIGN(32); } >RAM_D2
  .dtcmram (NOLOAD) : { . = ALIGN(32); *(.dtcmram*) . = ALIGN(32); } >DTCMRAM
  .sdram (NOLOAD) : { . = ALIGN(32); _ssdram = .; *(.sdram) *(.sdram*) . = ALIGN(32); _esdram = .; } >SDRAM
  .itcm : { . = ALIGN(8); _sitcm = .; *(.itcm) *(.itcm*) . = ALIGN(8); _eitcm = .; } >ITCMRAM AT> FLASH
  _siitcm = LOADADDR(.itcm);
  .ARM.attributes 0 : { *(.ARM.attributes) }
}
