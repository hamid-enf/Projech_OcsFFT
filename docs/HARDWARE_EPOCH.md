# ENF OcsFFT — The Hardware Epoch (STM32H743IIT6)

> **ENF (2026-09-28, the epoch directive):** «خب حالا از اینجا به بعد می‌خام
> سخت‌افزار رو وارد بازی کنم و دیگه به تست‌هامون جامع عمل بپوشانیم» —
> board **STM32H743IIT6** + **32 MB SDRAM**; the first instrument is the
> **OSCILLOSCOPE** (analog acquisition). Ethernet carries the data
> (device→PC), the serial port carries the control (PC→device). The
> architecture is library-centric, cache-aware both ways, and portable to
> the G/F series — and eventually an FPGA.

This document is the architecture record. The byte-exact wire contracts
live in [`HW_PROTOCOLS.md`](HW_PROTOCOLS.md). The phased plan is §8.

---

## 1. THE HONEST NUMBERS FIRST (the budget every decision hangs on)

**The ADC reality (datasheet + RM0433, not hopes):** the H743 carries
**three independent 16-bit SAR ADCs**, each rated **up to 3.6 MS/s**
(fADC 36 MHz in boost mode, ~10 cycles sampling+conversion minimum).

| Configuration | Real aggregate rate | Notes |
|---|---|---|
| 1 ADC, single channel | 3.6 MS/s | the P1 path |
| ADC1+ADC2, HW dual **interleaved** (combined mode) | **7.2 MS/s** | the RM0433 combined mode — hardware-staggered, solid |
| ADC3 added, hand-phased on a second timer | ~10.8 MS/s (experimental) | the H743 has NO triple-interleave combined mode; ADC3 must be phase-offset by software-tuned timer skew — needs calibration, treat as a stretch goal |

**The exact rates (R243 ruling — the timer ladder):** rate =
240 MHz / integer divisor, nearest, backed off under the mode cap:
**3 582 090 Hz** (240/67) single, **7 058 824 Hz** (240/34) dual,
**10 434 783 Hz** (240/23) tri-phased. 3 600 000 is NOT representable
(240/3.6 = 66.67); the echo always reports the representable truth
(HW_PROTOCOLS §3.6).
| ~~"24 MS/s"~~ | — | **does not exist on this chip** — see the correction note below |

**The correction (the honesty law, hardware edition):** ENF's estimate
«احتمالاً نرخ نمونه‌برداری به حدود 24 مگاسمپل می‌رسه» does not hold —
3 × 3.6 = 10.8 MS/s is the physical ceiling, and only 7.2 of it is
hardware-interleaved-clean. The good news: the architecture does not
care (the rates are a config table), and 7.2 MS/s @ 16-bit is already
beyond what the link can carry raw (§2) — the decimation system ENF
asked for is what makes the top rates usable at all.

Per-resolution conversion-cycle differences (8/10/12/14/16-bit) get
pinned from RM0433's table the day the template lands — the design is
resolution-agnostic (a config field, not an assumption). The on-chip
**oversampling engine** (hardware averaging) is how we trade rate for
bits — it maps 1:1 onto our HiRes/Average acquisition philosophy.

**The Ethernet budget (100BASE-TX):**

| Quantity | Value |
|---|---|
| Line rate | 100 Mbit/s |
| Theoretical max UDP goodput | ~95 Mbit/s |
| Realistic sustained on H743 + lwIP (raw API, zero-copy) | 75–90 Mbit/s |
| **Design budget (what we commit to)** | **80 Mbit/s ≈ 10 MB/s** |

| Transfer mode | Payload bytes/sample | @ 7.2 MS/s (16-bit) | Fits the ~80 Mbit/s budget? |
|---|---|---|---|
| RAW 16-bit | 2 | 115.2 Mbit/s | ✗ — fits up to **~5 MS/s** |
| RAW 8-bit | 1 | 57.6 Mbit/s | ✓ |
| MIN-MAX (i16 min + i16 max per K) | 4/K | K=4 → 57.6 · K=8 → 28.8 | ✓ at K≥4 (K=2 IS both samples — 115.2, no gain) |
| AVERAGE of K (i16) | 2/K | K=2 → 57.6 | ✓ |
| RMS of K (i16) | 2/K | K=2 → 57.6 | ✓ |
| SUM of K (i32 — charge/energy) | 4/K | K=4 → 57.6 | ✓ |
| SKIP (every Kth, i16) | 2/K | K=2 → 57.6 | ✓ |
| RECORD mode (capture to SDRAM, download after STOP) | — | (post-stop download) | ✓ **any rate the ADC makes, zero loss** |

**The transfer-mode family (v1.1 — ENF: min-max was one method, not
the method).** All six are first-class, on-device, per-window-of-K
configurations (`transfer_mode` + `decim_k` over the control plane):

