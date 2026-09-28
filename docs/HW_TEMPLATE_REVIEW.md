# ENF OcsFFT — Hardware Template Review v0.1 (R242c)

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
| SDRAM geometry | 9 column bits, CAS3, burst read, sensible timings | ✓ MT48LC16M16A2 = 13 row × 9 col × 4 banks × 16 = 32 MB |
| ADC channel | `ADC_CHANNEL_15` = **PA3** (ADC1_INP15) | ✓ a genuinely free pin on this board (RS485 moved to USART6 in board V5; PA3 rides the extension connector) |
| ADC DMA | DMA1_Stream1, circular, halfword, request ADC1 | ✓ the correct stream for ADC1 |
| ADC trigger | TIM6 TRGO (update), rising edge | ✓ the right rate source — our library owns the period at runtime |
| DAC | dual channel PA4/PA5 (the board's STM_DAC pins), TIM2/TIM4 triggers | ✓ the P4 AWG path, pre-wired — pins match |
| LED | PB0 GPIO out | ✓ |
| printf | `__io_putchar` → huart1 (CP2104) | ✓ bring-up friendly; the C# control link skips all non-ENF bytes by resync (the concealment law holds), and the one-way command plane is unaffected |
| Hook points | all `MX_*` inits in main, USER-CODE blocks intact, `MX_LWIP_Init()` called | ✓ the `ENF_Attach`/`ENF_Poll` hooks drop straight in |

## 2. MUST FIX (in CubeMX — the three critical items)

### ① SDRAM chip-select pins are on pins that do not exist on this package

`FMC_SDNE0` → **PC2_C** and `FMC_SDCKE0` → **PC3_C** — the `_C` pins
exist **only on BGA packages**. On LQFP176 — and wired on this board —
they are **PH3 (SDNE0)** and **PH2 (SDCKE0)** (schematic pins 44/43).

**Consequence:** the SDRAM has no chip-select and no clock-enable —
every SDRAM access goes into the void. The board "runs" (your alive
heartbeat), but the SDRAM data path is dead: your
`HAL_SDRAM_Write_DMA`/`ReadSdram` test cannot be reading real data back.

**Fix (CubeMX → Pinout):** click **PH3 → FMC_SDNE0** and **PH2 →
FMC_SDCKE0**; delete the PC2_C/PC3_C assignments. (Bonus: PC2/PC3 stay
free as future ADC channels.)

### ② ADC kernel clock is out of specification

The generated `adc.c` carries `ClockPrescaler = ADC_CLOCK_ASYNC_DIV1`
on a **75 MHz** kernel (PLL2P) → fADC = 75 MHz. The H743 datasheet cap
is **36 MHz** (Y rev; 50 MHz absolute best-case V rev) — and 16-bit
3.6 MS/s needs exactly **36.000 MHz**. The same PLL2 is also below its
own minimum: VCO2 = 12.5 MHz × 12 = **150 MHz** (the VCO range is
192–960 MHz).

**Fix (CubeMX → Clock Configuration, PLL2):** **M2 = 5 · N2 = 72 ·
P2 = 10** → VCO2 = 360 MHz (in range) → **ADC kernel = 36.000 MHz
exactly**, prescaler stays DIV1. (A quick-but-dirty alternative — keep
75 MHz and set the ADC prescaler to /2 → 37.5 MHz — is out-of-spec on
Y-rev silicon and slightly over the 16-bit rating; the PLL2 rebuild is
the honest fix and takes the same minute.)

### ③ FMC kernel clock is out of specification

`FMCFreq = 240 MHz` (HCLK3) — the FMC kernel cap is **200 MHz** — and
with `SDClockPeriod = /2` the SDRAM clock would be **120 MHz** (the
FMC SDRAM cap is **100 MHz**). The -6A RAM grade would tolerate 120,
but ST does not promise it.

**Fix (same PLL2 screen):** set **PLL2 R = 2 → 180 MHz**, then in the
kernel-clock muxes choose **FMC kernel clock = PLL2R** → SDCLK = 180/2
= **90 MHz** — in spec, and still far more SDRAM bandwidth than the
stream needs. (If you deliberately want the vendor-blessed 120 MHz,
that is your call — but the 240 MHz kernel exceeds the 200 MHz cap
regardless, so the kernel source must change either way.)

## 3. SHOULD FIX (functional, not boot-blocking)

### ④ ADC `ContinuousConvMode = ENABLE` contradicts the TIM6 trigger

With CONT=1, the first TIM6 edge starts the ADC and it then **free-runs
at the ADC's maximum rate**, ignoring the timer — the rate ladder would
be uncontrollable. **Set `ContinuousConvMode = DISABLE`** (keep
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
- **Free analog pins for P2** (the channel plan): PA3 ✓ (CH15, in use),
  PC2, PC3 (free), PA6 (INP3, free — camera header only), PB1 (INP5,
  free), PA4/PA5 (reserved for the DAC), PA0 (**avoid — the KEY1
  button**), PB0 (**avoid — the LED**), PC0/PC1/PC4/PC5 (taken by
  FMC/ETH). The ADC3-side map lands with P2.
- The `esp32-*` folders inside the rar are unrelated leftovers —
  ignored, and the extracted template tree is gitignored (only
  `firmware/enf/` — our library — ever gets committed).
- The root `projeh_ocs_fft_v0.1.rar` stays in the repo verbatim as the
  delivery record (the archive check now whitelists exactly that
  root-level pattern and nothing else).

## 5. THE VERIFICATION (after applying ①②③ — your existing test is the proof)

Your `main.c` USER CODE already contains the perfect smoke test
(`Generate_number` → `HAL_SDRAM_Write_DMA` → `SCB_InvalidateDCache` →
`ReadSdram`). After the fixes, re-run it and expect:

1. `printf("write end_t :%d")` — a sane DMA timing number;
2. **`ReadSdram` printing back the exact generated pattern** — with the
   old PC2_C/PC3_C config this could never match (no CS/CKE); with
   PH2/PH3 it must, every word;
3. the `alive` heartbeat continuing (it always did — the CPU was fine;
   it was the SDRAM that was unreachable).

That green readback is the exit gate for this round — then **P0
opens**: the Python protocol twin + host C tests first, then
`firmware/enf/` (the library skeleton: `ENF_Init`/`ENF_Attach`/
`ENF_Poll` hooks into the USER-CODE blocks), then the C# links, then
the loopback card on your bench.
