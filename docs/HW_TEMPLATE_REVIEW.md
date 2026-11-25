# ENF OcsFFT — Hardware Template Review v0.1 (R242c — item ① retracted in R242d)

**Scope (ENF's order):** ① read the board PDFs completely (`pdf/`), ②
cross-check the CubeMX configuration against the board, ③ report every
needed change. **The HAL/project files are never touched by me** — every
fix below is a CubeMX change for ENF to apply (or a USER-CODE paste).

**The board (from the schematic + user manual, both read in full):**
**EWB-STM32H743-NANO FULL V6.0** (kavirElectronic) — STM32H743IIT6
LQFP176 @480 MHz · **LAN8720A** PHY (25 MHz crystal on the PHY, REFCLK
loopback to PA1) + HR911105A magjack · **MT48LC16M16A2P-6A** SDRAM
(32 MB, 16M×16, 166 MHz grade) on FMC SDNE0/SDCKE0 · **CP2104**
USB-serial on **USART1 (PA9/PA10)** with RX-TX jumpers · RS485 on
**USART6** (since board V5 — so PA2/PA3 are FREE) · CAN1 (SN65HVD230) ·
W25Q64 QSPI + SPI flash (no conflict since V6) · LCD FPC40/50, touch,
SD, USB OTG (unused by us).

---

## 1. VERIFIED CORRECT (config ↔ schematic ↔ datasheet)

| Item | Config | Verdict |
|---|---|---|
| MCU/package | STM32H743IITx LQFP176 | ✓ matches |
| **Ethernet RMII** | PA1 REF_CLK (input — the PHY's 25 MHz crystal + internal PLL drives it; **no MCO needed, correctly not configured**), PA2 MDIO, PA7 CRS_DV, PC1 MDC, PC4 RXD0, PC5 RXD1, **PB11 TX_EN**, PG13 TXD0, PG14 TXD1 | ✓ **all nine match the schematic's RMII bundle exactly** (the netlist ties TX_EN to PB11 — pin 80; PG11's TX_EN tag is just an unused alternate) |
| PHY reset | PB10 = GPIO output "ETH_RST" | ✓ matches the `PB10→ETH_RST` net (LAN8720 nRST) |
| lwIP | `NO_SYS=1`, NETCONN/SOCKET off, **DHCP off, static 192.168.1.10/24** | ✓ exactly our design (bare-metal raw API, static bench IP) |
| ETH IRQ + hardware checksum offload | on | ✓ (TX-complete IRQ + checksums — the throughput path) |
| **Control UART** | USART1 = PA9/PA10, 8N1, **1 Mbaud**, TX+RX, **RX with DMA** | ✓ the CP2104 — our command plane; 1 Mbaud is fine (CP2104 does 2 M; the protocol is baud-agnostic, the C# side matches whatever GET_INFO reports) |
| FMC SDRAM pins | PC0 SDNWE, PD14/PD15/PD0/PD1 (D0-D3), PD8-PD10 (D13-D15), PE7-PE15 (D4-D12), PE0/PE1 NBL, PF0-PF5 (A0-A5), PF11 SDNRAS, PF12-PF15 (A6-A9), PG0-PG2 (A10-A12), PG4/PG5 BA0/BA1, PG8 SDCLK, PG15 SDNCAS | ✓ all 32 data/address/control pins match the board |
| **SDRAM CS/CKE** | PC2_C = SDNE0, PC3_C = SDCKE0 | ✓ **the schematic nets tie `FMC_SDNE0` to pin 34 (PC2_C) and `FMC_SDCKE0` to pin 35 (PC3_C)** — proven twice: net-label coordinates + ENF's passing read-back (the R242c pin claim was retracted in R242d — see §2①) |
| SDRAM geometry | 9 column bits, CAS3, burst read, sensible timings | ✓ MT48LC16M16A2 = 13 row × 9 col × 4 banks × 16 = 32 MB |
| ADC channel | `ADC_CHANNEL_15` = **PA3** (ADC1_INP15) | ✓ a genuinely free pin on this board (RS485 moved to USART6 in board V5; PA3 rides the extension connector) |
| ADC DMA | DMA1_Stream1, circular, halfword, request ADC1 | ✓ the correct stream for ADC1 |
| ADC trigger | TIM6 TRGO (update), rising edge | ✓ the right rate source — our library owns the period at runtime |
| DAC | dual channel PA4/PA5 (the board's STM_DAC pins), TIM2/TIM4 triggers | ✓ the P4 AWG path, pre-wired — pins match |
| LED | PB0 GPIO out | ✓ |
| printf | `__io_putchar` → huart1 (CP2104) | ✓ bring-up friendly; the C# control link skips all non-ENF bytes by resync (the concealment law holds), and the one-way command plane is unaffected |
| Hook points | all `MX_*` inits in main, USER-CODE blocks intact, `MX_LWIP_Init()` called | ✓ the `ENF_Attach`/`ENF_Poll` hooks drop straight in |

## 2. MUST FIX (in CubeMX — two critical items; ① below is RETRACTED)

### ① ~~SDRAM chip-select pins~~ — RETRACTED (R242d): the template is CORRECT, no pin change

**Withdrawn — ENF's pushback was right, and this error is mine.** He
reported his write/read test passing as configured, so everything was
re-verified from scratch. The R242c claim rested on two mistakes, both
now on the record:

- **Schematic re-read (net labels by coordinates):** `FMC_SDNE0` sits
  on MCU pin **34 = PC2_C**, `FMC_SDCKE0` on pin **35 = PC3_C**. What
  fooled me: the MCU symbol (drawn for a generic STM32F429IG — this
  board family's reference part) *names* its pins "PH3/FMC_SDNE0 44"
  and "PH2/FMC_SDCKE0 43" — that is the pin's alternate-function
  label, **not** its wiring. The actual net on PH3 (pin 44) is
  **KEY0 — the wakeup button**; PH2 (pin 43) is a free line to the FPC
  header. Applying the old fix would have moved the RAM's chip-select
  onto a push-button.
- **Package fact:** on LQFP176, PC2_C/PC3_C are the **only** bonded
  versions of PC2/PC3 (there is no separate PC2/PC3 pin on this
  package) — valid, ordinary pins, and a common home for SDRAM CS/CKE.
  That is exactly why CubeMX offered them for STM32H743IITx. The
  "BGA-only" claim was wrong.

**Empirical proof:** ENF's read-back walks the real bus (invalidate →
bus reads — the SDRAM sits behind a cacheable MPU region and his
invalidate is correctly placed) and returns the written pattern —
impossible unless the DRAM chip, its CS/CKE wiring, the address/data
path and the refresh are all alive. Two errata-sheet footnotes for
these exact pins, both harmless here: Pxy_C pin current is limited to
**1 mA** (they only drive the DRAM's CS/CKE inputs), and Ethernet
**MII** is unavailable on packages with PC2_C/PC3_C (we use RMII).

### ② ADC kernel clock is out of specification

The generated `adc.c` carries `ClockPrescaler = ADC_CLOCK_ASYNC_DIV1`
on a **75 MHz** kernel (PLL2P) → fADC = 75 MHz. The H743 datasheet cap
is **36 MHz** (Y rev; 50 MHz absolute best-case V rev) — and 16-bit
3.6 MS/s needs exactly **36.000 MHz**. The same PLL2 is also below its
own minimum: VCO2 = 12.5 MHz × 12 = **150 MHz** (the PLL2 VCO range is
192–836 MHz). And to pre-answer "but it runs": it runs the way any
overclock runs — silicon tolerance at room temperature; a measurement
instrument's accuracy guarantee starts at the spec.

**Fix (CubeMX → Clock Configuration, PLL2):** **M2 = 5 · N2 = 72 ·
P2 = 10** → VCO2 = 360 MHz (in range) → **ADC kernel = 36.000 MHz
exactly**, prescaler stays DIV1. (A quick-but-dirty alternative — keep
75 MHz and set the ADC prescaler to /2 → 37.5 MHz — is out-of-spec on
Y-rev silicon and slightly over the 16-bit rating; the PLL2 rebuild is
the honest fix and takes the same minute.)

### ③ FMC kernel clock is out of specification

The kernel source is left at its default = **HCLK → FMCFreq = 240 MHz**
(the FMC kernel cap is **200 MHz**, RM0433 §8.5.8 Table 51), and with
`SDClockPeriod = /2` the SDRAM clock is **120 MHz** (the FMC SDRAM cap
is **100 MHz**, H743 datasheet §3.15). The -6A RAM accepts a 166 MHz
clock, so the chip is not the limiter — the MCU's FMC is. At 120 MHz
two of the programmed cycle counts also fall under the -6 grade's own
ns-minimums (RowCycle 7 cyc = 58.3 ns vs ~60 ns tRC; RP 2 cyc =
16.7 ns vs 18 ns tRP); at 90 MHz every count is comfortable. The
passing test is real — it proves tolerance, not spec.

**Fix (same PLL2 screen):** set **PLL2 R = 2 → 180 MHz**, then in the
kernel-clock muxes choose **FMC kernel clock = PLL2R** (today it is
HCLK) → SDCLK = 180/2 = **90 MHz**. Both caps satisfied, CAS3 and all
timing counts stay exactly as written (each cycle simply becomes
longer/safer), and the bandwidth still dwarfs the stream's worst case.

## 3. SHOULD FIX (functional, not boot-blocking)

### ④ ADC `ContinuousConvMode = ENABLE` contradicts the TIM6 trigger

**Applied by ENF (2026-09-28, the R242d exchange) ✓ — lands in the next
upload.** With CONT=1, the first TIM6 edge starts the ADC and it then
**free-runs at the ADC's maximum rate**, ignoring the timer — the rate
ladder would be uncontrollable. `ContinuousConvMode = DISABLE` it is (keep
`ExternalTrigConv = T6_TRGO`, rising): each TIM6 edge = exactly one
conversion, and the rate = the TIM6 period our library sets.

### ⑤ TIM6 has no period (defaults → ~3.66 kS/s)

Not a bug — our library rewrites PSC/ARR at runtime — but for a sane
"runs" default now: **PSC = 23 (10 MHz tick) · ARR = 9 → 1 MS/s**.

### ⑥ Linker SDRAM region

`SDRAM ORIGIN = 0xC0100000 LENGTH = 32768K` — the RAM is 32 MB at
**0xC0000000** (FMC SDRAM Bank 1 = 0xC0000000 with SDNE0); as written
the region's last 1 MB lands past 0xD0000000 in an unmapped bank.
Nothing links into SDRAM today, so it is harmless — but correct it to
`ORIGIN = 0xC0000000, LENGTH = 32768K` when convenient. (Our library
addresses the SDRAM at runtime; we never need linker placement.)

## 4. NOTES (no action now)

- **The control UART is the onboard CP2104** — the same USB cable that
  powers printf carries the command plane (CP2104 TXD → PA10 RX).
  No external adapter exists in this design at all. The §11 "2 Mbaud
  adapter" question is dissolved; 1 Mbaud stands.
- **PHY address**: the LAN8720's PHYAD0 strap reads address 0 by
  default on this board; if the link refuses to come up at P0, address
  1 is the one-line thing to try (I will say exactly where when it
  matters).
- **lwIP buffers** (MEM_SIZE / PBUF_POOL for 1472-byte datagrams at
  stream rates) get their exact values at P0 — Cube-settings, applied
  by ENF, never file edits.
- **Free analog pins for the channel plan (verified against DS12110 in
  R249):** PA3 ✓ (ADC1_INP15, in use as CH1), **PA6 (ADC1_INP3 — a FAST
  channel; free, camera header only)** and **PB1 (ADC1_INP5 — a FAST
  channel; free)** are the only other genuinely free ADC-capable pins —
  the complete 3-channel set. Everything else ADC-capable is taken:
  PA0 (KEY1 button), PA1 (ETH REF_CLK), PA2 (ETH MDIO — free of the
  old RS485 since board V5, but the RMII bundle owns it), PA4/PA5 (the
  DAC pair), PA7 (ETH CRS_DV), PB0 (the LED), PC0 (FMC SDNWE), PC1
  (ETH MDC), PC2_C/PC3_C (FMC SDNE0/SDCKE0 — the R242d retraction; an
  earlier revision of this line wrongly listed them as free), PC4/PC5
  (ETH RXD0/RXD1). Fast-channel facts (DS12110 Rev 10 note 4): the
  fast channels are PF3, PF5, PF7, PF9, PA6, PC4, PB1, PF11, PF13;
  ADC3's direct pads are PC2_C/PC3_C (taken here). The ADC3-side map
  for the simultaneous phase lands with the 3-channel round — see
  HARDWARE_EPOCH §12 (R249).
- The `esp32-*` folders inside the rar are unrelated leftovers —
  ignored, and the extracted template tree is gitignored (only
  `firmware/enf/` — our library — ever gets committed).
- The root `projeh_ocs_fft_v0.1.rar` stays in the repo verbatim as the
  delivery record (the archive check now whitelists exactly that
  root-level pattern and nothing else).
- **About the SDRAM test itself (R242d finding — no Cube action
  needed):** the read-back proves the chip, wiring and refresh are
  real, but the `HAL_SDRAM_Write_DMA` call is currently a silent
  no-op: **no DMA channel is linked to `hsdram1`** (no
  `__HAL_LINKDMA` anywhere in the project; the only DMA is
  `hdma_adc1`), so `hsdram1.hdma == NULL` — and on H7 the NULL writes
  land harmlessly in ITCM at 0x00000000 (mapped RAM): nothing crashes,
  nothing transfers. The pattern the test prints is real DRAM content
  written by the earlier `HAL_SDRAM_Write_32b` runs (DRAM keeps it
  across resets; only a power cycle clears it). To watch the write
  path live, un-comment the `Write_32b` line or vary the pattern per
  run (mix in `HAL_GetTick()`); our P0 library brings its own DMA
  setup anyway.

## 5. THE VERIFICATION (after ②③ — the pin part is already proven)

Your test has already closed the hardest gate: the read-back walks the
real bus and returns the pattern, so chip, wiring (PC2_C/PC3_C) and
refresh are all alive. After the two clock fixes, re-run the same
test:

1. the same clean read-back — now with SDCLK at 90 MHz, every
   programmed timing comfortably inside spec;
2. `end_t` stays a no-op number until a DMA is actually linked to
   hsdram1 (see the R242d note in §4) — not a failure, just don't read
   it as a transfer time;
3. optional ADC liveness while in there: TIM6 PSC=23/ARR=9 (1 MS/s),
   finger on PA3, watch the DMA buffer fill with mains hum.

Green read-back after ②③ is the exit gate for this round — then **P0
opens**: the Python protocol twin + host C tests first, then
`firmware/enf/` (the library skeleton: `ENF_Init`/`ENF_Attach`/
`ENF_Poll` hooks into the USER-CODE blocks), then the C# links, then
the loopback card on your bench.


## 7. R243b — THE MISSING BRING-UP (why the link LEDs stayed dark)

ENF uploaded his own working Ethernet exercise (**T2_TestLwIP**, same
board, same PHY, same lwIP v2.1.2/CubeFW H7 V1.12.1 — `helper.rar`) and
it was read line-by-line against this template. The template's ETH
*configuration* was verified correct in §1 — but configuration is not
bring-up. Three things the template never does, all three of which the
working project does:

1. **The PHY hardware reset sequence.** PB10 (`ETH_RST`, LAN8720A nRST)
   is configured as a GPIO output — and then nothing ever drives it.
   The working project's proven sequence, in USER CODE 2, BEFORE
   `MX_LWIP_Init()`: nRST **LOW → 500 ms → HIGH → 2000 ms** (PHY boots
   its 25 MHz oscillator/PLL and finishes auto-negotiation). While nRST
   is asserted the PHY generates no REF_CLK and ignores MDIO — so every
   ETH access before the sequence is dead and the RJ45 link LEDs stay
   dark. **This was the root cause of the dead bench.**
2. **`MX_LWIP_Init()` must run AFTER the reset sequence** — the working
   project un-checks Cube's auto call (Project Manager → Advanced
   Settings → LWIP → Generate Call = off) and calls it from USER CODE 2.
3. **`HAL_ETH_Start_IT(&heth)`** right after `MX_LWIP_Init()` — the
   bare-metal Cube layout configures the MAC but never starts it; the
   start is the application's job (heth is declared in `lwip.h`).
4. **The ETH pin map was never generated** (ENF's own discovery, on the
   bench: «پین مپ به صورت پیش‌فرض انجام نمی شد») — the template's
   generated code carried no `HAL_ETH_MspInit`, so the RMII pins never
   reached their AF11 function. His manual `HAL_ETH_MspInit` in USER
   CODE 0 (clocks + the nine RMII pins as AF_PP very-high + ETH_IRQn)
   is what finally lit the LEDs. It stays; if Cube is ever regenerated
   and the linker reports a duplicate `HAL_ETH_MspInit`, delete one.
5. **`MX_LWIP_Process()` must run every while(1) iteration** — with the
   interrupt-driven H7 RX path the IRQ only queues frames; the actual
   delivery happens in `MX_LWIP_Process()` (ethernetif_input +
   sys_check_timeouts). Symptom of its absence: link LEDs ON, ping to
   the device times out (no ARP replies).
6. **THE lwIP HEAP COLLIDES WITH THE ETH RX POOL (R243c — the silent
   hang).** The template's generated `lwipopts.h` line:
   `#define LWIP_RAM_HEAP_POINTER 0x30004000` — but `.Rx_PoolSection`
   (12 × ~1552 B, `ETH_RX_BUFFER_CNT=12`, `ETH_RX_BUFFER_SIZE=1536`)
   spans ~`0x30000100..0x300049C0` in D2 SRAM: **the heap starts
   ~2.8 KB INSIDE the RX pool**. The first real traffic writes the RX
   buffers over the heap's freelist → `MX_LWIP_Process()` never
   returns — a completely SILENT hang right after boot (no `alive`,
   no HardFault print). ENF's own working project had already fixed
   exactly this (his breadcrumb: «قبلاً 0x30004000 بود»). **The fix is
   one line** in `LWIP/Target/lwipopts.h`: `0x30004000` →
   **`0x30006000`** (clear of the pool, inside the non-cacheable D2
   region), plus his proven USER-CODE-1 sizes block (`MEM_SIZE 16K`,
   `PBUF_POOL_SIZE 32`, …) — the template otherwise runs lwIP's
   default 1600-byte heap. Caveat: line 59 is Cube-GENERATED (not in a
   USER CODE block, and no CubeMX setting exposes it) — if Cube ever
   regenerates `lwipopts.h`, re-apply the value; the sizes block rides
   in `USER CODE 1` and survives regen.
7. **THE D2 MPU REGION IS STRONGLY-ORDERED — THE ROOT CAUSE OF THE
   HANG (R243g, caught by the fault printers).** The template's
   generated `MPU_Config` region 2 (D2 SRAM 0x30000000, 512 KB) is
   **TEX Level 0 + Not-Shareable + Not-Cacheable + Not-Bufferable =
   Strongly-Ordered memory** — device-class memory where EVERY
   unaligned access is architecturally forbidden. lwIP parses headers
   with naturally unaligned word reads (e.g. the IP source address at
   payload+14+12 ≡ 2 mod 4) → the FIRST frame processed by
   `MX_LWIP_Process()` raises **UFSR.UNALIGNED → HardFault (FORCED)**,
   silently (the stock handlers are `while(1)` with no print, SysTick
   dies with everything). Instrumented evidence on the bench:
   `CFSR=01000000 HFSR=40000000` seconds after loop entry. The working
   project's region (same address range) is **TEX Level 1 + Shareable =
   Normal non-cacheable** — unaligned allowed, never faults. **The fix
   is one CubeMX setting** (CORTEX_M7 → Region 2: Type Ext Field =
   Level 1, Is Shareable = Yes; keep non-cacheable/non-bufferable).
   This closes the whole bench saga: run-1's "alive forever" was simply
   no frame ever being parsed; every freeze after `MX_LWIP_Process` was
   added was this fault. **VERIFIED ON THE BENCH (15:39, 2026-09-29):
   after the TEX1+Shareable change — no fault print, `alive` every
   second, `ping 192.168.137.2` green (TTL=255, <1 ms).** The full
   reusable recipe (all seven traps + the debugging toolkit) is now
   [`ETH_BRINGUP.md`](ETH_BRINGUP.md), written to ENF's order. (My own adapter-README checklist already named
   "TEX level 1" from the working-project study — the verify step was
   skipped; the lesson is recorded.)

Also verified matching (no action): RMII pin set identical to §1,
PHY address **0** (the working project reads it at 0), ETH IRQ on,
static IP without DHCP, HSE 25 MHz, SYSCLK 480/HCLK 240, D-cache+I-cache
ON with the **non-cacheable shareable MPU region over D2 SRAM
(0x30000000, 512 KB, TEX 1)** carrying the descriptors, the RX pool and
the lwIP heap (`LWIP_RAM_HEAP_POINTER = 0x30006000`) — the template's
memory layout must satisfy the same checklist (see
`firmware/enf/README.md`).

**Adapter support (committed in R243b):** the proven sequence now lives
in the ENF adapter as `ENF_STM32_PhyReset()` (32/32 host stub tests) so
the timing cannot be mistyped; the integration order is in
`firmware/enf/README.md`.
