# CubeMX project — tracked configuration

`projeh_ocs_fft.ioc` here is the **tracked source of truth** for the
STM32CubeMX configuration of the EWB-STM32H743-NANO-FULL V6.0 board
(MCU STM32H743IITx, CubeMX 6.15). The full CubeIDE project lives on the
bench PC; only the `.ioc` is versioned (everything else Cube generates
from it is reproducible).

Current content: the full legacy config (ADC/FMC/ETH+LWIP/USART/DAC/CRC)
**plus** the PWM/DIO phase pins (Plan A, `docs/PWM_DIO_ANALYSIS.md` §5):
TIM1 (PA8, PB14=CH2N, PB1=CH3N), TIM12 (PB15=CH2), TIM16 (PB8=CH1),
TIM17 (PB9=CH1 + PB7=CH1N), TIM5 (PH10, legacy), LA inputs
PH8/PH9/PH11–PH15 + PD2–PD7. Timer parameter values in Cube are a safe
scaffold only (PSC=239, ARR=999, Pulse=0) — the ENF library owns the
runtime timer configuration.

## Regeneration procedure (every time)

1. Copy `projeh_ocs_fft.ioc` over the CubeIDE project's `.ioc`.
2. Open it (Device Configuration Tool), press **Generate Code**.
3. **MANDATORY post-generation verification** — the lwIP heap pointer
   now rides the `.ioc` itself (`LWIP.LWIP_RAM_HEAP_POINTER=0x30006000`,
   proven in the v0.21 bench build), so generation should emit it
   directly into `LWIP/Target/lwipopts.h`:

   ```c
   #define LWIP_RAM_HEAP_POINTER 0x30006000   /* NOT 0x30004000 */
   ```

   Verify the generated line after EVERY regen: Cube once restored
   the broken template value `0x30004000` (it overlaps the ETH RX
   pool, ends ≈ `0x30004980`; the boot log then prints `COLLIDE` and
   the heap/pbuf pools corrupt each other — ENF README, R243c). If the
   template value ever returns, re-apply `0x30006000` by hand and
   treat it as a finding (the `.ioc` key was lost).
4. Verify the generated `MPU_Config()` (Core/Src/main.c), D2 region
   (base `0x30000000`, 512 KB) reads:

   ```c
   MPU_InitStruct.TypeExtField = MPU_TEX_LEVEL1;
   MPU_InitStruct.IsShareable  = MPU_ACCESS_SHAREABLE;
   ```

   TEX level 0 + not-shareable makes D2 **Strongly-Ordered**: every
   unaligned access faults, and lwIP header parsing is full of them →
   `UFSR.UNALIGNED` HardFault on the first Ethernet frame (R243g).
   Since 2026-10-21 the values come from this `.ioc` itself
   (`CORTEX_M7.*Region2*` keys) — before that they existed only as a
   hand-edit in generated code and one regeneration silently reverted
   them, which was the v0.2 HardFault. If these two lines ever read
   TEX_LEVEL0 again, the `.ioc` lost its keys: restore from here.
5. Rebuild, flash. Boot log must show `... MEM_SIZE=16384 OK` (not
   `COLLIDE`) and pass `R5 entering-loop` without a fault.

## ADC staging MDMA offload (R283)

The optional asynchronous D2-SRAM to SDRAM stage-copy path is documented in
[`ADC_STAGE_MDMA_SETUP.md`](ADC_STAGE_MDMA_SETUP.md). It requires three
CubeMX software-request MDMA channels, their generated IRQ handlers, and the
firmware build definition `ENF_ADC_STAGE_USE_MDMA`. The default build remains
the CPU-copy path until those CubeMX changes are made.

## The SDRAM section (R166 — required for the 160 KB move)

`firmware/enf/enf_sdram.ld` is a fragment, not a whole script. Paste the
`.sdram (NOLOAD)` block from it **inside** the generated
`STM32H743IITX_FLASH.ld`'s `SECTIONS { ... }`, after `.bss` and before the
`._user_heap_stack` block, and regenerate nothing else (the `.ioc` does not
carry linker sections — Cube regenerates the `.ld` from its own template, so
re-paste after a full regeneration).

Why it matters: `ENF_SECTION_SDRAM` only *requests* a section named `.sdram`.
A script without that output section leaves the request orphaned, GNU ld drops
the buffers back into RAM_D1, and the budget silently does not move. The
library proves the placement at boot (`DBG mem:` line, `enf_stm32_port.c`) —
if that line says `no .sdram in the linker script`, this step is missing.

What it buys, from the owner's own memory card (R163):

```
RAM_D1  before   478.33 KB / 93.42 %   (33.67 KB free)
RAM_D1  after    318.33 KB / 62.17 %   (193.67 KB free)   +160 KB
```

The 96 KB logic record pool and the 64 KB pattern tables move. Their depths,
their host-side budget and the echo (`tag 0x57`) do not change — only where
the bytes live.

