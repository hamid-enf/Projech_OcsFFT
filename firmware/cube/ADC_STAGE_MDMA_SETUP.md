# ADC stage-copy MDMA offload (R283)

> **Safety notice — historical mapping below is not valid for this project.**
> The project owner has reserved MDMA Channel0 for SDRAM/streaming. Do not
> reconfigure it, use it for ADC staging, or follow the Channel0/1/2 mapping
> and enablement steps below. The current optional ENF implementation still
> defaults to those handles when `ENF_ADC_STAGE_USE_MDMA` is defined; therefore
> leave that option disabled on this project until its ENF integration has
> been revised and exclusive ownership of other channels verified. Channel1–3
> must not be assumed free either. This notice changes no Cube configuration,
> existing Channel0 ownership, or firmware behavior.
>
> The remainder is retained as historical implementation detail, **not an
> actionable configuration recipe** for the owner's current hardware.

This is the CubeMX checklist for the optional asynchronous path implemented in
`firmware/enf/enf_stm32_port.c`. It offloads the copy:

`DMA1 D2-SRAM ring -> MDMA -> FMC SDRAM stage ring`

The ADC timer, ADC conversion, DMA1 circular ring, stream protocol and SDRAM
layout do not change. The existing CPU `memcpy` path remains the fallback.
The MDMA path is **not enabled at compile time** until the CubeMX handles and
IRQ plumbing below exist.

## 1. Add three software-request MDMA channels

The current tracked `.ioc` has MDMA enabled but only one software-request
channel (Channel0), configured for 32-bit transfers. Add Channel1 and
Channel2 in CubeMX so each ADC engine has an independent MDMA channel:

| ADC engine | MDMA channel | Default generated handle expected by ENF |
|---|---|---|
| CH1 / ADC3 | MDMA Channel0 | `hmdma_mdma_channel0_sw_0` |
| CH2 / ADC2 | MDMA Channel1 | `hmdma_mdma_channel1_sw_0` |
| CH3 / ADC1 | MDMA Channel2 | `hmdma_mdma_channel2_sw_0` |

These are CubeMX-generated C handle names, not hard-coded peripheral
register addresses. Check the actual generated `mdma.h` after code
generation. If your CubeMX version uses different names, override
`ENF_ADC_MDMA_HANDLE_CH1`, `ENF_ADC_MDMA_HANDLE_CH2`, and
`ENF_ADC_MDMA_HANDLE_CH3` in the compiler definitions with those exact
symbols.

Configure each of the three channels as follows:

| CubeMX field | Setting |
|---|---|
| Request | Software |
| Transfer trigger mode | Block transfer |
| Channel priority | High |
| Endianness | Preserve little-endian |
| Source increment | Halfword |
| Destination increment | Halfword |
| Source data size | Halfword (16-bit) |
| Destination data size | Halfword (16-bit) |
| Data alignment | Right / no packing |
| Buffer transfer length | 32 bytes |
| Source burst | 4 beats (baseline) |
| Destination burst | 4 beats (baseline) |
| Source/destination block address offsets | 0 |
| Source/destination addresses | 0 (ENF supplies each live address) |
| Block data length / block count | 0 (ENF supplies them per transfer) |
| Mask address / mask data | 0 |

Why 16-bit with no packing: each ADC result is a 16-bit halfword and the
stage buffer stores the same halfword representation. The path must preserve
all bits; do not enable byte packing, sign extension or conversion.

Why 4-beat burst first: this gives the first hardware test a modest burst
length while the two memory ports and SDRAM timing are being measured. Once
the data path is proven, compare 4-, 8- and 16-beat source/destination bursts
using the same deterministic test. Do not jump straight to the largest burst:
bus contention with ETH, ADC DMA and the CM7 is part of the measurement.

The `.ioc` currently stores `MDMA_LINEAR_LIST` for the list-mode selector.
Do not select a circular linked list and do not create linked-list nodes for
this feature. ENF submits independent run-time blocks with
`HAL_MDMA_Start_IT`; it does not run a repeating linked-list program.
Keep the transfer trigger at **Block transfer**.

## 2. IRQ and initialization order

- Keep the global `MDMA_IRQn` enabled.
- Set the MDMA IRQ preemption priority to 2 (priority grouping 4), below the
  current priority-0 ADC DMA/ETH interrupts. The completion handler only
  chains a second segment and publishes a completion flag; it must not delay
  the ADC DMA interrupt.
- After generating code, inspect `MDMA_IRQHandler()` in
  `Core/Src/stm32h7xx_it.c`. It must call `HAL_MDMA_IRQHandler()` for all
  three generated ENF handles, not just Channel0.
