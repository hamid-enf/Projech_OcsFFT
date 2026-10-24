# R174.12 — Real-Silicon STM32H743 Logic Analyzer Bench Fix & Hardware/Software Max-Performance (`0.1.289` / `R282.289`)

## 1. Physical Bench Findings Addressed
On physical bench testing of all Logic Analyzer pins on the `STM32H743IIT6` board (`firmware/cube/projeh_ocs_fft.ioc`, `ENF_TIM_CLK = 240 MHz`, `FMC SDRAM = 90 MHz`), five concrete issues were reported:
1. **`PH10` falsely listed as a Logic Analyzer input (`D2`):** In `projeh_ocs_fft.ioc`, `PH10` is `S_TIM5_CH1` (Timer 5 Channel 1 PWM output). Treating `PH10` as an LA input both injected a phantom channel into Port H and overwrote `GPIOH->MODER` bits `21:20` to `INPUT`, killing `TIM5_CH1` output on every LA arm!
2. **Port D (`PD2..PD7`) completely dead (all zeros):** All 6 Port D pins failed to capture transitions on silicon.
3. **PWM capture timing / duty distortion & rate control:** Sample rates lacked exact `TIM4` integer-divisor quantization visibility and lacked the `OscilloscopeWindow`-style dual-selector + dual-slider control with an honest `10 kS/s` floor and clean hardware ceiling gate.
4. **Left-rail Port H vs Port D identification:** The waveform rail did not distinguish which 7 pins sit on Port H and which 6 pins sit on Port D (two separate DMA streams with potential ~1–2 bus-cycle inter-port skew).
5. **Hardware + Software `Max Performance` mode:** Enabling `Max Performance` previously only marked two UI windows in software without stopping competing STM32H7 DMA/SDRAM engines (`ADC`, `DAC` + boot `20 kHz` `DMA1` test tones, `PWM Pattern` `DMA2`+`SDRAM`, and `ArbWaveEditor`).

---

## 2. Root Causes & Silicon-Verified Fixes

### A. True 13-Pin Map (`D0..D12`) & Non-Destructive GPIO Init
- **Port H (`7` pins, `D0..D6`):** `PH8, PH9, PH11, PH12, PH13, PH14, PH15` (`PH10` skipped).
  - 2-bit register mask (`MODER`, `PUPDR`, `OSPEEDR`): `0xFFCF0000u` (bits `21:20` untouched so `PH10 = TIM5_CH1` keeps its AF mode!).
  - `PackWord` low 7 bits: `((port_h >> 8) & 0x03u) | (((port_h >> 11) & 0x1Fu) << 2)`.
- **Port D (`6` pins, `D7..D12`):** `PD2, PD3, PD4, PD5, PD6, PD7` (`PD0, PD1, PD8..PD10, PD14, PD15` are `FMC_D*` SDRAM lines and untouched).
  - 2-bit register mask (`MODER`, `PUPDR`, `OSPEEDR`): `0x0000FFF0u` (previously `enf_stm32_port.c` used `0xFC00u` on 2-bit registers, touching only `PD5..PD7`!).
  - `PackWord` bits `7..12`: `((port_d >> 2) & 0x3Fu) << 7`.
- `ENF_LOGIC_GROUP_LANES` updated from `14` to **`13`** across `enf.h`, `enf_logic.c`, `LogicLaws.cs`, `LogicAnalyzerWindow`, self-tests, and Python mirrors.

### B. Three Independent Bugs Behind Dead Port D (`GPIOD`) — All Fixed
1. **`la_disarm()` wiped `la_dma_d_on` before host readback (`enf_stm32_port.c`):** `logic_stop()` called `la_disarm()` which set `la_dma_d_on = 0u`; when the host immediately called `ReadLogicBlock()`, `la_port_read_sample()` checked `la_dma_d_on ? la_buf_d()[idx] : 0u`, returning **`0` for every Port D sample on every capture**! Fixed by latching `la_captured_d` across `la_disarm()` until the next `logic_start()`.
2. **`DMAMUX1` shared trigger line collision:** Both `DMA2_Stream4` (Port H) and `DMA2_Stream5` (Port D) were wired to `DMA_REQUEST_TIM4_UP`. Separated onto simultaneous events of the same `TIM4` counter: Stream H uses `DMA_REQUEST_TIM4_UP` (`TIM_DIER_UDE`), Stream D uses `DMA_REQUEST_TIM4_CH1` (`TIM_DIER_CC1DE` with `TIM4->CCR1 = 0u`).
3. **2-bit GPIO register mask + Cortex-M7 D-Cache & SDRAM FIFO bursts:** Fixed `GPIOD` 2-bit mask to `0x0000FFF0u`, upgraded both LA DMA streams to `DMA_FIFOMODE_ENABLE` (`HALF_FULL`, `MBURST_INC4`, `PBURST_SINGLE`, `VERY_HIGH`), and added 32-byte-aligned `SCB_InvalidateDCache_by_Addr` both before `HAL_DMA_Start` and before CPU readback.

