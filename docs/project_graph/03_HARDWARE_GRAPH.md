<!-- GENERATED FILE - DO NOT EDIT BY HAND.
     Produced by tools/build_project_graph.py (v1.0.0).
     Regenerate:  python3 tools/build_project_graph.py
     The battery check `check_r708_project_graph_fresh` fails if this
     file stops matching the tree. Edit the generator, not the output. -->

# Hardware Graph

The board as the repository describes it. Everything here is extracted
from `firmware/cube/projeh_ocs_fft.ioc` and the linker scripts - not from
memory, and not from a datasheet.

## 1. The part

| Field | Value |
|---|---|
| Part | STM32H743IITx |
| Family | STM32H7 |
| Cube project | firmware/cube/projeh_ocs_fft.ioc |
| Peripherals configured | 26 |
| Pins assigned | 78 |

## 2. Clock tree

Cube reports a frequency for every peripheral domain whether or not
the peripheral is enabled. These are the ones this design uses:

| Domain | Frequency | Why it matters here |
|---|---:|---|
| CpuClock | 480 MHz | Cortex-M7 core |
| AXIClock | 240 MHz | AXI / D1 bus matrix |
| AHB12 | 240 MHz | DMA1 / DMA2 reach the peripherals on this |
| APB1 | 120 MHz | TIM2-TIM7, TIM12-TIM14 |
| APB2 | 120 MHz | TIM1, TIM8, TIM15-TIM17, USART1 |
| Tim1Output | 240 MHz | APB2 timer clock - LA / PWM divisors |
| Tim2Output | 240 MHz | APB1 timer clock - LA / PWM divisors |
| ADC | 36 MHz | analog front end |
| FMC | 180 MHz | external SDRAM |

**The timer output clock is the number every Logic Analyzer divisor is
solved against.** The host carries its own copy of it as
`LogicLaws.TimerClockHz`; see the cross-check table in
`04_INTERFACES_AND_FORMATS.md`, which compares the two.

<details><summary>All 63 domains Cube reports</summary>

| Domain | Frequency |
|---|---:|
| VCO1Output | 960 MHz |
| Cortex | 480 MHz |
| CpuClock | 480 MHz |
| D1CPRE | 480 MHz |
| DFSDMACLk | 480 MHz |
| DIVP1 | 480 MHz |
| DIVQ1 | 480 MHz |
| DIVR1 | 480 MHz |
| FDCAN | 480 MHz |
| MCO2Pin | 480 MHz |
| SAI1 | 480 MHz |
| SAI23 | 480 MHz |
| SAI4A | 480 MHz |
| SAI4B | 480 MHz |
| SDMMC | 480 MHz |
| SPDIFRX | 480 MHz |
| SPI123 | 480 MHz |
| USB | 480 MHz |
| VCO2Output | 360 MHz |
| AHB12 | 240 MHz |
| AHB4 | 240 MHz |
| AXIClock | 240 MHz |
| HCLK | 240 MHz |
| HCLK3Clock | 240 MHz |
| HRTIM | 240 MHz |
| QSPI | 240 MHz |
| Tim1Output | 240 MHz |
| Tim2Output | 240 MHz |
| DIVQ2 | 180 MHz |
| DIVR2 | 180 MHz |
| FMC | 180 MHz |
| APB1 | 120 MHz |
| APB2 | 120 MHz |
| APB3 | 120 MHz |
| APB4 | 120 MHz |
| DFSDM | 120 MHz |
| I2C123 | 120 MHz |
| I2C4 | 120 MHz |
| LPTIM1 | 120 MHz |
| LPTIM2 | 120 MHz |
| LPTIM345 | 120 MHz |
| LPUART1 | 120 MHz |
| SPI45 | 120 MHz |
| SPI6 | 120 MHz |
| SWPMI1 | 120 MHz |
| USART16 | 120 MHz |
| USART234578 | 120 MHz |
| VCO3Output | 100781250 Hz |
| CKPER | 64 MHz |
| MCO1Pin | 64 MHz |
| Trace | 64 MHz |
| DIVP3 | 50390625 Hz |
| DIVQ3 | 50390625 Hz |
| DIVR3 | 50390625 Hz |
| LTDC | 50390625 Hz |
| RNG | 48 MHz |
| ADC | 36 MHz |
| DIVP2 | 36 MHz |
| VCOInput1 | 5 MHz |
| VCOInput2 | 5 MHz |
| VCOInput3 | 781250 Hz |
| CEC | 32 kHz |
| RTC | 32 kHz |