- `MX_MDMA_Init()` must run before `ENF_STM32_Init()`. The tracked CubeMX
  function order already places MDMA initialization before the application
  initialization. Keep FMC/SDRAM initialization before the first ADC START.

No ADC pin, ADC sampling time, timer, DMA1 stream, FMC clock, SDRAM timing,
MPU region, PCB routing or jumper change is required for this offload.

## 3. Enable the guarded firmware path

Only after the three generated handles and their IRQ calls exist, add this
compiler definition to the ENF firmware target:

```text
ENF_ADC_STAGE_USE_MDMA
```

Do not add it to the host test target. With the symbol absent, the code uses
the original synchronous CPU-copy path and has no dependency on `mdma.h`.
With it present, ENF checks all three handles and the critical run-time
configuration (software request, block-transfer mode, High/Very High
priority, 16-bit incrementing source/destination, preserved endianness,
right-aligned data, supported burst sizes and a buffer length large enough
for both bursts) at initialization. If any check fails, it prints an
MDMA-unavailable diagnostic
and retains the CPU fallback.

The implementation transfers cache-line-aligned bulk spans asynchronously.
A short unaligned prefix and tail stay on the CPU. The destination cache lines
are cleaned/invalidated before MDMA writes and invalidated after completion.
The per-channel sample cursor is not published to the acquisition core until
the complete staging transfer has finished. STOP waits for outstanding jobs
before tearing down the ADC DMA source.

MDMA is deliberately bypassed for spans smaller than 256 samples, larger than
half the 16,384-sample ADC ring, or with less than 1 ms of source-overwrite
margin. At completion it must finish within half the measured remaining
source-margin window and no DMA-ring transfer-complete event may have occurred.
If these checks fail, the whole submitted span is marked unavailable, the
host's loss accounting is advanced, and subsequent copies return to CPU
`memcpy` for that Run. A new START can revalidate and rearm after a purely
conservative TC/margin guard, once all old jobs are idle; HAL errors, start
failures and STOP aborts are not automatically rearmed. These are conservative
data-integrity guards, not throughput thresholds to relax before bench evidence.
`MDMA_GUARD_TC` samples the TC counter at reap, so a TC after transfer
completion can still trip it; its count is not a count of proven overwrites.
START-time `MDMA_MODE`, `MDMA_CFG_CH1..CH3` and the guard/error event counts in
GET_PROFILE describe configuration/fallback; see their exact bitmask meanings
in `docs/ADC_INTEGRITY_DIAGNOSTIC.md`. If GET_PROFILE is missing or profiler is
disabled these rows are unavailable, not proof of a healthy MDMA path.

## 4. First bench sequence

Do not start the first validation at the highest rate. Keep the same input
signal, 8-bit RAW mode, two channels, shared sample clock and front-end
settings used for the latest report.

1. Only after completing the setup checks above, flash with the MDMA macro
   enabled. If `ENF_DIAG` is enabled, inspect the boot diagnostic for
   `MDMA ready` versus `CPU memcpy fallback`; also inspect START profile mode
   and config masks. A missing boot line alone establishes nothing.
2. Start at 1.0 MS/s, two channels, and verify the recorded samples and the
   two channel indices remain aligned.
3. Repeat at 1.3, 1.5, 2.0, 2.5 and 3.0 MS/s. Stop each run normally.
4. Compare the new DWT rows `ADC_STAGE_MDMA` and
   `ADC_STAGE_MDMA_CACHE` with the existing `ADC_STAGE_COPY`,
   `ADC_STATUS_POLL`, `ENF_POLL`, and `STREAM_SEND` rows. Also inspect
   `adc_stage_high_water`, `poll_gap_max_us`, `produced/sent/dropped`,
   PC gap/overflow counts and staged-undrained samples.
5. If any sample mismatch, nonzero unexpected drop, DMA error, MDMA error or
   channel skew appears, disable `ENF_ADC_STAGE_USE_MDMA` and return to the
   CPU path. Do not treat a completed file close as proof that the physical
   acquisition tail was delivered; that STOP/tap ordering issue is separate.

## 5. What is deliberately not changed in this round

- No increase to the ADC kernel clock or SYSCLK.
- No reduction of ADC sample time. Shortening the sample time can raise the
  conversion ceiling but also tightens the analog source-impedance/settling
  requirement; it needs a separate signal-integrity and ENOB test.
- No change to ADC DMA1 priority, ring size, cache policy or SDRAM timing.
- No assumption that a 48 MHz DAC update rate proves a 48 MS/s ADC rate.
  DAC update and ADC sample/convert/hold paths have different timing limits.

The MDMA path is an optimization candidate, not yet a board-validated
performance claim. Its first acceptance criterion is bit-exact data with no
additional sample loss; speed comes second.
