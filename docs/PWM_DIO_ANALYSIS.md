# ENF OcsFFT — PWM + Digital I/O Phase: Pin Adjudication & Capability Design

> **ENF (2026-10-21):** «بیاییم روی PWM و خروجی دیجیتال هم کار کنیم» —
> adjudicate the candidate timers/pins against the schematic exactly
> («اگر بد میگی بد، اگر خوبه تأییدش می‌کنی، یا اگر پیشنهاد خودت رو
> داری پیشنهاد بده»), answer the timer-architecture questions, find a
> 6–8-pin same-port digital-input (LA) group, and design the
> board-identity/capability handshake so software locks whatever a
> board does not have. Then ENF configures CubeMX and pushes the new
> .ioc; implementation syncs on it.

**Board:** EWB-STM32H743-NANO-FULL **V6.0** (kavirElectronic), MCU
STM32H743IIT6 (LQFP176). **Evidence base (all in-repo, all read this
round):** the board schematic PDF `pdf/EWB-STM32H743-NANO-FULL-V6.0-SCH.pdf`
inside `projeh_ocs_fft_v0.1.rar` (net-for-net spatial text analysis),
the helper v0.2 `projeh_ocs_fft.ioc` (current Cube occupation — 56
pins), the ST alternate-function database (via the modm device file
for H743, generated from ST's CubeMX DB), `docs/HARDWARE_EPOCH.md`
(§12 the 3-ADC plan), `docs/HW_TEMPLATE_REVIEW.md`, and the firmware
sources (`firmware/enf/`). Header pin *order/membership* below is
schematic-derived; confirm physical numbers on the silkscreen before
soldering probes to them.

---

## 1. YOUR CANDIDATE LIST — VERDICTS

| # | Function | Pins you named | AF on H743? | What the schematic says the net actually is | Verdict |
|---|---|---|---|---|---|
| 1 | TIM12_CH1 | **PH6** | ✓ AF2 | Net = **T_SCK** — the clock into U12, the resistive-touch controller (XPT2046-class), whose CS hangs on PI8; also lands on HDR1 pin ~30 | ⚠ **Conditional-bad** — PWM here clocks the touch ADC with a dangling CS; net is loaded + runs to the LCD FPC |
| 1b | TIM12_CH1 | **PB14** | ✓ AF2 | Net = **SPI2_MISO** → header only, no onboard device found anywhere on SPI2 | ✅ Good (but strategic — see §3) |
| 2 | TIM12_CH2 | **PH9** | ✓ AF2 | Net = **LCD_R3** → TFT FPC + header; no load, no pull | ✅ Good (FPC-stub grade) |
| 2b | TIM12_CH2 | **PB15** | ✓ AF2 | Net = **SPI2_MOSI** → header only | ✅ Good (strategic) |
| 3 | TIM13_CH1 | **PF8** | ✓ AF9 | Net = **QSPI_BK1_IO0 of the soldered QSPI flash** | ❌ **BAD** |
| 4 | TIM14_CH1 | **PF9** | ✓ AF9 | Net = **QSPI_BK1_IO1 of the same flash** | ❌ **BAD** |
| 5 | TIM15_CH1/CH2 | **PE5 / PE6** | ✓ AF4 | Nets = **SPI4_MISO / SPI4_MOSI of the second soldered flash (U2)** | ❌ **BAD (both)** |
| 6 | TIM16_CH1 | **PB6** | ✗ **WRONG PIN** | On H743 PB6 is TIM16_CH**1N**, not CH1 — and its net is **QSPI_BK1_NCS** (the flash chip-select!) | ❌ **BAD twice** |
| 6b | TIM16_CH1 | **PF6** | ✓ AF1 | Net = **QSPI_BK1_IO3** | ❌ **BAD** |
| 6c | **my correction** | **PB8** | ✓ AF1 | Net = **DCMI_D6** → camera FPC + header; no active load | ✅ **Use PB8 for TIM16** |
| 7 | TIM17_CH1 | **PB9** | ✓ AF1 | Net = **DCMI_D7** → camera FPC + header; no active load | ✅ Good |
| 8 | TIM1_CH1 | **PA8** | ✓ AF1 | Net = **RS485 direction (DE//RE) of the SP3485**, with **R14 10 kΩ pull-down** on it; also on HDR2 | ⚠ **Conditional** — usable only by sacrificing RS485; PWM would flap the transceiver enable |
| 9 | TIM1_CH4 | **PA11** | ✓ AF1 | Net = **USB_D− (OTG_FS_DM)** → micro-USB through 10 Ω series (R40) | ❌ **BAD** — kills USB, drives PWM into the USB connector |

**Your AF memory was right on 12 of 13** — the one miss is TIM16
(PB8/PF6, not PB6). The real problem is not alternate functions, it
is what this dev board already soldered onto those nets.

### The traps this board hides (the census behind the verdicts)

- **QSPI flash (mounted): PB2=CLK, PB6=NCS, PF8=IO0, PF9=IO1,
  PF7=IO2, PF6=IO3.** Our ADC3 already sits on PF7 — safe as an
  *input* (flash IO is Hi-Z while NCS is high). Driving PWM *into*
  the same bus is a different class of decision: it forfeits QSPI
  forever and toggles a live chip's pins on every edge. No.
- **SPI flash #2 (mounted, U2): PE2=SCK, PE4=NSS, PE5=MISO,
  PE6=MOSI.** Same reasoning → TIM15 loses its only clean pins
  (PA2=ETH_MDIO, PA3=ADC1). TIM15 stays an internal timer.
- **RS485 (SP3485 = U3): PC7=RO (USART6_RX), PC6=DI (USART6_TX),
  PA8=DE//RE with 10 kΩ pull-down (R14).**
- **CAN (SN65HVD230 = U13): PB13=TXD, PB12=RXD.** PB12 is *driven by*
  the transceiver; PB13 would modulate the CAN bus. On H743 this
  pair is FDCAN2 — a future feature, not free GPIO.
- **EEPROM (AT24C02 = U1): PH4=IIC_SCL, PH5=IIC_SDA, 10 kΩ pull-ups
  (R8/R9).** (Good news: PB8/PB9 are *not* the I2C pair on this
  board — they are free of pull-ups.)
- **Touch (U12): PH6=T_SCK, PI3=T_MOSI, PG3=T_MISO (chip drives),
  PI8=T_CS, PH7=T_PEN (chip drives).**
- **USB FS: PA11/PA12** (10 Ω series R40/R41 to the micro-USB).
- **SD socket: PC8–PC12, PD2 — with 10 kΩ pull-ups (R18–R22).**
- **PB5 = LCD_BL** → the SHDN pin of the backlight boost IC.
- **PB0 = LED1, PB1 = LED2** (1.5 kΩ series). PB0 is already the
  Cube `led` output; PB1 is usable as an output (you get a free
  visual PWM monitor!) but poor as an input (LED load).
- **PH3 = KEY0** (proven in earlier rounds); KEYS exist on the board
  (KEY0/KEY1/KEY2) — their pins stay out of this plan.
- Everything already ours: ETH RMII (PA1/PA2/PA7/PB11/PB10-rst/
  PC1/PC4/PC5/PG13/PG14), USART1 (PA9/PA10 via CP2104), ADC
  (PA3/PA6/PF7), DAC (PA4/PA5), FMC SDRAM (ports D/E/F/G bulk),
  PH10 = TIM5_CH1 PWM (live since R250).

### Timer census (every timer on the chip, board truth)

| Timer | Role today | Output usability |
|---|---|---|
| TIM1 (adv, 16-bit) | **free** | 3 of 8 outputs reachable: CH1 PA8 (RS485⚠), **CH2N PB14**, **CH3N PB1 (LED2) / PB15**; CH2/CH3/CH1N/CH4 all eaten |
| TIM2 (32-bit) | **DAC2 pacer** (TRGO) | do not repurpose |
| TIM3 | **ADC3 pacer** (TRGO) | do not repurpose |
| TIM4 | **free** | CH1 PD12, CH2 PD13 (header) · alt PB7/PB8/PB9 |
| TIM5 (32-bit) | **PWM gen** (PH10 live) | CH2 PH11, CH3 PH12, CH4 PI0 available |
| TIM6 | **ADC1 pacer** | basic (no outputs anyway) |
| TIM7 | **DAC1 pacer** | basic |
| TIM8 (adv) | **ADC2 pacer** (TRGO) | occupied; pins mostly eaten regardless |
| TIM12 | **free** | PH9 ✅ / PH6 ⚠ / PB14+PB15 ✅ |
| TIM13 | free but **no clean pin** (PF8, PA6) | internal only |
| TIM14 | free but **no clean pin** (PF9, PA7) | internal only |
| TIM15 | free but **no clean pin** (PE5/PE6, PA2/PA3) | internal only |
| TIM16 (mini-adv) | **free** | **PB8** ✅ (CH1N PB6 ✗) |
| TIM17 (mini-adv) | **free** | **PB9** ✅ + **CH1N PB7** ✅ (a true complementary pair!) |

**DMA budget:** DMA1 S0=UART-RX, S1=ADC1, S2=DAC1, S3=DAC2, S4=ADC2,
S5=ADC3 → **S6/S7 free, all of DMA2 free**, BDMA free (D3-reach only).
No budget problem for pattern-DMA or LA capture.

---

## 2. YOUR TIMER QUESTIONS

**Q1 — Can channels of one timer give different frequencies?**
**No.** A timer has exactly one prescaler (PSC), one counter (CNT)
and one period register (ARR); every channel compares against the
*same* counter, so all channels of TIMx share one frequency. What
*does* vary per channel: duty (CCRx), polarity, mode, and edge
placement (phase tricks in Q3). Different frequency ⇒ different
timer. (The only exceptions are integer sub-multiples played through
pattern tables — e.g. ch2 toggles every 2nd period from a pattern —
which yields f/2, f/3… software-defined ratios, not arbitrary
independent frequencies.)

**Q2 — What is `CHxN` (the "negative"/complementary output) for?**
It is the **inverted twin** of CHx with a hardware-inserted
**dead-time**: when CHx turns off, CHxN waits DT before turning on
(and vice versa). It exists for **half-bridges**: the high-side and
low-side MOSFETs of one leg must never conduct simultaneously
(shoot-through = a short across the supply). CHx drives one gate,
CHxN the other, dead-time guarantees the gap — that is the entire
reason advanced timers (TIM1/TIM8, and single-channel TIM15/16/17)
have them, plus a **break input** (BKIN: a fault pin that kills all
outputs in hardware, no CPU involved). Other honest uses:
push-pull/transformer drive, differential signaling, an inverted
copy "for free", and — our trick below — **using a CHxN pin whose
positive twin is eaten by the board** (the silicon happily enables
CHxN alone). For plain independent PWM channels you ignore N
outputs; for any power stage they are exactly what you want.

**Q3 — Three-phase / six outputs with controlled phase — how, and
what can this board do?**
A real 3-phase bridge drive (BLDC/PMSM) is **one advanced timer**:
CH1/CH1N, CH2/CH2N, CH3/CH3N = the six gates of three half-bridges,
center-aligned counting, dead-time on, BKIN wired to the fault
comparator. The "120°" is **not** a static phase shift of square
clocks — the three duties are *modulated* period-by-period
(sinusoidal/SPWM or SVPWM tables streamed into CCR1..3, see Q4);
the resulting phase voltages are 120° apart. For 6-step block
commutation the tables are step patterns instead of sines.

**The board truth, honestly:** a full six-output hardware-dead-time
bridge is **not cleanly available** — TIM1 and TIM8 both have most
of their twelve pins eaten (ETH/FMC/UART/USB/RS485/SD). TIM1 can
still emit **three** phase-related outputs today (PA8⚠ + PB14 +
PB15/PB1) and TIM17 gives **one true complementary pair** (PB9/PB7
with dead-time — one half-bridge leg, e.g. a buck or a brushed
H-bridge half). For *signal-generation* purposes (testing other
equipment, encoder simulation, 3-phase sensing rigs) three outputs
suffice: TIM5 CH1/2/3 on PH10/PH11/PH12 gives three same-frequency
channels whose edges can be placed arbitrarily (asymmetric offsets
via patterns), and TIM1's trio can carry real SPWM duty tables.
If true 6-gate motor drive becomes a product goal, it belongs to
the next board spin — or to a smart gate-driver IC (DRV83xx class)
that takes 3 inputs and generates its own dead-time.

**Phase control toolbox (any timer):** in plain edge-aligned PWM all
channels *rise together* (phase 0; only falling edges move with
duty). Real per-channel phase: (a) **center-aligned + asymmetric
PWM** (TIM1/TIM8: two compare values per channel = independent
rising and falling edges), (b) **combined PWM modes** (channel
pairs), (c) **separate timers chained** master→slave (TRGO→ITR)
with CNT pre-offsets — phase-locked even at integer-ratio
frequencies. All three are register-level; the library will expose
"phase_deg" per output and resolve it.

**Q4 — Pattern / modulation sequences (100% → 5% → …) without CPU
overhead?**
Three mechanisms, best first:

1. **DMA → CCRx (the pro way, zero CPU).** The timer's update (or
   compare) event raises a DMA request; the DMA writes the next
   duty value from a RAM table into CCRx every period. A circular
   table = your pattern loops forever at silicon precision; the
   CPU is not in the loop at all. This is *the same architecture as
   our DAC pipeline* (host computes the table, device plays it) —
   one mental model for AWG and pattern-PWM.
2. **DMA burst (DMAR register).** One request rewrites several
   timer registers in one burst — ARR + CCR1..4 together. This
   buys per-period **frequency** patterns (chirps, spread-spectrum
   dithering) and multi-channel synchronized patterns (the SPWM
   trio of Q3 is exactly this).
3. **Repetition counter + shadow preload + tiny update ISR.**
   Cheapest to build; fine for slow patterns (breathing LEDs,
   soft-start ramps); the ISR cost is one short handler per N
   periods. Keep as the fallback mode only.

Design consequence: a **`SET_PWM_PATTERN`** command shaped exactly
like `SET_DAC_DATA` (host-computed u16/u32 CCR table upload, cursor
echo = progress truth) + a play mode (loop / once / burst-N). Duty
resolution = ARR counts; pattern rate = the output period itself.

---

## 3. DIGITAL INPUTS (LA) — THE SAME-PORT CENSUS

The mechanism (P5, designed in `HARDWARE_EPOCH` §8): a pacing timer's
DMA request reads `GPIOx->IDR` into RAM/SDRAM — all pins of one port
in one atomic sample, zero CPU. **Byte-lane law:** if a group's pins
all live in one byte of the port (bits 0–7 or 8–15), a *byte-wide*
DMA suffices — half the bandwidth, double the record depth of a
16-bit read. Pacing options on this board are plentiful (TIM12/4/5…
whichever is not driving an output at capture time, or a dedicated
one). Realistic rates: live streaming is bounded by the 100 Mbit
Ethernet (≈10 MB/s ⇒ ~10 MS/s byte-wide); record-mode bursts into
SDRAM run far faster (GPIO+DMA on H7 does tens of MHz — the bench
will pin the honest number).

Which ports can field a group (header-reaching, no active load, no
pulls — from §1's census):

| Port | Clean input pins | One-byte lane? | Notes |
|---|---|---|---|
| **H (high byte)** | **PH8, PH9, PH11, PH12, PH13, PH14, PH15 = 7** | ✅ bits 8–15 | LCD FPC nets (open if no LCD); PH10 is our PWM out |
| **D (low byte)** | **PD2\*, PD3, PD4, PD5, PD6, PD7 = 6** | ✅ bits 0–7 | \*PD2 = SD CMD with **10 kΩ pull-up**; PD0/PD1 = SDRAM, excluded — read the byte, mask two bits |
| B (whole port) | PB3, PB4, PB7, PB8, PB9, PB14, PB15 = 7 (+PB5⚠) | u16 only | **conflicts with the PWM plan** (TIM12/16/17 + TIM1N outputs live here) |
| B (low byte) | PB3, PB4, PB7 = 3 | — | PB0/PB1 LEDs, PB2/PB6 QSPI, PB5 backlight |
| I | PI0, PI1, PI2 (+PI3⚠) | 4 max | too few alone |

**Inputs on header pins are 3.3 V logic; the recommended groups
(PH, PD, PB) are 5V-tolerant (FT) pin classes on H743 — verify each
pin against DS12110 Table 7 before probing live 5 V logic, and note
FT applies to inputs, not when the same pin is reconfigured as an
output.**

### The allocation fork (both plans complete and buildable)

**PLAN A — maximum instrumentation (my recommendation).**
PWM keeps Port B, LA takes Port H (+ D as group 2):

| Role | Assignment |
|---|---|
| PWM-A (indep. freq) | **TIM12_CH2 → PB15** (CH1 → PB14 optional same-freq 2nd ch) |
| PWM-B (indep. freq) | **TIM16_CH1 → PB8** |
| PWM-C (indep. freq, complementary pair) | **TIM17_CH1 → PB9, CH1N → PB7** (dead-time pair) |
| PWM-D (advanced group) | **TIM1: CH1 → PA8 ✅ (approved — RS485 sacrificed), CH2N → PB14, CH3N → PB1 (LED2!)** — 3 phased/SPWM outputs, BKIN unused |
| PWM-E (32-bit, existing) | **TIM5_CH1 → PH10** (as today; CH2/CH3 held in reserve) |
| PWM-F (spare pair) | TIM4_CH1/CH2 → PD12/PD13 (if ever needed) |
| **LA group 1 (sync)** | **PH8, PH9, PH11, PH12, PH13, PH14, PH15 — 7 inputs, one byte, unloaded, unpulled** |
| **LA group 2 (sync)** | **PD2–PD7 — 6 inputs, one byte** (PD2 has the SD pull-up; note it in UI) |
| Static digital out | PA0, PA15, PG9, PG10, PG12, PE3, PI0, PI1, PI2, PB0/PB1 (LEDs), PD11… (pick per need; all on headers) |
| Static digital in | any of the LA pins when not capturing + PA0/PA15… |

The one remaining trade inside Plan A: TIM5 grows to CH2/CH3 only
by giving LA back PH11/PH12 (7→5) — Plan A keeps TIM5 single and
lets TIM1 be the phased trio instead. PA8 is approved for TIM1_CH1
(RS485 sacrificed), so the trio is complete.

**PLAN B — LA-max on Port B.** LA = PB3, PB4, PB7, PB8, PB9, PB14,
PB15 (+PB5⚠ = 8 with the backlight caveat), u16 reads; PWM retreats
to TIM5 (PH10/11/12 trio) + TIM12_PH9 + TIM1_PA8⚠. You gain the 8th
LA pin and a PH trio, you lose TIM16/TIM17 (two independent
timebases + the only clean complementary pair) and byte-lane
sampling. Group 2 (Port D) still applies to both plans.

Every pin above is on the two 2×24 expansion headers (HDR1/HDR2);
the full order is in §6.

---

## 4. BOARD IDENTITY & CAPABILITIES — "هر برد خودش رو معرفی کنه"

**What already exists:** the protocol solved the shape of this in
P0. `GET_INFO` returns TLVs — `board_id`, `fw_version`, **`adc_count`**,
**`hw_caps`** (u32), `sdram_bytes` — and `HW_PROTOCOLS` §4 already
legislates *capability-driven, never model-driven*.

**The gap (found this round, exactly your worry):** the C# side
*ignores* it. `EnfDevice.BuildCapabilities` parses `board_id` +
`sdram_bytes`, then **hardcodes the Model string and all three
channels ("PA3/PA6/PF7")**; `TagAdcCount`/`TagHwCaps` are defined
but never read. A 2- or 4-channel board would be presented as this
3-channel one. That is the bug-class you named; the fix is to
finish the descriptor and consume it.

**Descriptor v2 (additive TLVs — unknown tags are skipped, so old
firmware/host pairs keep working):**

| Tag | Name | Content |
|---|---|---|
| 0x40 | `model_name` | char[] human identity, e.g. `"EWB-NANO-FULL V6 · ENF 3CH"` — display only, never logic |
| 0x41 | `adc_pin_names` | NUL-separated pin labels in channel order: `"PA3\0PA6\0PF7"` |
| 0x42 | `pwm_outputs` | per output: `[timer u8][channel u8][pin_code u8][flags u8]` — flags: bit0 complementary pin present, bit1 this pin *is* the N output, bit2 32-bit timer, bit3 advanced (dead-time), bit4 pattern-DMA capable |
| 0x43 | `dio_outputs` | `[count u8][pin_code u8]…` static digital outputs |
| 0x44 | `dio_in_groups` | per group: `[port u8][pin_mask u16 LE][flags u8]` — flags: bit0 hardware-simultaneous, bit1 byte-lane, bit2 has-pulled-pin (PD2!) |
| 0x45 | `dac_channels` | `[count u8][pin_code u8]…` |

`pin_code` = `(port_index << 4) | pin` (A=0…). `hw_caps` gains
coarse bits: **bit4 pwm, bit5 dio_out, bit6 dio_in/LA, bit7
pattern_pwm, bit8 comp_pair** for one-test feature gating.

**Laws that make it true (not decorative):**
1. **Single source of truth on the device:** one `const` board
   table in the port (next to today's `enf_hw[3]`) generates (a)
   the GET_INFO descriptor, (b) the firmware's own validation
   (channel mask ⊆ `(1<<adc_count)−1`, PWM index < pwm_count…).
   A different board = a different table at build time; the
   protocol and the PC software never change.
2. **The host builds the UI from the descriptor, only:** analog
   channel rack = `adc_count` + names; output rack = `pwm_outputs`
   (a board with 5 PWMs shows 5 rows — no phantom controls, no
   greyed ghosts); LA rack = `dio_in_groups` with sync-group
   boundaries drawn; anything absent ⇒ its instrument entry points
   are disabled with the reason ("این برد خروجی PWM ندارد").
3. **Refusals stay honest at both ends:** host validates against
   the descriptor before the wire (local refusal, like today's
   rate window); firmware re-validates (`ERR_PARAM`) from the same
   table. Config parity (effective echo + checksum) extends to
   SET_PWM exactly as SET_ACQ_CONFIG/SET_DAC do today.
4. **Old firmware, new host:** missing v2 tags ⇒ fall back to the
   current hardcoded 3-channel picture — but *labeled as assumed*,
   and only until the device speaks v2.

**New commands this phase adds (designed now, built after your
.ioc):** `0x19 SET_PWM` (per-output: PSC/ARR/CCR host-computed like
the DAC law, duty/phase/dead-time/enable; `ck` + effective echo),
`0x1A SET_PWM_PATTERN` (binary CCR table upload, DAC_DATA-shaped;
loop/once/burst modes), `0x1B SET_DIO` (mask+levels write / read
back). LA capture rides ENF-STREAM as a new session payload type
(byte/u16 IDR records) under the existing START/STOP session law.

---

## 5. THE CubeMX CHECKLIST — FINAL (Plan A, ENF-approved 2026-10-21)

Per the template contract (§9 of HARDWARE_EPOCH): Cube only enables
clocks, pins and DMA plumbing; the library owns all runtime values.
**Enable/change nothing about** ETH, LwIP, USART1, ADC1/2/3, TIM6/8/3,
TIM2/TIM7 (DAC pacers — invisible in Cube, set by the library),
FMC/SDRAM, DAC.

**Add:**
1. **TIM1** — clock on; CH1 (PA8) + CH2N (PB14) + CH3N (PB1) as
   PWM outputs, pins push-pull, Very High speed, no pull.
2. **TIM12** — CH2 on PB15 (CH1 on PB14 only if we drop it from
   TIM1_CH2N — mutually exclusive pin, decide in the lib, not Cube;
   enable CH2 only).
3. **TIM16** — CH1 on PB8.
4. **TIM17** — CH1 on PB9 **and CH1N on PB7**.
5. **TIM5** — keep CH1 on PH10 as-is.
6. **GPIO inputs (LA)**: PH8, PH9, PH11, PH12, PH13, PH14, PH15 +
   PD2, PD3, PD4, PD5, PD6, PD7 — input, no pull, (speed field is
   output-only; leave default).
7. **DMA: add nothing for these timers in CubeMX.** Leave every
   timer's DMA Settings tab empty and do not enable a DMA stream
   interrupt for this phase. DMA1_Stream6/7 and the DMA2 streams are
   *reserved by remaining unused*; the firmware library will create
   its own `DMA_HandleTypeDef`, select the stream, and set
   `Init.Request` (for example `DMA_REQUEST_TIMx_UP`) before
   `HAL_DMA_Init`. That is the DMAMUX binding: DMAMUX routes a
   peripheral request event to the chosen stream. A placeholder
   Cube handle would be unused and, for LA capture, Cube has no
   natural "GPIO IDR as DMA peripheral" object in any case.
8. Leave TIM4 disabled in this pass (the PD12/PD13 spare pair can be
   library-owned later if it is ever needed).

#### 5.1 Exact field-by-field timer settings for this Cube pass

The two timer clock domains must remain **240 MHz** (APB1 timer
clock and APB2 timer clock). Cube is only creating the safe
generated shape; PSC/ARR/CCR are runtime-owned by the library. For
TIM1/TIM12/TIM16/TIM17 use this uniform non-running scaffold:
`Clock Source = Internal Clock`, `Counter Mode = Up`,
`Prescaler = 239`, `Counter Period = 999` (1 kHz at a 240 MHz timer
clock), `Internal Clock Division = No Division (DIV1)`,
`Repetition Counter = 0` where shown, `Auto-reload preload =
Enable`, `One Pulse Mode = Disable`, master TRGO/TRGO2 = `Reset`,
slave/master-slave synchronisation = `Disable`, PWM `Mode = PWM
mode 1`, `Pulse = 0`, `Output compare preload = Enable` where
shown, `Fast Mode = Disable`, polarities `High`, idle states
`Reset`, all timer/DMA NVIC interrupts off, and no timer DMA
entries. Set every new PWM pin in GPIO to Alternate Function
Push-Pull, No Pull, Maximum output speed Very High.

- **TIM1:** Channel1 `PWM Generation CH1` on PA8; Channel2 `PWM
  Generation CH2N` on PB14; Channel3 `PWM Generation CH3N` on
  **PB1** (force PB1 if the solver first chooses PB15, which belongs
  to TIM12); Channel4 `Disable`; Combined Channels `Disable`.
- **TIM12:** Channel1 `Disable`; Channel2 `PWM Generation CH2` on
  PB15.
- **TIM16:** Channel1 `PWM Generation CH1` on PB8. Do not select
  CH1N (PB6 is QSPI_NCS).
- **TIM17:** the single Channel1 dropdown must be `PWM Generation
  CH1 CH1N`; then force PB9 = `TIM17_CH1` and PB7 =
  `TIM17_CH1N`. CH1N is not a second timer channel: both outputs
  come from channel 1/CCR1. If PB7 is orange/yellow, the pin signal
  was assigned manually before its peripheral mode was selected;
  select the combined `CH1 CH1N` mode in the TIM17 panel and both
  pins should turn green.
- **TIM1/TIM16/TIM17 Break & Dead-Time block:** Off-State Run
  (OSSR) `Enable`, Off-State Idle (OSSI) `Enable`, Lock `Off`, Dead
  Time `0` in Cube (the firmware API owns the real dead-time before
  it ever starts an output), Break/Break2 `Disable`, Break Polarity
  `High`, Break Filter `0`, Automatic Output `Disable`. Do not map
  any BKIN pin.
- **TIM5:** leave the existing PH10/`S_TIM5_CH1` configuration and
  its current parameters untouched; the existing library block
  reinitialises TIM5 itself. Do not enable TIM2/TIM7 in Cube (the
  DAC pacers are also library-created), and do not change
  TIM3/TIM6/TIM8 (the ADC pacers and their TRGO=Update settings).

**Do NOT** enable: OSPI/QSPI (PF6–PF9/PB2/PB6 — would fight the flash
*and* PF7=ADC3), SPI4 (PE2–PE6), SPI2 (PB13–PB15 — PB14/15 are ours,
PB13 is CAN), FDCAN (PB12/PB13 reserved), I2C2 (PH4/PH5 reserved),
LTDC/DCMI (the FPC nets now serve LA/PWM), USB (PA11/PA12 stay
dark unless we consciously revive it), USART6 unless RS485 must
live (it would claim PC6/PC7 only — PA8 is the contested one).

Then push the new `.ioc` + generated tree to the branch; the
implementation round (firmware `enf_dio` + descriptor v2 + the C#
racks + mirrors + bench cards) syncs onto it.

#### 5.2 As-submitted audit (project v0.2, 2026-10-21) — the HardFault

ENF submitted `projeh_ocs_fft_v0.2.zip` (the regenerated project). All
Plan A pins/AF, the LA inputs, the reserved-free DMA streams and the
240 MHz timer clocks came out exactly right. But the board died on
entry to the main loop: `CFSR=01000000 HFSR=40000000` = **UFSR
UNALIGNED, escalated**. Forensics (full .ioc/tree diff against the
working snapshot) found the twin *regeneration traps* already
documented in `firmware/enf/README.md` (R243c/R243g), both re-hit:

1. **The trigger.** The generated `MPU_Config()` D2 region
   (0x30000000) reverted to `MPU_TEX_LEVEL0` + `NOT_SHAREABLE`
   (Strongly-Ordered). The `.ioc` had *never* carried the fix — the
   Region-2 TEX/shareable keys were absent, so the working values
   existed only as hand-edited generated code, and this regen
   silently restored the template defaults. First
   `MX_LWIP_Process()` → unaligned header load in D2 → UNALIGNED.
2. **The second mine.** `LWIP_RAM_HEAP_POINTER` reverted
   0x30006000 → 0x30004000 (Cube always restores it) — overlaps the
   ETH RX pool; the boot self-check printed `COLLIDE`.

Also noted (none fatal): TIM17 fast-mode ON, TIM12 TRGO=Update, PB7
at LOW speed, stray I2C FastModePlus bits on PB8/PB9, and Cube's ADC3
DMA moved BDMA→DMA1_Stream5 (matches the stream the library binds
itself; Cube's handle stays unused, same proven pattern as
ADC1/ADC2/DAC). The `DBG_FaultReport` PC/LR/XPSR fields are garbage
by construction (LR read after a normal C call); only CFSR/HFSR can
be trusted.

**Disposition:** the completed + corrected `.ioc` is now tracked at
`firmware/cube/projeh_ocs_fft.ioc` (adds the Region-2 TEX1/shareable
keys so the fix survives every future regen, completes the §5.1
timer parameters, PB7 speed, drops the FMP bits), with the regen
procedure in `firmware/cube/README.md` — including the one lwipopts
line that must be re-applied by hand after every generation. Awaited:
ENF regen + bench boot (log must print `OK`, past `entering-loop`),
then the `enf_dio` round starts.

#### 5.3 As-built confirmation (project v0.21) + R148 shipped

ENF's v0.21 project (regenerated from the corrected `.ioc`) was
audited end-to-end against this document: the D2 MPU region emits
TEX1 + SHAREABLE, the lwIP heap rides the `.ioc` key
(`LWIP_LWIP_RAM_HEAP_POINTER 0x30006000`), and the bench boot is
clean (`MEM_SIZE=16384 OK`, past `entering-loop`) — the HardFault
audit is CLOSED. The Cube-side timer parameters remain the scaffold
defaults by design: PSC/ARR/CCR/BDTR are owned at runtime by the
ENF library, not by the generated init code.

On that base, R148 shipped the first phase of §4: `SET_PWM 0x19`
(host-computed PSC/ARR/CCR + raw DTG + polarity, echo-verified) and
descriptor v2 (tags 0x40–0x42, `hw_caps 0x11F`) in firmware;
`PwmClockSolver`, the caps plumbing and the Digital Output rack
window (built from the descriptor; Apply locked without it) in the
app. The frozen remainder of §4 stays next: `SET_PWM_PATTERN 0x1A`,
`SET_DIO 0x1B`, and per-channel phase (asymmetric center-aligned
TIM1) — the `TagPwmMode` wire field is already reserved.

---

## 6. EXPANSION HEADERS (schematic-derived order)

Two 2×24 headers bring out nearly every free GPIO. Listed top→bottom
as drawn; odd numbers on the A column, even on B (numbers
approximate where the PDF merges two labels into one text run —
confirm on silkscreen):

**HDR1** — A: GND, PF6, PF8, PF10, PC1, PC3, PA0, PA2, PH5, PA4, PA6,
PC4, PB0, PB2, PB11, PH7, **PH9**, **PH11**, PB12, **PB14**, PD11,
PD13, PG3, GND, +3V3 · B: PF7, PF9, RESET, PC2, PH2, PA1, PH4, PA3,
PA5, PA7, PC5, **PB1**, PB10, PH6, **PH8**, PH10, **PH12**, PB13,
**PB15**, PD12, PD15, PI3, GND

**HDR2** — A: +5V_EXT, PC13, PE6, PE4/PE5, PE2, **PB8**, PB6, PB4,
PG14, PG12, PG9, PD6/PD7, PD4/PD5, **PD2**, PC11, PA15, PI3, PI1,
**PH15**, **PH13**, PA12, PA10, **PA8**, PC8, PC6 · B: PI11, PI8,
PE3, **PB9**, **PB7**, PB5, PB3, PG13, PG10, **PD3**, PC12, PC10,
PA14, PI2, PI0, **PH14**, PA13, PA11, PA9, PC9, PC7

Note for the probe hardware: the seven LA-A pins scatter across
both headers (PH9/PH11 on HDR1-A, PH8/PH12 on HDR1-B, PH13/PH15 on
HDR2-A, PH14 on HDR2-B) — a small ribbon harness will want a pin
map printed from this table once silkscreen-verified.

---

## 7. DECISIONS — TAKEN BY ENF (2026-10-21)

1. **Allocation: PLAN A.** LA group 1 = Port H byte (PH8, PH9, PH11,
   PH12, PH13, PH14, PH15); LA group 2 = Port D (PD2–PD7); PWM on
   Port B (TIM12 PB15/PB14, TIM16 PB8, TIM17 PB9+PB7 pair, TIM1 trio,
   TIM5 PH10).
2. **PA8 → TIM1_CH1 approved; RS485 is sacrificed on this board**
   (the SP3485's direction pin becomes our PWM; its 10 kΩ pull-down
   stays as a benign load).
3. **Three-phase = signal-level** (TIM1/TIM5 trios + pattern
   tables); no gate-driver stage on this board.
4. **LCD / camera / touch FPCs will never be populated** in this
   product's life — their nets (PH9/PH11–PH15, PB8/PB9, PD2–PD7…)
   are free tenants for LA/PWM/DIO permanently.

Next: ENF runs the §5 CubeMX pass and pushes the new .ioc; the
implementation round (firmware `enf_dio`, descriptor v2 on both
ends, the C# output/LA racks, mirrors, bench cards) syncs onto it.

---

## 8. R183a SILICON & SCHEMATIC COMPARATIVE STUDY — FREED `PD2..PD7` VS `PH8, PH9, PH11..PH15` FOR TIMER & HARDWARE DEAD-TIME EXPANSION (INVESTIGATION ONLY)

After `R183` moved the STM32H743 Logic Analyzer to pure 7-pin single-port
`GPIOH[15:8]` (`PH8, PH9, PH11..PH15`), `PD2..PD7` became unallocated.
This section records the exact `STM32H743IIT6` (`DS12110` Table 12) +
`EWB-STM32H743-NANO-FULL V6.0` schematic answers to two questions
(**analysis only — no hardware/firmware pin-swap applied**):

### 8.1 Question A — Can Timer PWM or Hardware Dead-Time Run Directly on Freed `PD2..PD7`?

**Answer: NO (`0` timer compare outputs exist on `PD2..PD7` in STM32H743 silicon).**

| Pin | Header | Onboard Load | STM32H743 Timer AF (`AF1/AF2/AF3`) | Other Usable AFs |
|---|---|---|---|---|
| `PD2` | `HDR2-A` | `10 kΩ` pull-up `R22` (`SDMMC1_CMD`) | `TIM3_ETR` (external trigger **input only**, no PWM) | `UART5_RX`, GPIO |
| `PD3` | `HDR2-B` | None | **None** | `USART2_CTS`, `SPI2_SCK`, GPIO |
| `PD4` | `HDR2-A` | None | `HRTIM_FLT3` (fault **input only**, no PWM) | `USART2_DE`, GPIO |
| `PD5` | `HDR2-A` | None | `HRTIM_EEV3` (event **input only**, no PWM) | `USART2_TX`, GPIO |
| `PD6` | `HDR2-A` | None | **None** | `USART2_RX`, `SPI3_MOSI`, GPIO |
| `PD7` | `HDR2-A` | None | **None** | `USART2_CK`, `SPI1_MOSI`, GPIO |

*Note on the rest of Port D:* `TIM4_CH1..CH4` sit on `PD12..PD15` (`AF2`),
where `PD14/PD15` are hardwired to 16-bit FMC SDRAM (`FMC_D0/D1`), `TIM4`
has **no `BDTR` dead-time / no `CHxN`**, and `TIM4` already paces Logic
Analyzer `DMA2` (and `DAC1_OUT2` legacy trigger). Thus freeing `PD2..PD7`
yields **6 static GPIO digital I/O lines** (or a clean `USART2` port),
**not** timer PWM channels.

### 8.2 Question B — What Happens If `PD2..PD7` Take LA (6 Lanes) and `PH8, PH9, PH11..PH15` Are Freed for Timers / Dead-Time?

Unlike `PD2..PD7`, **`Port H` (`PH9, PH11..PH15`) sits directly on `TIM12`,
32-bit `TIM5`, and Advanced 3-Phase Timer `TIM8` complementary (`CHxN`) silicon!**

| Port H Pin | Header | STM32H743 Timer AF | Capability Unlocked if Freed from LA |
|---|---|---|---|
| `PH8` | `HDR1-B` | `TIM5_ETR` (input only) | Static GPIO / `I2C3_SDA` (no PWM output) |
| `PH9` | `HDR1-A` | `TIM12_CH2` (`AF2`) | Duplicate of `PB15` (`TIM12_CH2` already active; no dead-time, no DMA) |
| `PH11` | `HDR1-A` | **`TIM5_CH2` (`AF2`)** | Joins `PH10` (`TIM5_CH1`) + `PH12` (`TIM5_CH3`) + `PI0` (`TIM5_CH4` on `HDR2-B`) -> **full 4-channel 32-bit DMA-capable `TIM5` group** (3-phase SPWM / 4 servos on one 32-bit timer, **no hardware dead-time**) |
| `PH12` | `HDR1-B` | **`TIM5_CH3` (`AF2`)** | 3rd channel of 32-bit `TIM5` (see above) |
| **`PH13`** | `HDR2-A` | **`TIM8_CH1N` (`AF3`)** | **Hardware Dead-Time Low-Side #1** when paired with **`PC6 = TIM8_CH1` (`AF3`, `HDR2-A`)**! (`PC6` goes to `U3` `SP3485` CMOS input `DI` — benign since RS485 is already sacrificed) |
| **`PH14`** | `HDR2-B` | **`TIM8_CH2N` (`AF3`)** | **Hardware Dead-Time Low-Side #2** when paired with **`PC7 = TIM8_CH2` (`AF3`, `HDR2-B`)** — **ELECTRICAL CAVEAT**: `PC7` is wired to `U3` (`SP3485`) receiver output `RO`; when `PA8` (`DE//RE`, `10 kΩ` pull-down `R14`) is LOW, `U3` actively drives `PC7`! Usable **only** if `U3` (`SP3485`) is desoldered/lifted or `/RE` is held HIGH |
| **`PH15`** | `HDR2-A` | **`TIM8_CH3N` (`AF3`)** | **Hardware Dead-Time Low-Side #3** when paired with **`PC8 = TIM8_CH3` (`AF3`, `HDR2-A`)**! (`PC8` is `SDMMC1_D0` with benign `10 kΩ` pull-up `R18` when microSD slot is empty) |

*Why `TIM1` cannot gain hardware Dead-Time from Port H:* `TIM1`'s missing
complementary pins (`PE8..PE13` or `PA7/PA9/PA10`) are hardwired to **FMC
SDRAM**, **Ethernet RMII (`CRS_DV`)**, and **`USART1` host link** — Port H
carries `TIM8_CH1N..3N`, never `TIM1`. Furthermore, `TIM8_TRGO` currently
paces `ADC2` (`CH2` scope), so repurposing `TIM8` for PWM requires moving
`ADC2` trigger to `TIM6_TRGO` (synchronous `CH1+CH2`) or `TIM3_TRGO`
(retired `CH3` pacer).

### 8.3 Engineering Trade-Off Summary

- **Keep Current `R183` Map (LA = 7-pin `Port H`, PWM = 8-pin `ENF_PWM_BOARD`)** — **Recommended unless driving bare half-bridge MOSFET gates directly**:
  - Logic Analyzer keeps **7 pure Hi-Z pull-free channels** (`65,504` pts, 1-byte DMA, `0 ns` skew; avoids `PD2`'s `10 kΩ` SD pull-up and losing the 7th channel).
  - `TIM17` (`PB9 + PB7`) already provides **1 hardware `BDTR` Dead-Time complementary pair**, and `TIM1` (`PA8, PB14, PB1`) provides 3 synchronized channels for 3-input gate drivers / motors.
  - Freed `PD2..PD7` remain available for **6 static GPIO digital outputs (`SET_DIO`)** or auxiliary `USART2`.
- **Swap LA -> `PD2..PD7` (6-pin 1-byte low-IDR DMA, `65,504` pts) & Move `Port H` -> PWM** — **Worthwhile ONLY if multi-leg hardware `BDTR` Dead-Time (`TIM8`) or 4-ch 32-bit `TIM5` is specifically required**:
  - Gains **`TIM5_CH1..CH4`** (`PH10, PH11, PH12, PI0` — 4 synchronized 32-bit PWM/DMA outputs) AND **`TIM8` hardware `BDTR` Dead-Time**: **2 clean complementary half-bridges (`PC6+PH13`, `PC8+PH15` = full H-bridge w/ hardware dead-time)** out of the box, or **all 3 complementary half-bridges (6-switch 3-phase inverter)** if `U3` (`SP3485`) is lifted from `PC7` (plus re-routing `ADC2` TRGO from `TIM8` to `TIM3`/`TIM6`).
  - Costs: LA drops from `7 -> 6` channels and `D0` (`PD2`) carries a `10 kΩ` pull-up to `+3.3 V`.

---

## 9. `R185` Freed `TIM8` & `TIM3` Output Pin Schematic Audit under Shared `TIM6_TRGO` ADC Pacing

With `R185` switching the default STM32H743 3-ADC (`ADC1` `PA3`, `ADC2` `PA6`, `ADC3` `PF10`) pacing architecture to **Shared `TIM6_TRGO` (`adc_pacing == 0`, `0.0 ns` sample-0 skew)** and tucking **Independent Per-ADC Timers (`TIM6` / `TIM8` / `TIM3`, `adc_pacing == 1`)** inside `OscilloscopeWindow`'s `ExpertAdcPacingExpander`, both `TIM8` and `TIM3` are completely idle during normal 1–3 channel oscilloscope acquisition (`ENF_STM32_AdcOwnsAuxTimers() == 0`).

### 9.1 Pin-by-Pin `EWB-STM32H743-NANO-FULL V6.0` Schematic Census for `TIM3` & `TIM8`

| Pin | Header | Timer AF | Board Schematic Net / Load | Verdict |
|---|---|---|---|---|
| **`PB4`** | `HDR2-A` | **`TIM3_CH1` (`AF2`)** | Direct MCU -> header pin (JTAG `NJTRST` released under SWD-only debug) | **100% Clean, Unloaded General-Purpose 16-bit PWM + DMA Output** |
| **`PI2`** | `HDR2-B` | **`TIM8_CH4` (`AF3`)** | Direct MCU -> header pin (`DCMI_D9` / `SPI2_MISO` unpopulated) | **100% Clean, Unloaded Advanced-Timer (`TIM8`) PWM + DMA Output** |
| **`PC6`** | `HDR2-A` | **`TIM8_CH1` (`AF3`)** | Connected to `U3` (`SP3485`) `DI` (high-Z CMOS input; RS-485 transceiver idle) | **Clean Output** (drives high-Z CMOS input only) |
| **`PC8` / `PC9`** | `HDR2-A/B` | `TIM3_CH3/CH4` (`AF2`) or `TIM8_CH3/CH4` (`AF3`) | `SDMMC1_D0/D1` with `10 kΩ` pull-ups `R18`/`R19` to `+3.3 V` | Usable **only when microSD slot is empty** |
| **`PC7`** | `HDR2-B` | `TIM3_CH2` / `TIM8_CH2` | Connected to `U3` (`SP3485`) receiver output **`RO`**; `PA8` (`DE//RE`, `10 kΩ` pull-down `R14`) enables `RO` active push-pull drive when LOW! | **BUS CONTENTION TRAP** unless `U3` is desoldered or `PA8` is held HIGH |
| `PA6`, `PA7`, `PB0`, `PB1` | — | `TIM3_CH1..CH4` / `TIM8_CHxN` | `PA6` = Scope `CH2`; `PA7`/`PB0` = Ethernet RMII `CRS_DV`/`RXD2`; `PB1` = `TIM1_CH3` PWM | **Occupied — Do Not Reassign** |
| `PH13..PH15` | `HDR2` | `TIM8_CH1N..CH3N` | Assigned to 7-channel `Port H` Logic Analyzer (`D4..D6`) per owner mandate | **Occupied by LA — No `TIM8` Complementary `CHxN` Pair Free** |

### 9.2 Wire ABI & Mutual-Exclusion Arbitration Law

- **Why `ENF_PWM_OUTPUT_COUNT = 8` stays fixed on the v3 wire:** `enf_ctl.c` embeds `ENF_PWM_OUTPUT_COUNT * 4` bytes directly inside `GET_INFO`'s fixed binary descriptor, pinned by firmware and C# golden protocol frames (`R148`–`R154`). Existing 8 outputs (`TIM1` `PA8/PB14/PB1`, `TIM2` `PA15/PB3`, `TIM5` `PH10`, `TIM12` `PB15`, `TIM17` `PB9+PB7` hardware dead-time) remain unchanged at indices `0..7`.
- **Clean Ownership Arbitration Hook (`ENF_STM32_AdcOwnsAuxTimers()`):** `enf_stm32_port.c` exports `uint8_t ENF_STM32_AdcOwnsAuxTimers(void)` returning `1` iff the scope is armed/streaming in Expert Independent Per-ADC Timer mode (`adc_shared_tim6 == 0`) with `CH2` or `CH3` enabled, and `0` in default Shared `TIM6_TRGO` mode — providing a deterministic hardware mutex whenever `PB4` (`TIM3_CH1`), `PI2` (`TIM8_CH4`), or `PC6` (`TIM8_CH1`) are driven in a future v4 extended-PWM descriptor without ever colliding with Expert Scope mode.

---

## 10. `R186` Final Practical Engineering Verdict: Keep 8 Clean Outputs (`ENF_PWM_BOARD[8]`) + Exact `CHxN` Polarity Law

Per the owner's strict engineering mandate (`MyResponsev.txt`: **zero IC desoldering / zero board rework, zero risky bus-contention pins such as `PC7` vs `U3`, and no pin-count inflation that adds control complexity without real lab value**):

1. **Do NOT inflate `ENF_PWM_BOARD` with `TIM3`/`TIM8` pins:**
   - The board already provides **8 clean, conflict-free hardware outputs across 5 independent timers** (`TIM1`: `PA8`, `PB14`, `PB1`; `TIM12`: `PB15`; `TIM16`: `PB8`; `TIM17`: `PB9 + PB7` hardware `BDTR` dead-time pair; `TIM5`: `PH10` 32-bit PWM/DMA).
   - Because `PH13..PH15` are permanently assigned to the 7-channel `Port H` Logic Analyzer, `TIM8` has **no accessible complementary `CHx + CHxN` dead-time pair** on this board, and `PC7` (`U3` `SP3485` `RO`) is strictly excluded. Adding single-ended `PB4` (`TIM3_CH1`) or `PI2` (`TIM8_CH4`) would only break the v3 `GET_INFO` 8-row wire ABI and create mutual-exclusion friction with `OscilloscopeWindow`'s Expert Independent Per-ADC Timers (`TIM6`/`TIM8`/`TIM3`) while adding zero new capability class. Keeping `TIM8` and `TIM3` dedicated to auxiliary internal/ADC pacing is the cleanest, safest engineering architecture.
2. **Exact Silicon Polarity Law for the 3 `CHxN` Outputs (`PB14 = TIM1_CH2N`, `PB1 = TIM1_CH3N`, `PB7 = TIM17_CH1N`):**
   - **Standalone Active-High Positive Duty (`0..100%`) Already Works Out of the Box (`enf_stm32_port.c:2166-2189`):** When `PB14` or `PB1` runs standalone (`CCxE = 0, CCxNE = 1`) with `BDTR.OSSR = 1` + `BDTR.MOE = 1` and `OCPolarity = HIGH, OCNPolarity = HIGH` (`Invert = 0`), RM0433 Table 325 drives **`OCxN = OCxREF`** directly! Thus `Duty = 25%` produces a **true `25%` HIGH (`+3.3 V`) / `75%` LOW (`0 V`) positive-polarity waveform** — NOT `75%` inverted!
   - **Phase Alignment Relative to `PA8` (`TIM1_CH1`) When Used Together on `TIM1`:** In upcounting `PWM1` (`CNT < CCR`), `OCxREF` starts HIGH at `CNT = 0` on both `PA8` (`CH1`) and standalone `PB14`/`PB1` (`CH2N`/`CH3N` with `CCxE = 0, OSSR = 1`). Only when **both** halves of the **same** channel (`PB9 = TIM17_CH1` AND `PB7 = TIM17_CH1N`, i.e., `CC1E = 1 && CC1NE = 1`) are simultaneously enabled as a complementary half-bridge pair does hardware `BDTR` invert `OC1N = !OC1REF + dead-time`. And whenever an inverted waveform (`Invert = 1`) is explicitly requested on a standalone `CHxN` row, `enf_stm32_port.c` switches `CCxNP` cleanly (`100% - duty` if phase-inversion at `CNT = 0` is desired).