### C. `240 MHz` `TIM4` Clock-Truth Solver & Oscilloscope-Style Dual-Selector + Dual-Slider Control
- Implemented bit-identical `enf_logic_solve_tim()` (C) and `LogicLaws.SolveTimerRate()` (C#) over `240,000,000 Hz`:
  - `PSC = 0` for all rates `>= 3,663 Hz` (finest 1-tick `4.167 ns` period resolution).
  - **`0.000%` rate error** on every preset (`1k, 10k, 20k, 50k, 100k, 200k, 500k, 1M, 2M, 5M, 10M, 20M`).
  - Arbitrary rates snap transparently to the exact `TIM4` hardware frequency (`SET_LOGIC` echoes quantized `actual_hz`, and `CaptureFromBoard` stamps `captured.ActualRateHz` onto `LogicCapture.SampleRateHz` so PWM duty/frequency math is cycle-exact).
- Added Row 3 in `LogicAnalyzerWindow.xaml` with **2 selectors + 2 sliders** matching `OscilloscopeWindow`:
  - `RateCombo` (12 presets) + `RateBox` (exact numeric Hz) + `RateDecadeSlider` (`10 kS/s .. 10 MS/s` decades) + `RateMantissaSlider` (`×1.0 .. ×9.9`) + `RateDialVerdict`.
  - Board capture enforces `[10 kS/s .. 10 MS/s]` in normal mode and **`[10 kS/s .. 20 MS/s]`** in `Max Performance` mode; dragging sliders above the active ceiling displays a clear warning and blocks `Capture` / `Live` from starting an unstable run.

### D. Left-Rail Port H (`7` Pins) vs Port D (`6` Pins) Badges
- `DigitalLaneChart` rail widened cleanly in `LogicAnalyzerWindow` (`134 px`) and displays distinct color-coded **`H · PHx`** (`D0..D6`, blue) vs **`D · PDx`** (`D7..D12`, amber) badges with tooltips explaining two-DMA-stream inter-port timing skew.

### E. Hardware + Software `Max Performance` Mode (`ENF_CMD_LOGIC_MAXPERF = 0x20`)
- **Hardware overhead analysis on STM32H743:**
  - **Real overhead (quiesced in HW & SW):** `ADC` scope engine (`DMA` + `RAM_D1`/USB traffic), `PWM Pattern` engine (`DMA2` pool + `SDRAM` reads competing directly with LA `DMA2` SDRAM writes!), `DAC/AWG` (`DMA1` + bus traffic), and **`ENF_DAC_TestTones_Stop()`** (which runs two continuous `2.56 MS/s` `DMA1` circular streams from boot!).
  - **Zero overhead (untouched):** Static hardware PWM timers (`TIMx->CCR` runs autonomously in peripheral silicon with zero DMA/bus load) and file-only `CAN Analyzer`.
- Added wire command `ENF_CMD_LOGIC_MAXPERF (0x20)` + `ENF_TAG_LOGIC_MAXPERF (0x58)`: enabling `Max Performance` quiesces all competing hardware engines on the board, holds `Oscilloscope`, `DigitalScope`, and `ArbEditor` in software (including direct `SendToBoard`/`OnSyncDac` guards in `ArbWaveEditorWindow`), and unlocks the **`20 MS/s`** (`240 MHz / 12`) ceiling (`80 MB/s` clean SDRAM burst bandwidth `< 50%` of `180 MB/s` 90 MHz FMC theoretical peak). Unticking or closing `LogicAnalyzerWindow` releases both hardware and software holds.
