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

---

# R152 — the room, the independence, the protocols

His R151 bench verdicts, answered here (2026-10-21):

> «ران پترن و استوپش وابسته است به اینکه اسکوپ روشن باشه یا نه — خیلی
> مسخره است» · «المان‌ها رو خطی چیدی، به هم ریخته» · «پترن‌ها روی چارت
> درست چاپ نمی‌شن» · «اسلایدر باید بزرگ‌تر بشه» · «پترن دلخواه می‌خوام —
> تا چه حافظه‌ای در دسترسه؟» · «پنل پترن اوت کاربردش چیه؟»

## 1. The outputs no longer ride the scope

The R148/R151 rack read `ScopeTapHub.LiveBoard`, which the scope
published at run start and **cleared at teardown** — so driving a pin
required an acquiring oscilloscope, and stopping the scope killed the
control path. Backwards, and he said so.

Physics has not changed: the command plane is ONE serial port and ONE
UDP listener; two EnfDevice instances cannot exist. What changed is
the **owner**:

* `Services/BoardSession.cs` holds the app's single device for the
  app's whole life. `EnsureOpen(link)` is idempotent, rebuilds only on
  an endpoint change while nothing is streaming, and publishes the
  handle to `ScopeTapHub.LiveBoard` (so the FFT parity panel and the
  wire console keep the meaning they always had: "a board the app can
  talk to right now").
* The scope **borrows** it: run start calls `EnsureOpen`; teardown
  stops the STREAM and returns the device — no `Close`, no `Dispose`.
* `App.OnExit` performs the one close (`BoardSession.Shutdown`), after
  the teardown drain, so the blind-STOP-before-exit law still holds.
* The Digital Output window **opens the connection itself**
  (`EnsureBoardAsync`, on a worker — the handshake blocks) and its
  Refresh button connects when nothing is open.

Acceptance: with the scope stopped, closed, or never opened, Apply /
Run pattern / Stop on the rack still reach the board.

## 2. The rack is cards, not a line

Each output is one bordered card:

```
[✓] PA8 · TIM1 CH1    [50] %   [Inv]              [Apply]
     [✓] Live  [================ fader ================] %
     Pattern: [ Sine v ]                      (full-width picker)
     Points [64]      Min % [0]
     Max %   [100]    Cycles n [4]              (labels per shape)
     [ Run pattern ]                            (full-width)
     readout ...
```

* The fader gets its own line and stretches with the panel (the R150
  fixed 170 px was his "too small").
* The four pattern numbers are labeled PAIRS; the n box renames itself
  per shape (Cycles / Pulses / Steps / Gamma / Beats / Steep / Seed /
  Idle bits), and says "n unused" honestly where a shape ignores it.
* The two text-driven kinds reveal exactly one text box under the
  numbers.

## 3. The chart prints the pattern

Two root causes, both fixed:

1. **The window was too short.** The preview's span was
   `anchorPeriod × PreviewPeriods` (2 by default) — a 64-point
   Breathe showed ~2 points, which reads as a nearly flat line. The
   span now extends to the longest designed loop
   (`Divider × Points`), and the sample budget is adaptive
   (≈32 samples per fastest carrier period in view, clamped
   4096…131072) instead of a fixed 4096.
2. **Unticked rows previewed as a flat idle level** — designing a
   pattern on an unticked row looked identical to a broken pattern.
   The preview is now a DESIGN drawing: an unticked row still shows
   its waveform and its lane badge carries `· off` (the wire is what
   parks, not the ink).

## 4. The table grows to 4096 — and what that costs

`ENF_PAT_MAX_POINTS` 1024 → **4096** (his "make the room bigger").

| what | number |
|---|---|
| board static pool | 4 slots × 4096 × 4 B = **64 KiB** (D1 bss) |
| wire framing | unchanged: `[output][0][count u16][words]`, count ≤ 255 words |
| upload frames for a max table | `ceil(4096/255)` = **17** |
| u16 fields | `points` / `received` already cover 4096; DMA NDTR is 16-bit |
| still free | the H7's 512 KiB D1 + 288 KiB D2 + AXI SRAM — the pattern pool is the only large static |

**Memory answer for custom patterns** (his direct question): the
table lives in the board's internal SRAM, not in the 32 MB SDRAM —
a table is 4 B per point, so 4096 points = 16 KiB per channel. The
SDRAM is still entirely unused (0 bytes) and is the home for a
future "deep record" feature, not for pattern tables (SDRAM through
the FMC is slow for a per-period DMA fetch; internal SRAM is the
right home).

## 5. The shape library widens

| kind | formula | n |
|---|---|---|
| Sine | `0.5−0.5·cos(2π·n·i/N)` | cycles per loop |
| Triangle / Saw up / Saw down | linear | — |
| Pulse train | `frac(i·n/N) < 0.5` | pulses |
| Breathe | `sin²(πi/N)` | — |
| Stairs | `floor(i·n/N)/(n−1)` | steps |
| **Gamma sine** | `sine^(n/10)` | gamma ×10 (22 = γ2.2) |
| **Heartbeat** | max of two raised-cosine thumps | beats |
| **Exponential** | `(e^(k·x)−1)/(e^k−1)`, `k=n/4` | steepness |
| **Random** | xorshift32 seeded by n | seed |

All ride the same `Generate` → `CcrTable` → `SET_PWM_PATTERN` path;
the mirror is the oracle.

## 6. The custom pattern — the mechanism, and the protocols

**Formula kind** (`Core/Signals/PatternFormula.cs`): a recursive-
descent parser + AST over `x` (loop phase 0..<1), `u` (ramp 0..1 with
exact ends), `i`, `n`, `pi`, `tau`, `e`, with `+ − * / % ^`,
parentheses and `sin cos tan sqrt abs exp log floor ceil round
min max pow`. Each point is clamped to 0..1 (non-finite reads 0),
then stretched through Min %/Max %. Parse errors are named with a
position. Examples that ship as tooltips:

```
0.5+0.5*sin(2*pi*3*x)   three arches per loop
u^2                     quadratic ramp
(i%2)                   a blink table from the index
min(1,3*x)              clipped ramp
abs(2*x-1)              a triangle from the phase
```

**UART kind** (`PwmPatterns.UartDuties`): each character becomes
start(0) + 8 data bits LSB-first + stop(1), idle bits between frames;
played at **carrier = baud** the pin IS a TTL UART transmitter
(8N1, idle high). Escapes `\r \n \t \0 \\` read the way they are
typed. A 342-char message at 2 idle bits refuses with the numbers.

**Why not I²C/SPI/I²S?** The same table engine can carry them, but
the honest limits are physical:

* **UART** — yes, today (duty cells at the baud rate).
* **I²C** — SCL is a clock (fine), but SDA needs a **tri-state**
  open-drain line with a slave's ACK. A push-pull PWM pin can drive
  it as a master only without ACK reading; declaring it "I²C" would
  be a lie. Next phase: a tri-state/open-drain output mode.
* **SPI** — SCLK + MOSI (+CS) are push-pull and timing-driven: the
  pattern engine can emit them, but the carrier must be exactly the
  bit clock and the loop must not restart mid-frame — a dedicated
  frame-builder (not a duty table) is the honest vehicle.
* **I²S** — needs a continuous bit clock at the audio rate and
  word-select edges aligned to a 32-bit frame; doable with the same
  DMA burst family as the three-phase round, not with a per-period
  duty table.

So R152 ships UART for real, and names the rest as phases rather than
selling a half-truth.

## 7. "Pattern Out" — the panel, and the decision

`Views/PatternOutWindow.xaml` is the **R169 digital pattern generator**:
a 16-lane bus / hexagonal table player (Counter, WalkingOne, parse-
hex-words, serial-stream frames) that fed the *simulated* D0..D15
lanes. It is a different instrument from the hardware PWM rack — and
his verdict is that its job belongs **inside** Digital Output.

R152's decision (recorded, not half-done): the panel is **not wired
into the hardware rack**. Its composers (`PatternTable`,
`SerialPattern`) stay as the simulation/authoring library; the hardware
path is the rack's own pattern row, which now carries the same two
capabilities that mattered there — an arbitrary table (**Formula**)
and a serial stream (**UART**). Folding the whole window into the rack
(16-lane bus over 8 pins, chunk-continuous playback) is queued as the
next digital phase, when the three-phase DMA-burst round lands and
the bus can be played as one frame.