</details>

## 3. Memory map

| Region | Attributes | Origin | Length | Declared in |
|---|---|---|---|---|
| FLASH | rx | 0x08000000 | 2048K | firmware/enf/STM32H743IITX_FLASH_ENF_READY.ld |
| DTCMRAM | xrw | 0x20000000 | 128K | firmware/enf/STM32H743IITX_FLASH_ENF_READY.ld |
| RAM_D1 | xrw | 0x24000000 | 512K | firmware/enf/STM32H743IITX_FLASH_ENF_READY.ld |
| RAM_D2 | xrw | 0x30000000 | 24K | firmware/enf/STM32H743IITX_FLASH_ENF_READY.ld |
| RAM_D2_LWIP | xrw | 0x30006000 | 16K | firmware/enf/STM32H743IITX_FLASH_ENF_READY.ld |
| RAM_D2_DMA | xrw | 0x3000A000 | 8K | firmware/enf/STM32H743IITX_FLASH_ENF_READY.ld |
| RAM_D2_ADC | xrw | 0x3000C000 | 96K | firmware/enf/STM32H743IITX_FLASH_ENF_READY.ld |
| RAM_D2_LA | xrw | 0x30024000 | 144K | firmware/enf/STM32H743IITX_FLASH_ENF_READY.ld |
| RAM_D3 | xrw | 0x38000000 | 64K | firmware/enf/STM32H743IITX_FLASH_ENF_READY.ld |
| ITCMRAM | xrw | 0x00000000 | 64K | firmware/enf/STM32H743IITX_FLASH_ENF_READY.ld |
| SDRAM | xrw | 0xC0000000 | 32768K | firmware/enf/STM32H743IITX_FLASH_ENF_READY.ld |
| FLASH | rx | 0x08000000 | 2048K | firmware/enf/reference/LinkerScript_H743_owner.ld |
| DTCMRAM | xrw | 0x20000000 | 128K | firmware/enf/reference/LinkerScript_H743_owner.ld |
| RAM_D1 | xrw | 0x24000000 | 512K | firmware/enf/reference/LinkerScript_H743_owner.ld |
| RAM_D2 | xrw | 0x30000000 | 288K | firmware/enf/reference/LinkerScript_H743_owner.ld |
| RAM_D3 | xrw | 0x38000000 | 64K | firmware/enf/reference/LinkerScript_H743_owner.ld |
| ITCMRAM | xrw | 0x00000000 | 64K | firmware/enf/reference/LinkerScript_H743_owner.ld |
| SDRAM | xrw | 0xC0000000 | 32768K | firmware/enf/reference/LinkerScript_H743_owner.ld |

Paste-in linker fragments this repository owns (it never edits your Cube files):

- `firmware/enf/STM32H743IITX_FLASH_ENF_READY.ld`
- `firmware/enf/enf_dtcm.ld`
- `firmware/enf/enf_itcm.ld`
- `firmware/enf/enf_ram_d2_la.ld`
- `firmware/enf/enf_ram_d3.ld`
- `firmware/enf/enf_sdram.ld`
- `libs/FFT_lib/platform/ffta_memory_sections.ld`

## 4. Peripherals configured in Cube

`ADC1`, `ADC2`, `ADC3`, `CORTEX_M7`, `CRC`, `DAC1`, `DMA`, `ETH`, `FMC`, `LWIP`, `MDMA`, `MEMORYMAP`, `NVIC`, `RCC`, `SYS`, `TIM1`, `TIM12`, `TIM16`, `TIM17`, `TIM2`, `TIM3`, `TIM4`, `TIM5`, `TIM6`, `TIM8`, `USART1`

## 5. Pin map

78 pins carry an assigned signal.