| Mode | Preserves | Loses | Made for |
|---|---|---|---|
| RAW | everything | nothing (within budget) | full fidelity ≤5 MS/s; record at any rate |
| MIN-MAX | **every extreme — a 1-sample glitch is never hidden** | shape between extremes | top rates, glitch hunting, the display feed (our R232 PeakDetect) |
| AVERAGE | trend, +noise reduction (HiRes) | peaks | noise floor, slow signals |
| SKIP | periodic shape (band-limited) | everything between kept samples | the cheapest quick view |
| RMS | the power envelope | waveform, phase | power / audio / vibration monitoring |
| SUM | energy per window (charge) | everything else | coulomb counting — feeds the C# PowerProfiler |

So: 7.2 MS/s @ 16-bit RAW = 115 Mbit/s — **does not fit** the link; the
transfer-mode family and the record mode are not conveniences, they
are the only way to see the top rates. The min-max law is the same one
every bench scope ships (and the same philosophy as our R232
PeakDetect acquisition mode — the C# display side already knows how to
receive it). *(v1.1 correction of my own v1.0 table: MIN-MAX at K=2 is
4 bytes per 2 samples = the same 115.2 Mbit/s as RAW — the
honest-numbers law applies to my arithmetic too; MIN-MAX pays off from
K≥4.)*

**Serial budget:** commands only, 115200 baud 8N1 ≈ 11.5 kB/s. A
typical command frame is < 64 bytes (~6 ms); a full 1 KB config burst
is ~90 ms, one-time per session. The control plane is noise-level and
the most reliable link in the system.

**SDRAM (32 MB) record capacity (18 MB record area, §6):** 9.4 M i16
samples → 0.87 s @ 10.8 MS/s · 1.9 s @ 5 · 9.4 s @ 1 MS/s · 94 s @
100 kS/s — and the whole capture lands in the PC as a `.enfcap` the
existing analysis suite opens instantly (our structural advantage: no
competitor's bench software can run FFT/mask/sequence analysis on a
recorded capture like ours can).

## 2. THE TRANSPORT SPLIT (ENF's decision, v1.1 — STRICT one-way planes)

- **UART, PC → device — the COMMAND plane, one-way.** The software's
  serial port transmits and nothing else; the device's UART TX is
  unused by the protocol. The wiring is two wires: PC-TX → device-RX
  + GND. Commands only — never sample data, never responses.