Also fix, when convenient, the template's SDRAM origin: `ORIGIN = 0xC0100000`
should be `0xC0000000` (`docs/HW_TEMPLATE_REVIEW.md` §⑥).

## Quick bench verification without regeneration

The v0.2 HardFault is fixed by exactly three line edits in the
already-generated tree (proof-level, before doing the proper regen):

- `Core/Src/main.c`, `MPU_Config()`, region 2: `MPU_TEX_LEVEL0` →
  `MPU_TEX_LEVEL1` and `MPU_ACCESS_NOT_SHAREABLE` → `MPU_ACCESS_SHAREABLE`.
- `LWIP/Target/lwipopts.h`: heap pointer `0x30004000` → `0x30006000`.

## DMA rules for this project

- The ENF library creates its own `DMA_HandleTypeDef`s at runtime and
  binds requests through DMAMUX (`Init.Request` before `HAL_DMA_Init`).
  It owns DMA1_Stream1/2/3/4/5 (ADC1, DAC1_CH1, DAC1_CH2, ADC2, ADC3).
  Cube generates parallel handles for the same streams — unused by the
  library, inert, kept only because Cube wants them.
- **Reserved-free:** DMA1_Stream6, DMA1_Stream7, all DMA2 streams. Do
  not assign them to anything in CubeMX; the PWM pattern DMA and the
  logic-analyzer capture DMA will bind them at runtime.
- Never add DMA entries to timers in CubeMX (no `TIMx_UP` placeholders).

## Fault reporter note

The `DBG_FaultReport()` in `Core/Src/stm32h7xx_it.c` reads `lr` inside
an ordinary C function called *from* the handler — by then `lr` no
longer holds EXC_RETURN (it is the return address into
`HardFault_Handler`) and `__get_MSP()` is mid-frame stack, so its
`PC/LR/XPSR` printout is meaningless (v0.2 log: `PC=00000000
XPSR=FFFFFFE9`). Only the CFSR/HFSR fields are trustworthy. Regen-safe
improvement (lives in `/* USER CODE BEGIN TD */`, same signature — the
handler call sites don't change):

```c
static void DBG_FaultReport(const char *kind)
{
  uint32_t cfsr = SCB->CFSR, hfsr = SCB->HFSR;
  printf("\r\n!!! %s !!!\r\n", kind);
  printf("CFSR=%08lX HFSR=%08lX BFAR=%08lX MMFAR=%08lX\r\n",
         (unsigned long)cfsr, (unsigned long)hfsr,
         (unsigned long)SCB->BFAR, (unsigned long)SCB->MMFAR);
  /* CFSR = MMFSR[7:0] | BFSR[15:8] | UFSR[31:16] */
  if (cfsr & (1UL<<16)) printf("  UFSR UNDEFINSTR\r\n");
  if (cfsr & (1UL<<17)) printf("  UFSR INVSTATE\r\n");
  if (cfsr & (1UL<<18)) printf("  UFSR INVPC\r\n");
  if (cfsr & (1UL<<19)) printf("  UFSR NOCP\r\n");
  if (cfsr & (1UL<<24)) printf("  UFSR UNALIGNED\r\n");
  if (cfsr & (1UL<<25)) printf("  UFSR DIVBYZERO\r\n");
  if (cfsr & (1UL<<9))  printf("  BFSR PRECISERR BFARVALID=%lu\r\n", (unsigned long)((cfsr>>15)&1UL));
  if (cfsr & (1UL<<10)) printf("  BFSR IMPRECISERR\r\n");
  if (cfsr & (1UL<<11)) printf("  BFSR UNSTKERR\r\n");
  if (cfsr & (1UL<<12)) printf("  BFSR STKERR\r\n");
  if (cfsr & (1UL<<0))  printf("  MMFSR IACCVIOL\r\n");
  if (cfsr & (1UL<<1))  printf("  MMFSR DACCVIOL MMARVALID=%lu\r\n", (unsigned long)((cfsr>>7)&1UL));
  if (cfsr & (1UL<<3))  printf("  MMFSR MUNSTKERR\r\n");
  if (cfsr & (1UL<<4))  printf("  MMFSR MSTKERR\r\n");
  if (hfsr & (1UL<<30)) printf("  HFSR FORCED (escalated)\r\n");
  if (hfsr & (1UL<<1))  printf("  HFSR VECTTBL\r\n");
  for (volatile uint32_t d = 0; d < 300000; d++) { __NOP(); }
  while (1) { }
}
```

For a real stacked-PC dump the handler itself must be naked, e.g.
replace the whole generated `HardFault_Handler` with

```c
__attribute__((naked)) void HardFault_Handler(void)
{
  __ASM volatile ("tst lr, #4       \n"
                  "ite eq           \n"
                  "mrseq r0, msp    \n"
                  "mrsne r0, psp    \n"
                  "b DBG_FaultReportC \n"); /* sf[6]=PC sf[5]=LR sf[7]=xPSR */
}
```

but code regeneration rewrites the function shell, so that variant has
to be re-pasted after every regen; the CFSR decode above is permanent.