| Family | Pins | Which |
|---|---:|---|
| FMC | 39 | PC0 PC2_C PC3_C PD0 PD1 PD10 PD14 PD15 PD8 PD9 PE0 PE1 PE10 PE11 PE12 PE13 PE14 PE15 PE7 PE8 PE9 PF0 PF1 PF11 PF12 PF13 PF14 PF15 PF2 PF3 PF4 PF5 PG0 PG1 PG15 PG2 PG4 PG5 PG8 |
| GPIO | 15 | PB0 PB10 PD2 PD3 PD4 PD5 PD6 PD7 PH11 PH12 PH13 PH14 PH15 PH8 PH9 |
| ETH | 9 | PA1 PA2 PA7 PB11 PC1 PC4 PC5 PG13 PG14 |
| TIM | 8 | PA8 PB1 PB14 PB15 PB7 PB8 PB9 PH10 |
| SharedAnalog | 3 | PA3 PA6 PF7 |
| COMP | 2 | PA4 PA5 |
| USART | 2 | PA10 PA9 |

### Full assignment

| Pin | Signal | Label |
|---|---|---|
| PA1 | ETH_REF_CLK |  |
| PA2 | ETH_MDIO |  |
| PA3 | SharedAnalog_PA3 |  |
| PA4 | COMP_DAC11_group |  |
| PA5 | COMP_DAC12_group |  |
| PA6 | SharedAnalog_PA6 |  |
| PA7 | ETH_CRS_DV |  |
| PA8 | S_TIM1_CH1 |  |
| PA9 | USART1_TX |  |
| PA10 | USART1_RX |  |
| PB0 | GPIO_Output | led |
| PB1 | TIM1_CH3N |  |
| PB7 | TIM17_CH1N |  |
| PB8 | S_TIM16_CH1 |  |
| PB9 | S_TIM17_CH1 |  |
| PB10 | GPIO_Output | ETH_RST |
| PB11 | ETH_TX_EN |  |
| PB14 | TIM1_CH2N |  |
| PB15 | S_TIM12_CH2 |  |
| PC0 | FMC_SDNWE |  |
| PC1 | ETH_MDC |  |
| PC2_C | FMC_SDNE0 |  |
| PC3_C | FMC_SDCKE0 |  |
| PC4 | ETH_RXD0 |  |
| PC5 | ETH_RXD1 |  |
| PD0 | FMC_D2_DA2 |  |
| PD1 | FMC_D3_DA3 |  |
| PD2 | GPIO_Input |  |
| PD3 | GPIO_Input |  |
| PD4 | GPIO_Input |  |
| PD5 | GPIO_Input |  |
| PD6 | GPIO_Input |  |
| PD7 | GPIO_Input |  |
| PD8 | FMC_D13_DA13 |  |
| PD9 | FMC_D14_DA14 |  |
| PD10 | FMC_D15_DA15 |  |
| PD14 | FMC_D0_DA0 |  |
| PD15 | FMC_D1_DA1 |  |
| PE0 | FMC_NBL0 |  |
| PE1 | FMC_NBL1 |  |
| PE7 | FMC_D4_DA4 |  |
| PE8 | FMC_D5_DA5 |  |
| PE9 | FMC_D6_DA6 |  |
| PE10 | FMC_D7_DA7 |  |
| PE11 | FMC_D8_DA8 |  |
| PE12 | FMC_D9_DA9 |  |
| PE13 | FMC_D10_DA10 |  |
| PE14 | FMC_D11_DA11 |  |
| PE15 | FMC_D12_DA12 |  |
| PF0 | FMC_A0 |  |
| PF1 | FMC_A1 |  |
| PF2 | FMC_A2 |  |
| PF3 | FMC_A3 |  |
| PF4 | FMC_A4 |  |
| PF5 | FMC_A5 |  |
| PF7 | SharedAnalog_PF7 |  |
| PF11 | FMC_SDNRAS |  |
| PF12 | FMC_A6 |  |
| PF13 | FMC_A7 |  |
| PF14 | FMC_A8 |  |
| PF15 | FMC_A9 |  |
| PG0 | FMC_A10 |  |
| PG1 | FMC_A11 |  |
| PG2 | FMC_A12 |  |
| PG4 | FMC_A14_BA0 |  |
| PG5 | FMC_A15_BA1 |  |
| PG8 | FMC_SDCLK |  |
| PG13 | ETH_TXD0 |  |
| PG14 | ETH_TXD1 |  |
| PG15 | FMC_SDNCAS |  |
| PH8 | GPIO_Input |  |
| PH9 | GPIO_Input |  |
| PH10 | S_TIM5_CH1 |  |
| PH11 | GPIO_Input |  |
| PH12 | GPIO_Input |  |
| PH13 | GPIO_Input |  |
| PH14 | GPIO_Input |  |
| PH15 | GPIO_Input |  |