- **UDP/Ethernet, device → PC — the RETURN plane for EVERYTHING.**
  Sample data, every control RESPONSE, every event, the stats chunks —
  all of it rides the datagrams (ENF-STREAM's SID=0 control carrier).
  The device's UDP socket never receives: there is no back-channel on
  either medium, no RX processing stealing cycles from the stream.

**Why the strict split is right (updated opinion):** the command path
is now the simplest possible thing on the wire — a one-way UART TX
that no data storm, no lwIP wedge, no traffic spike can ever touch;
STOP always lands (and needs no confirmation to act — the device stops
on receipt). The price: responses share the lossy UDP plane — paid off
with the **response cache + command retry** design (a re-received
`(CMD, SEQ)` re-sends the cached response without re-executing; a
retried START can never start twice), and PING now tests BOTH
directions in one round trip — the perfect link health check. If UDP
dies entirely, the host sends a blind STOP and flags the data plane
dead — the device is still controllable, which is the property that
matters.

## 3. THE LIBRARY LAW (کتابخانه‌محور — the structure ENF ordered)

The firmware work lives in **`firmware/enf/`** — a self-contained C
library. The CubeMX/HAL project files are **NEVER EDITED** (ENF's rule:
«بدون دست زدن به فایل HAL»); integration happens through:

1. **`/* USER CODE BEGIN/END */` blocks** in `main.c` (they survive
   CubeMX regeneration) — a fixed, tiny hook block (§9).
2. **Handle passing** (ENF's rule: «من صرفاً اشاره‌گر اون واحد رو بهش
   پاس می‌دم»): the app calls `ENF_Attach(&hadc1, &huart3, &heth, …)`
   and the library owns every configuration/reconfiguration through the
   HAL's public API from then on. Cube enables clocks and pins; OUR
   library is the configuration engine (rates, resolutions, interleave,
   trigger — all runtime-settable from the PC, exactly as ENF specified).

```
main.c (USER CODE hooks only)
 └── firmware/enf/                     ← everything we own
      enf_core.{c,h}      init/time/error + CACHE & MPU policy (§5)
      enf_port.{c,h}      THE ONLY FILE THAT INCLUDES HAL — swap per series
      enf_board.h         the board table: ADC count, pins, PHY, SDRAM size
      enf_acq.{c,h}       acquisition engine: N sampling units, interleave,
                          decimators (RAW / MINMAX / AVG / SKIP)
      enf_ring.{c,h}      SDRAM stream ring + record buffer (§6)
      enf_ctl.{c,h}       the serial control protocol server
      enf_stream.{c,h}    the UDP streamer (lwIP glue) + stats
      enf_trig.{c,h}      trigger detector (v1.1)
      enf_dac.{c,h}       AWG playback  (later phase — the design reserves it)
      enf_dio.{c,h}       digital in/out + PWM (later phase)
```

**Portability law:** `enf_port` + `enf_board.h` are the only
series-specific files. The protocol, ring, decimator and trigger code
are pure C with no HAL dependency — they build **on the PC** as host
unit tests (the mirror-first law extends to firmware: every protocol
and ring behavior gets a Python twin and a host C test before it ever
touches a chip — a bug caught in the sandbox is a bug that never
reaches a 480 MHz target with no printf). Porting to G/F = a new
`enf_port`; an FPGA port later replaces the port layer and keeps both
wire protocols byte-identical.

**Concurrency model (my opinion): bare-metal superloop + interrupts, no
RTOS in v1.** The data path is DMA→ring (IRQ just advances indices),
the control path is a poll-loop state machine, lwIP runs NO_SYS=1 with
the raw API from one context. Determinism is trivial, there is no
priority inversion to hunt, the port surface shrinks, and nothing
about the protocol design forecloses an RTOS later (it would hide
inside `enf_port`). — One process, one heartbeat, one place to measure.

**Memory law:** no dynamic allocation after `ENF_Init()` — static
pools and the SDRAM arena only. DMA buffers are library-owned, aligned,
and NEVER on the stack (the classic cache/alignment trap — §5).

## 4. THE FOUR ROLES (ENF's mode map)

The H743 plays four roles, one or several at a time, chosen from the PC:

| Role | Engine | Phase |
|---|---|---|
| **Analog acquisition** (scope / FFT) | `enf_acq` + `enf_stream`/record | **P1–P3 (now)** |
| **Digital input** (logic analyzer) | `enf_dio` (fast GPIO sampling) | P5 |
| **DAC output** (AWG) | `enf_dac` (SDRAM waveform playback) | P4 |
| **Digital output** (PWM/patterns) | `enf_dio` | P4 |

The session config selects the active set; the acquisition engine
budgets DMA/timers/IRQs and REFUSES honestly when a combination
exceeds the chip (an error code with the reason — never a silent
degraded mode). This is the same honesty law as the C#
`AcquisitionRequest.Validate` — the two sides mirror each other.

## 5. CACHE & MEMORY (ENF's both-ways requirement)

«باید از همون ابتدا برنامه طوری طراحی بشه که هم حالت کش و هم حالت
بدون کش رو ساپورت کنه» — the law from day one:

- **Default: I-cache + D-cache ON** (the 480 MHz performance case), with
  the library owning the MPU map at `ENF_Init()`:
  - ETH DMA descriptors → a **non-cacheable** region (the classic lwIP/H7
    coherency trap, killed by construction);
  - DMA sample buffers → cacheable with **explicit maintenance**
    (`SCB_CleanDCache_by_Addr` / `SCB_InvalidateDCache_by_Addr`) wrapped
    in the coherency API;
  - SDRAM ring data → cacheable write-back; the ring's index headers
    live in **internal SRAM** (fast, coherent, cheap to maintain).
- **`ENF_CACHE=0` build/runtime switch:** every coherency call becomes
  a no-op and the MPU map stays untouched — the whole stack still runs
  (slower, correct). Both modes get a performance profile recorded in
  §1's budget table as measured numbers, once hardware exists.
- The coherency API (`ENF_CACHE_FILL()` before device-reads,
  `ENF_CACHE_VOID()` after device-writes) is the ONLY cache knowledge
  the modules have — portable to a no-cache M4 target unchanged.

## 6. SDRAM LAYOUT (32 MB @ 0xC0000000 — FMC SDRAM Bank 1, SDNE0/SDCKE0 on PC2_C/PC3_C)

> **Template-round correction (R242c):** this document first said
> 0xD0000000 — that is Bank 2 (SDNE1). With the RAM on SDNE0 it lives
> in Bank 1 = **0xC0000000**.
>
> **R242d correction of the correction:** R242c also claimed the board
> wires SDNE0/SDCKE0 to PH3/PH2 and that PC2_C/PC3_C are BGA-only —
> both wrong (the schematic's pin *names* — each pin's
> alternate-function list, drawn on a generic STM32F429IG symbol —
> were read as wiring). The net labels tie `FMC_SDNE0` to pin 34 =
> PC2_C and `FMC_SDCKE0` to pin 35 = PC3_C; PH3 is the KEY0 button on
> this board. On LQFP176, PC2_C/PC3_C are the only bonded PC2/PC3
> pads — valid pins. ENF's passing SDRAM read-back test was the
> empirical proof; the template's pin config is correct as-is. No pin
> change, ever.

| Region | Size (default) | Purpose |
|---|---|---|
| Stream ring | 12 MB | live-stream jitter absorption + trigger pre-history |
| Record area | 18 MB | one-shot deep capture, downloaded after STOP |
| Reserved | 2 MB | growth (DAC waveforms in P4, LA capture in P5) |

The split is session-adjustable (a record-heavy session borrows from
the ring). Ring and record **headers/indexes live in internal SRAM**
(§5) — SDRAM holds pure sample data. Overflow policy for the stream
ring: drop the OLDEST, keep the live edge, COUNT the drops (identical
to the C# `DeviceStreamSource` ring law — the two ends already agree).

## 7. THE C# SIDE (what the 2.x border was BUILT for)

Nothing in the instruments changes. The new pieces sit behind the
existing device border (2.1–2.5, delivered and green):

- `Stm32ControlLink` — the UART commander + the UDP response listener
  (ENF-CTL v1.1: commands out the serial port, `(CMD,SEQ)`-deduped
  responses in on the datagram plane; 100 ms × 3 retries; blind-STOP
  on data-plane death).
- `Stm32DataLink` — the UDP receiver with gap accounting (ENF-STREAM
  v1.1: data sessions SID≥1, the control carrier SID=0, stats and
  end-of-session reconciliation).
- `Stm32H7Backend : IAcquisitionDevice` — the border implementation;
  raw ADC codes are converted to engineering units AT THE BORDER via
  `SensorProfile` (the 2.7 seed), because **the hardware supplies
  samples and the software computes** (ENF's standing R240 verdict).
- **The STM32 hardware settings panel** — ENF's pre-configuration
  screen («کلیه تنظیمات و کانفیگوریشن‌ها رو از توی نرم‌افزار تغییر
  بدیم»): which ADCs, resolution, per-channel rate, interleave mode,
  transfer mode (RAW/MIN-MAX/AVERAGE/RMS/SUM/SKIP + K), record depth,
  trigger — every knob the firmware exposes, mapped onto
  `AcquisitionRequest`, saved with the session. Free/Pro gating rides
  the existing policy seam. **The config-first law lives here:** the
  Run path is disabled until a SET_ACQ_CONFIG round-trip has come back
  green, and the panel displays the device's EFFECTIVE echo (actual
  rate, resolved mode) — never the request.
- **THE CONFIG-PARITY LAW («جزییات کانفیگ همواره همسان»):** the
  effective config echo + checksum is stored as THE truth — on the
  run, in the live scope, embedded in the `.enfcap` metadata and the
  `.enfsession`; on reconnect a GET_CONFIG checksum mismatch is a hard
  UI error, never a silent display of assumptions.
- **THE CONCEALMENT LAW («الگوشون لو نره»):** the control link owns
  its own port instance, separate from the user-facing Serial Console;
  protocol bytes are NEVER rendered in the console and NEVER written
  to logs or session files by default — the only view is the opt-in
  Protocol Monitor window (STM32 panel checkbox, default OFF at every
  launch), for ENF's own debugging.

## 8. THE PHASED PLAN (stage by stage, ENF's step law)

| Phase | Deliverable | Exit test |
|---|---|---|
| **P0 — protocols** ✅ **DONE (R243)** | ENF-CTL + ENF-STREAM implemented both ends; device answers PING/GET_INFO; a test-pattern UDP stream; C# loopback harness + Python twins | the P0 card: IDN round-trip, 10⁶ test samples with exact byte parity, gap-counting on induced loss — **twin 101/101, host C 81/81, static 95/95** |
| **P1 — one channel** | ADC1, single channel, free-run at a moderate rate → RAW i16 stream → the scope window displays live | ENF sees a real signal from his own board on screen |
| **P2 — the full front end** | rate/resolution ladders, dual interleave (7.2 MS/s), all four transfer modes, multi-channel, the complete settings panel | the P2 card: rate table verified, min-max never misses a 1-sample glitch |
| **P3 — scope-proper** | on-device trigger (pre/post from the ring), record mode + `.enfcap` export | trigger stable at top rate; a 9 M-sample record opens in the app |
| **P4 — outputs** | DAC AWG playback + digital out/PWM over the control link | AWG → scope loopback on the same board |
| **P5 — logic analyzer** | fast digital input | the LA window on real edges |

**P0 as-built (R243):** the library lives in `firmware/enf/` — fully
portable C99 (zero HAL includes outside `enf_stm32_port.c`, enforced by
static check #95); the HAL/lwIP adapter is exactly one file; Cube
integration is four USER-CODE lines (`firmware/enf/README.md`). The P0
sample source is an internal ramp generator (`fw_id "enf-hw 0.1.0-p0"`);
the ADC lands in P1 behind the same `sample_fn` port — no protocol byte
changes. The order is the law: the Python twin pinned every byte
(101/101), then the host-compiled C library matched the goldens
byte-for-byte (81/81) BEFORE the chip — mirror-first, real hardware
next (`tools/mirrors/mirror_hw_proto.py bench --com COMx --baud 1000000`,
PC-TX→PA10).

## 9. THE TEMPLATE CONTRACT (what ENF uploads, what gets enabled)

When the CubeMX template lands in the workspace it goes to
`firmware/` (extracted; archives never get committed — the static
suite's rule). Round-1 Cube checklist for ENF (enable ONLY — our
library does the rest at runtime):

1. **ETH**: RMII, the board's PHY, ETH interrupt on.
2. **LwIP**: `NO_SYS=1` (bare-metal), **UDP on, TCP off**, static IP,
   PBUF sizes sized for 1472-byte datagrams.
3. **USART** (the board's control UART): 8N1 @ **115200** — the
   protocol uses the device's **RX only** (commands arrive; nothing
   ever transmits), so enable **RX + IRQ or DMA-RX circular**; TX may
   stay unconfigured. (A separate debug UART is ENF's option — it
   stays out of the protocol.)
4. **ADC1** enabled with one channel pin + its DMA stream, circular.
5. **One general-purpose TIM** clocked (our trigger/rate source).
6. **FMC/SDRAM** configured for the board's chip.
7. Caches/MPU: leave to the library. CRC: not needed (software).

And the only edit he ever makes in `main.c` — the hook block in the
USER CODE sections (pasted verbatim, regeneration-safe):

```c
/* USER CODE BEGIN 2 */
ENF_Init();                          /* caches, MPU, SDRAM arena      */
ENF_Attach(&hadc1, &huart3, &heth);  /* the pointer handoff           */
/* USER CODE END 2 */
/* USER CODE BEGIN WHILE */
while (1) { ENF_Poll(); }            /* control + lwIP + stats        */
/* USER CODE END WHILE */
```

## 10. MY OPINIONS, EXPLICITLY (asked for — the agree/adjust list)

1. **Strict one-way planes (v1.1, ENF's confirmation): agree, adopt.**
   Serial carries ONLY commands down; UDP carries EVERYTHING back
   (data + responses + events). The command path becomes the simplest,
   storm-immune thing on the wire; the response-loss risk is fully
   paid off by the retry + response-cache design, and PING now tests
   both directions in one round trip (§2).
2. **24 MS/s: adjust.** The ceiling is 7.2 (HW interleave) to ~10.8
   (hand-phased third ADC); the protocol and UI are built rate-blind so
   an FPGA later raises the number without touching either end.
3. **Raw codes on the wire, not floats:** the v0 rehearsal carried f64
   (4× fat); the real link carries the ADC's own i16/i8 codes + session
   metadata over control — bandwidth and ENF's own "hardware supplies
   samples, software computes" law both demand it.
4. **No RTOS in v1** (§3) — simpler, deterministic, portable; the
   option is not burned.
5. **Trigger moves on-device by P3.** At MS/s rates a PC-side trigger
   over a lossy stream is a fiction; the commands ship in v1, the
   implementation lands P3. (P1 free-run is honest about being free-run.)
6. **The transfer-mode family is first-class, not a fallback** — six
   modes (RAW/MIN-MAX/AVERAGE/RMS/SUM/SKIP), each the right tool for a
   different measurement; MIN-MAX is how the top rates stay visible
   without hiding glitches, and it matches our own R232 peak-detect
   philosophy end to end.
7. **Static IPs** (device 192.168.137.2 /24, PC .1) — DHCP on a
   point-to-point bench link is nondeterminism nobody needs; the PC
   side documents the one-time NIC setting. (Exact addresses: ENF's
   call, one config line — and SET_NET can redirect the destination at
   runtime.)
8. **Start with one channel** — ENF's plan is exactly right: the whole
   chain first (chip→DMA→ring→UDP→PC→scope window), then scale. A
   working 1-channel pipeline at 1 MS/s is worth more than three
   half-working ADCs.
9. **115200, not 2 Mbaud (v1.1):** with responses off the serial line,
   the UART carries only tiny, rare commands — reliability and cable
   tolerance beat speed (a 1 KB config burst is ~90 ms, one-time per
   session; 921600 remains a Cube-time option if that ever matters).

## 11. OPEN QUESTIONS — ANSWERED BY THE v0.1 TEMPLATE + PDFs (R242c)

1. **PHY:** LAN8720A with its own 25 MHz crystal (REFCLK loopback into
   PA1 — no MCO needed). PHY address expected 0 (strap), verify at P0.
2. **Control UART:** USART1 = PA9/PA10 via the **onboard CP2104**
   (the board's USB-serial port, RX-TX jumpers fitted) — the template
   configures it @1 Mbaud 8N1 with DMA RX. Only the device's RX (PA10)
   is used by the protocol; PA9 carries printf during bring-up.
3. **Debug:** printf → CP2104 for bring-up (the C# link skips it by
   resync); SWO later if the wire must be fully clean.
4. **SDRAM:** MT48LC16M16A2P-6A (32 MB, 16M×16, 166 MHz grade) — the
   template's FMC timings and pin assignment are right (the R242c
   PH2/PH3 claim was retracted in R242d: the board uses PC2_C/PC3_C
   exactly as configured; PH3 is the KEY0 button).
5. **Panel persistence:** decided at the C# panel round.

**The template review (docs/HW_TEMPLATE_REVIEW.md) graded v0.1:** the
RMII pin set, lwIP static-IP setup, USART1+DMA, all 32 SDRAM
data/address pins, the ADC channel (PA3/INP15 — genuinely free on this
board), TIM6 trigger and DAC pre-wiring are all CORRECT. Two
must-fix items (the 75 MHz ADC kernel clock, the 240 MHz FMC kernel
clock; the SDNE0/SDCKE0 pin claim was retracted in R242d — the pins
are correct as configured) plus two functional ones (ADC CONT mode vs
the TIM6 trigger, TIM6 period) are listed there as exact CubeMX steps
for ENF.

1. Which **PHY** is on the board (LAN8742A? the template will tell) —
   and is the template the board vendor's or a fresh CubeMX project?
2. Which **UART + pins** are wired to the PC connector? The protocol
   needs only the **device's RX pin + GND** (the PC transmits, the
   device never answers on serial — v1.1).
3. Is a **separate debug UART** wanted (optional, outside the
   protocol — SWO/ITM via the debugger is the alternative), and does
   the cabling between the PC adapter and the board match the
   one-way shape (PC-TX → device-RX)?
4. **SDRAM part number** if the template does not already carry a
   working FMC configuration.
5. Should the STM32 settings panel persist its last configuration into
   the `.enfsession` (my recommendation: yes — one session file, the
   whole bench state; the config-parity law then re-verifies it against
   the device on every connect)?
## 12. THE 3-CHANNEL ADC PLAN (R249 — ENF's ruling: ONE ADC PER CHANNEL, three pacing timers + a PWM generator)

**The ruling (ENF, 2026-09-30, final):** «برای هر ADC یک پایه قرار می‌دم، هر ADC فقط یک کانل — اینطوری حداکثر بهره‌وری رو هم دارم» — one pin per ADC, each ADC converting exactly one channel, each with its own pacing timer, plus a hardware PWM generator:

| Channel | mask bit | Pin | ADC input | Pad | Pacing | Notes |
|---|---|---|---|---|---|---|
| CH1 | 0 | **PA3** | ADC1_INP15 | slow | **TIM6** (existing) | proven since P1 |
| CH2 | 1 | **PA6** | ADC2_INP3 | **fast** | **TIM8** (ENF, helper v0.2) | ADC12_INP3 -> ADC2's mux side |
| CH3 | 2 | **PF7** | ADC3_INP3 | **fast** | **TIM3** (ENF, helper v0.2) | the PWM-measuring channel |
| PWM out | — | **PH10** | TIM5_CH1 (AF2, datasheet-verified) | — | **TIM5** | the PWM generator for CH3's signal |

**Why one-ADC-per-channel beats the sequential scan (my retired Phase A):** three independent single-channel ADCs = true simultaneous capability, full per-channel rate (no rate/3 penalty), and per-channel pacing timers = per-channel RATES become possible. «حداکثر بهره‌وری» is exactly right.

**THE SIMULTANEITY LAW (R249-c — the fork ENF must see):** «دو کانال ADC همزمان» has two honest levels:
1. **Concurrent live channels** (both streaming at once, the app showing both): any pacing timers work — the work is protocol (channels_mask multi-bit), firmware (three engines) and the C# mapping. This is the bring-up goal.
2. **Sample-synchronized channels** (phase-coherent CH1+CH2 — what Delay/Phase measurements between channels REQUIRE): the two ADCs must fire on the SAME trigger edge. With separate timers (TIM6 vs TIM8) the alignment rests on software start discipline — deterministic per boot, but not sample-exact. The clean fix is ONE TRGO for the pair: the H7 EXTSEL trigger list is COMMON to ADC1/2/3 (verified in stm32h7xx_hal_adc.h — one shared define group), so **ADC1 and ADC2 can both take TIM8_TRGO** (or both TIM6_TRGO): two independent ADCs, two DMA streams, two rings, ZERO skew by construction — no multimode complexity needed. The alternative is the ADC1/2 dual combined mode (the ST-official path, CDR quirks).
   **The ruling:** bring-up on the exact helper wiring (TIM6/TIM8/TIM3 — level 1); the port carries a per-ADC trigger table so the level-2 upgrade (both to TIM8_TRGO) is a one-row config change, not a redesign. The C# phase/delay metrology will declare which level a run is on.

**The PWM channel (CH3's signal, self-made):** TIM5 CH1 on PH10 (AF2 = TIM5_CH1, verified against the H743 AF table + an ST H743 example + an H743IIT6 schematic pinout) generates a hardware PWM — zero CPU, no DMA, ARR/PSC/CCR = frequency/duty. The bench loop **PH10 -> PF7** gives CH3 a known signal; our running metrology was BUILT edge-immune (the round-5 reversal band: "an edge's neighbours are quiet"), so a 0/3.3 V PWM reads its frequency AND duty cleanly (duty = the above-mid fraction). Expected acceptance: a 1 kHz / 30% PWM on PH10 -> CH3 reads ~1.00 kHz, ~30%. The PWM generator is bring-up scaffolding for now (the ENF_DAC_TestTones pattern) and the seed of the R211 output rack later.

**The gates — CLOSED by the helper v0.2 .ioc (his own config):** PF7 = `SharedAnalog_PF7` and PH10 = `S_TIM5_CH1` are assigned to OUR functions in the config, and the HAL_OSPI module is not even compiled — both pins are free on his board (the classic maps put QSPI on PF6–PF10 and PH10 on the LCD; his board is the exception, his schematic rules).

**The implementation shapes (verified from the real sources — the -p1a lesson):**
- **Triggers (stm32h7xx_hal_adc.h, master):** the EXTSEL source list is ONE shared group for all ADC instances — `ADC_EXTERNALTRIG_T6_TRGO` (today), `ADC_EXTERNALTRIG_T8_TRGO` (his ADC2), `ADC_EXTERNALTRIG_T3_TRGO` (his ADC3) are all legal on any of the three ADCs; a register-level ST example confirms ADC3 EXTSEL 13 = TIM6_TRGO. TRGO must be set to UPDATE (MMS=010) on TIM3/TIM8 like TIM6's config.
- **DMAMUX (stm32h7xx_hal_dma.h):** `DMA_REQUEST_ADC1 = 9`, `DMA_REQUEST_ADC2 = 10`, **`DMA_REQUEST_ADC3 = 115`** (NOT 11 = TIM1_CH1 — the memory-guess trap).
- **Bus clocks:** ADC1/2 = AHB1 (`RCC_AHB1ENR.ADC12EN`); **ADC3 = AHB4** (`RCC_AHB4ENR.ADC3EN` — the D3 domain). Kernel clocks: ADC12_COMMON for the pair, ADC3_COMMON mirrors it.
- **DMA streams:** S0 = UART RX, S1 = ADC1 (generated, unchanged), **S4 = ADC2 (generated — exactly as planned)**; TIM5's PWM needs NO DMA (pure hardware output). **ADC3: CubeMX picked `BDMA_Channel0` + `BDMA_REQUEST_ADC3` (=17)** — the D3-domain basic DMA, which can ONLY write D3 SRAM4 (0x38000000, 64 KB — present in the linker as RAM_D3): today's ring lives in D1 AXI SRAM, invisible to BDMA. Two options at implementation: (a) keep BDMA_Channel0 and place the ADC3 ring in RAM_D3 (a section attribute + the same cache discipline), or (b) switch the config to **DMA1_Stream5 (DMAMUX1 request 115)** so all three engines share the identical proven pattern. My lean: (b) — one domain fewer in the bring-up; (a) stays open (it also survives D1/D2 clock gating, a low-power plus).
- **Timer clocks:** TIM3/TIM5/TIM6 = APB1 (240 MHz timer clock, the port's ENF_TIM_CLK); TIM8 = APB2 — same 240 MHz in the standard H743 tree; VERIFY from the helper's clock tree, the rate law (240/rate) must hold per timer.
- Each ADC: its own calibration, PCSEL via ConfigChannel, its own ring; `engine_sample(ch, n)` reads ring_ch; `channels_mask` bits 0/1/2; the volts law unchanged (one shared VREF+). The P1 single-channel law relaxes to **mask ⊆ 0x07**; START still rejects anything else (ERR_PARAM).

**The helper v0.2 sync — EXECUTED (ENF pushed it straight to the branch, commit 26ad4fd):** the .ioc confirms the §12 table line by line — ADC1 ch15/TIM6_TRGO/DMA1_S1 (unchanged), ADC2 **ch3 = PA6**/TIM8_TRGO/DMA1_S4, ADC3 **ch3 = PF7**/TIM3_TRGO, TIM5 = PWM-CH1 (Pulse 0, the library sets real values), TIM3/TIM8 TRGO = UPDATE, PH10/PF7/PA6 pins as expected, USART1 still 1 Mbaud TX_RX, ETH present, and main.c already carries the ENF library calls (PhyReset → STM32_Init → ENF_Init "p1e") in USER CODE — the library drops in; the version bumps to `-p1f` with the 3-engine round. **No DualMode keys** — the ADCs are independent (level 1 of the simultaneity law); level 2 stays the one-row change. **Two implementation decisions pinned by the sync:** (1) ADC3's DMA is BDMA_Channel0 (the D3 memory-reach trap — see the DMA bullet); (2) **the ADC kernel clock is 36 MHz async** (`ADCFreq_Value=36000000` via PLL2) while the port currently sets SYNC PCLK/4 = 30 MHz — adopting the async source = `ADC_CLOCK_ASYNC_DIV1` per ADC + the ADC12/ADC3_COMMON source selection; the rate law improves to 17 cyc @ 36 MHz = 472 ns → a **2.117 MS/s** hard ceiling per channel (the DNL note unchanged: 16-bit no-missing-codes is guaranteed only to a 10 MHz kernel). The generated `SamplingTime = 1CYCLE_5` is CubeMX's default — the port overrides with 8.5 at runtime, as it does today. APB1 = APB2 = 120 MHz → every pacing timer (TIM3/6/8) clocks at 240 MHz: the 240/rate law is uniform.

**The acceptance wiring:** PA4 (DAC1, 50 Hz) -> PA3, PA5 (DAC2, 100 Hz) -> PA6, **PH10 (TIM5 PWM) -> PF7** — three jumpers + one loop: CH1 = 50 Hz, CH2 = 100 Hz, CH3 = the PWM's frequency/duty — all Vpp ≈ 2.8 V or full-swing 0/3.3 V (DC coupling), concurrent by construction, sample-synced the day the pair moves to one TRGO.

**R250 — EXECUTED (this round, `-p1f`):** the whole §12 plan is now code, twin-first as always. `enf_stm32_port.c` carries the **enf_hw[3] table** (CH1 = ADC1/INP15/TIM6/S1/PA3/0x3000C000 · CH2 = ADC2/INP3/TIM8/S4/PA6/0x30014000 · CH3 = ADC3/INP3/TIM3/S5/PF7/0x3001C000), arms as a unit with rollback, per-ADC calibration/PCSEL/EXTSEL, `ADC_CLOCK_ASYNC_DIV1` on all three (the 36 MHz PLL2 kernel — ENF's ruling), the shared ARR law (240M/rate − 1) with the **new honest ARR floor: rate < 3663 Hz → ERR_PARAM** (the -p1a..-p1e builds silently truncated ARR there — a latent bug this round caught; the ceiling is 2.0 MS/s), the **intersection law** (W = min Wᵢ, the slowest paces; lost = the fastest ring's lap past the pack cursor, reported ONCE and only while engines run — frozen-no-loss after STOP, pinned in BOTH the port and the twin), per-ring `engine_sample` (raw ^ 0x8000), the port's OWN GPIO clocks in arm (GPIOA/GPIOF — self-contained), and **ENF's 2026-09-30 ruling executed: ADC3 rides DMA1_Stream5 (DMAMUX req 115), NOT the CubeMX-drawn BDMA_Channel0** — option (b) of the §12 fork, chosen by ENF himself while fixing CubeMX; the D3 trap never made it to a bench. **The PWM generator** (`ENF_PWM_Setup(freq, duty)`, auto-start 1 kHz/30 % in `ENF_STM32_Init`, `ENF_PWM_Stop()`) drives PH10 = TIM5_CH1 AF2 push-pull very-high at zero CPU; `DBG pwm:` rides the once-per-second diag line and every Setup self-reports. **Counters moved to GRID units** (one unit = one sample per active channel; `produced = sent + dropped` unchanged) — the twin caught the C still multiplying by nch, now twin-pinned (§12g). The `capture` tool grew `--channels MASK` + per-channel freq/duty reporting and a fixed probe flush (`_session_sample` — the tail no longer reads the P0 pattern in engine mode; a 37k-sample ramp tail was visible in a lossy 3-channel sim before the fix). **The C# mapping followed as R251** (the round after): the device offers CH1/CH2/CH3, the request builds the mask (any subset), every datagram becomes one lockstep multi-channel frame, the scope maps scope CHn → board CHn, and the honest 3663 Hz..2.0 MS/s window is refused locally before the wire. Everything is pinned: port stub §7 (20 checks) + §9 (7 checks) = **81/81**, host C §13d/§13g = **112/112**, twin selftest **148/148** incl. the probe-FAIL proofs, benchsim healthy/fast-clock/poisoned all green, goldens in sync. The board round (card R250-a in MANUAL_TESTS) is the three-jumper acceptance above.
**The board result (2026-09-30, card R250-a row 3): GREEN on the first flash** — `capture --com COM5 --rate 200000 --channels 7`: **223,258 grid samples on 3 channels, dseq gaps 0, produced = sent = 223,258, dropped 0** — the three engines, the intersection law and the grid-unit accounting all hold on silicon. Per channel: **CH1 49.7 Hz / Vpp 2.836 V** (PA4→PA3), **CH2 99.9 Hz / Vpp 2.833 V** (PA5→PA6), **CH3 1000.2 Hz / duty 30.0 %** (PH10→PF7) swinging 0.000..3.195 V — his ~3.2 V rail, exactly as the -p1c round measured it. Cross-checks: CH3's mean = −14,289 counts = **29.1 % of the actual swing** (independent of the above-mid estimate — both say 30 %); the `DBG pwm` line echoed the §9-pinned registers verbatim (PSC=3, ARR=59999, CCR1=18000 → 240M/4/60000 = 1.000 kHz, 18000/60000 = 30.0 %). **Level-1 simultaneity is PROVEN on hardware** — three ADCs, three pacing timers, three DMA streams, one grid, zero loss at 600 kS/s aggregate. (49.7 vs the -p1e round's 50.4 Hz is the zero-crossing estimator's resolution at a 1.1 s window, not the DAC — the table is 50 Hz by construction and the zoom shows the clean sine.) Card rows 4-6 followed green the same session: **mask 3** = 222,564 samples / 2 channels (CH1 50.3 Hz, CH2 100.2 Hz, gaps 0, produced = sent) · **default mask 1** = 223,166 samples / 1 channel (CH1 50.2 Hz — the pre-P1f behaviour, unchanged) · **the 3000 Hz refusal** = START answers ERR_PARAM, nothing streams (the honest ARR floor; the tool's stale "-p1c build?" hint string was fixed after the run — it is now rate-window aware). **CARD R250-a CLOSED GREEN, 7/7 rows, first flash. R250 is CLOSED ON THE BOARD.**
