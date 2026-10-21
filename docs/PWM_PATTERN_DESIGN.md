# PWM Pattern (variable-duty) — R151 design

Owner order: «الگوریتم‌های استاندارد PWM متغیر ... هر تایمری و هر کانالی که
خروجی PWM داره این قابلیت رو داشته باشه» — clean, useful, and **zero CPU
overhead** while running (DMA-driven, the standing law).

## The mechanism (one law, every capable timer)

A pattern is a table of per-period compare values (CCR counts). The timer's
update event (UEV) raises its DMA request once per period; a DMA stream
copies the next table word into the channel's CCR **preload** register, so
each new duty lands exactly on a period boundary, forever, with no CPU.

- DMA requests (H743, verified in the shipped HAL header):
  TIM1_UP=15, TIM5_UP=59, TIM16_UP=110, TIM17_UP=112.
- **TIM12 has no DMA request in silicon** (TIM12/13/14 on H743) — PB15 gets
  NO pattern, permanently: the only alternative was a per-period interrupt
  engine and the owner declined it («تا جایی ممکنه نمی‌خوام اینتراپت درست
  کنم», 2026-10-21). Its descriptor pattern flag (bit4) stays 0, the UI
  greys the control with the reason, and PB15 remains static / Live-fader
  duty only. Not a postponed feature — a closed decision.
- One UP request feeds one stream → **at most one patterned channel per
  timer** this round (a second pattern apply on the same timer stops the
  first, last-wins like PSC/ARR). TIM1's 3-channel synchronous patterns
  (three-phase) ride the DMA-burst (DMAR) round next; the generator for it
  ships with that round, not before (no dead code).
- Pool: DMA2_Stream0..3 (Cube today uses DMA1_Stream0..5 only, so this is
  collision-free; the port enables the DMA2 clock itself — H743 has no
  separate DMAMUX clock-enable bit, the mux rides the DMA clock domain).
  Buffers ride the DAC AWG idiom: static, 32-byte aligned, D-cache cleaned
  over the used span at apply.

### The rotation law (why the DMA buffer is rotated by two)

At apply: active CCR = T[0] (written directly, preload still off), then
OCxPE on, preload poked with T[1], DMA buffer = T[(i+2) mod N]. Each UEV:
preload→active and the DMA beat refills preload with the next word. The pin
therefore emits T[0], T[1], T[2], … exactly, no duplicated first value.
N=1 degenerates to a static apply (no DMA claimed). Mirror-proven for
N=2, 3, 5, 256 before any C existed.

## Wire (mirrors the SET_DAC / SET_DAC_DATA idiom 1:1)

- `SET_PWM_PATTERN 0x1A` (TLV): OUTPUT 0x38, ENABLE 0x39 (0 = stop),
  PSC 0x3A, ARR 0x3B, DTG 0x3D, INVERT 0x3E, **PAT_POINTS 0x3F u16 1..1024**.
  A RUN stores the plan (received=0); a running old table keeps running
  until the new one completes (the DAC law). Refusals: output ≥ table,
  output without the pattern flag, points out of range, ARR < 1, ARR
  beyond a 16-bit timer (same laws as SET_PWM).
- `SET_PWM_PATTERN_DATA 0x1B` (binary chunk): `[output u8][0x00]
  [count u16 LE][count × u32 LE CCR]` — the frame IS its count. Each word
  must be ≤ ARR+1 of the configured plan or the chunk is refused
  (ST_PARAM); unconfigured → ST_ORDER; overfill → ST_PARAM. At
  received == points the port applies atomically.
- Echo (both commands): E_OUTPUT 0x47, E_PSC 0x48, E_ARR 0x49,
  E_PAT_POINTS 0x4E u16, E_PAT_RECEIVED 0x4F u16, **E_PAT_SUM 0x50 u32**
  (FNV-1a over the uploaded LE byte stream — the host verifies content,
  not just counts), E_PAT_RUNNING 0x51 u8.
- Caps: ENF_HW_CAPS bit7 (`pattern_pwm`, reserved in R148) turns on →
  **0x19F**. Descriptor: flag bit4 set on every output except TIM12's.

## Ownership law (a channel has exactly one driver)

static SET_PWM on a patterned (timer,channel) stops the pattern first;
a completing pattern clears static-running on its (timer,channel) siblings
(their pins follow the pattern or park by their own next command — echoes
never claim a stale static duty); Stop anywhere parks by the R148 law.

## Host generators (`PwmPatterns`, pure Core)

`Generate(kind, points, minDuty, maxDuty, param) -> duty[points] in [0,1]`

- Sine (unipolar SPWM): min + (max-min)·(1−cos)/2 over one cycle.
- Triangle, SawUp, SawDown: the piecewise ramps between min and max.
- PulseTrain: `param` = pulses per table at max, min between.
- Breathe: sine² (the LED "breathing" curve — slow attack/decay).
- Stairs: `param` = number of steps min→max.

Duties map to CCR through `PwmClockSolver.CcrForDuty` (one law, N-mirror
included). The rack previews exactly what would be uploaded.

## Bench notes

No CubeMX change needed (DMA2 streams 0..3 are free in the shipped .ioc;
TIM12's pattern row stays greyed — by the owner's closed decision, not a pending phase).
