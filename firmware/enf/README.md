# firmware/enf — the ENF acquisition library (P1: the wire protocols + the ADC engine)

### Observed ADC STOP prefix (R523)

Ports rebuilt against the appended optional `engine_freeze64` hook may stop
pacing/DMA and expose an observed common 64-bit cursor and already-observed
overwrite. STOP/MAXPERF then account the shared grid, align complete K
windows, and submit the tail before their response; MAXPERF also submits the
ended session's EOS after the response. A HAL error or stale cursor returns
BUSY and latches an unknown-hardware-state fault: no uncertain sample reads,
no success EOS, and no new START/MAXPERF until **complete device and port
reinitialization** (normally reset the board). Ordinary non-MAXPERF LA is not
blocked by this flag. `ENF_Init` clears the software flag but alone does not
prove hardware reset; integrators must reinitialize the port as well.

The hook changes the C struct layout, so old ports need recompilation and
zero-initialization of the appended field; it does not change the negotiated
ADC sample wire format. Ports with no hook keep the previous ordering and
known tail limitation. STOP success reports a *sampled NDTR prefix*, not an
atomic physical freeze or guaranteed network/Scope delivery. Late conversions,
whole missed DMA laps and real cache/IRQ/HAL behavior require board evidence.
See [`AdcStopDrainProbe`](../../tools/AdcStopDrainProbe/README.md).

The library-centric firmware for the STM32H743IIT6 board (EWB-STM32H743-NANO
FULL V6.0). **ENF passes handles only** — the library never touches HAL or
lwIP itself, so the same sources build in the host C tests on the PC and
will port to the G/F series (and an FPGA) unchanged.

Wire contract: `docs/HW_PROTOCOLS.md` v1.3 — pinned byte-exact by the
golden twin `tools/mirrors/mirror_hw_proto.py` and the host C tests.

P0 scope: the complete ENF-CTL command plane (serial, PC→device) and the
transport-neutral ENF-STREAM encoder. UDP remains the default; additive
`SET_STREAM_TRANSPORT` (`0x2B`) can select the TCP stream on board port
50001. Both paths carry the same ENFS packets; TCP records use a 2-byte
little-endian length prefix. The sample source is the deterministic **P0
pattern** (fw version `-p0`); the ADC engine replaces it in P1 through the
same `sample_fn` hook.

## Files

| File | Role |
|---|---|
| `enf.h` | the public API (port vtable, config, device) — the only header to include |
| `enf_internal.h` | internals shared by the .c files |
| `enf_crc.c` | CRC-16/MODBUS |
| `enf_config.c` | effective-config model: atomic apply, timer-ladder rate resolution, canonical echo + checksum |
| `enf_pack.c` | window wire sizes + the P0 pattern source |
| `enf_stream.c` | the six packers + transport-neutral ENFS packet/chunk emitters + the data batch |
| `enf_ctl.c` | the command parser (resync, bounded) + dispatcher (cache, gates) |
| `enf_dac.c` | R282m: the AWG command core (SET_DAC arm/append/complete + the state echo) — portable, no registers |
| `enf_fft.c` | the hardware-FFT config/results plane (R280) |
| `enf_device.c` | `ENF_Init` / `ENF_Poll` |
| `enf_stm32_port.c/.h` | **the only HAL/lwIP file** — UART1 DMA RX, UDP/TCP ENFS send paths, DWT µs clock |
| `tests/test_host.c` + `tests/run.sh` | host C core (849/849) + STM32 port stubs (423/423) vs twin-generated `tests/enf_goldens.h` — never hand-edit |

## Integrating into the Cube project (ENF's machine — HAL files untouched)

**The Ethernet bring-up law:** the complete, board-agnostic recipe
(all seven traps of the 2026-09-29 bench saga + the debugging toolkit)
now lives in [`docs/ETH_BRINGUP.md`](../docs/ETH_BRINGUP.md) — keep it
beside any new board project. The short form (R243b–R243g, same board,
same PHY): the LAN8720A needs a
hardware reset sequence BEFORE lwIP comes up, and the MAC must be
started explicitly. `MX_LWIP_Init()` must therefore run from USER CODE 2
(not from Cube's generated call list, which fires before any user code):

1. **STM32CubeIDE**: copy the whole `enf/` folder next to `Core/` in the
   project, then *Project Properties → C/C++ Build → Settings → MCU GCC
   Compiler → Includes* add `enf` (and `enf` is already found for the
   adapter's includes of `usart.h`/`lwip.h` via the project's own paths).
   Add the `.c` files to the build (drag the folder into the project
   explorer → "copy files" or link it; exclude nothing).
2. **CubeMX once** (a checkbox, not a file edit): *Project Manager →
   Advanced Settings → LWIP → MX_LWIP_Init* → **uncheck "Generate Call
   Initialization"** — the call moves into USER CODE 2 (exactly what the
   working project does). PB10 stays the GPIO output `ETH_RST` (already
   in the v0.1 template) — the adapter drives it, Cube only configures it.
3. **`Core/Src/main.c`, USER CODE BEGIN Includes**:
   ```c
   #include "enf_stm32_port.h"
   ```
4. **USER CODE BEGIN 2** (after all other MX inits — the exact proven
   order):
   ```c
   ENF_STM32_PhyReset();      /* PB10: LOW 500 ms -> HIGH -> 2 s PHY boot */
   MX_LWIP_Init();            /* moved here — MDIO/REF_CLK need the PHY alive */
   if (HAL_ETH_Start_IT(&heth) != HAL_OK) { Error_Handler(); } /* MX_LWIP_Init does NOT start the MAC */
   ENF_STM32_Init();
   ENF_Init(&ENF_DeviceInstance, ENF_STM32_Port(), "enf-hw 0.1.0-p1f");
   ENF_DAC_TestTones();      /* P1b (R247): PA4=50 Hz + PA5=100 Hz analog
                                 test tones — the ADC's reference source.
                                 Remove the line (or call
                                 ENF_DAC_TestTones_Stop()) to free them. */
   ```
5. **USER CODE BEGIN WHILE** (inside `while (1)`, next to Cube's own
   `MX_LWIP_Process()` line, which STAYS):
   ```c
   ENF_Poll(&ENF_DeviceInstance);
   ```
Zero edits to any Cube-generated file. (Keil/IAR: add the same sources;
the adapter needs `usart.h`, `lwip.h` and the lwIP headers on the path.)

**Why the order matters** (all three facts proven by the working
project, R243b): (a) while nRST is asserted the PHY outputs no REF_CLK
and ignores MDIO — every ETH/PHY register access before the reset
sequence is dead; the RJ45 link LEDs stay dark, exactly the first
bench's symptom. (b) `MX_LWIP_Init()` configures the MAC but never
starts it — `HAL_ETH_Start_IT(&heth)` is the app's job in the
bare-metal Cube layout (heth is declared in `lwip.h`). (c) the PHY needs
~2 s after release for its 25 MHz oscillator/PLL and auto-negotiation —
the constants live in the adapter, proven values, do not shorten them.

**Memory/coherence checklist** (the working project's recipe; verify
once in Cube/`*.ld` — no action if the template already has it):
- MPU: one region covering D2 SRAM `0x30000000`, 512 KB, **TEX level
  1** + shareable + non-cacheable — the ETH DMA descriptors
  (`.RxDecripSection`/`.TxDecripSection`), the RX pool
  (`.Rx_PoolSection`) and the lwIP heap all live there, so D-cache can
  stay ON safely. **CRITICAL (R243g): TEX level 0 + not-shareable =
  Strongly-Ordered — unaligned accesses fault, and lwIP's header
  parsing is full of them; the first frame raises UNALIGNED →
  HardFault, silently. The template shipped exactly that. Verify in
  CubeMX: CORTEX_M7 → the D2 region → Type Ext Field = Level 1,
  Is Shareable = Yes.**
- `lwipopts.h`: `LWIP_RAM_HEAP_POINTER` inside that region — **the
  template's default `0x30004000` COLLIDES with the RX pool** (12 ×
  ~1552 B ending ~`0x300049C0`): silent hang in `MX_LWIP_Process()` on
  first traffic (R243c). The proven value: **`0x30006000`** — TX pbufs
  must be DMA-coherent too. (Cube regenerates the default: re-apply if
  lwipopts.h is ever regenerated.)

**Bench network defaults** (runtime, no Cube edits): the adapter sets the
device to `192.168.137.2/24` at init; UDP datagrams flow to
`192.168.137.1:50000` (changeable live via SET_NET). Optional TCP mode
keeps the board as listener on `192.168.137.2:50001`; the PC connects
outbound and receives `[length u16 LE][ENFS packet]` records. The control
response for `SET_STREAM_TRANSPORT` uses the old path; the port switches
only after its send accepts the response. A failed response can be completed
by an exact cached retry. Set the PC's Ethernet adapter to static
`192.168.137.1`. Serial: whatever USART1 is configured at (the v0.1
template: 1 Mbaud 8N1) — the protocol is baud-agnostic.

## Testing

- Host C tests (PC, any C99 compiler): `firmware/enf/tests/run.sh` (automatically detects `-fno-pie -no-pie` via `NOPIE` so `ENF_IN_SDRAM` section attributes build cleanly on PIE-default toolchains). Also run `firmware/enf/tests/run_mdma_host.sh` and `tools/firmware_host_battery.py` + `check_mdma_mutations.py`. Experimental `enf_frame_v2*` sources and tests have been removed.
- Original baseline notes: host tests (`112/112` at P1) and adapter stub tests (`81/81` in `tests/stubs/` against fake HAL/lwIP headers; expanded in subsequent rounds) validate:
  bring-up sequence per ADC, the DMA-cursor math, the intersection law,
  the frozen-no-loss finals after STOP;
  and P1b's DAC test tones: §8 pins the TIM7 pacing, both DAC channels,
  the DMA streams/requests, the table anchors, idempotency, the
  conflict guard and stop/restart).
  This is the R243a lesson made law: the
  adapter once referenced `gnetif` (a Cube-generated global no header
  declares) and only ENF's ARM build caught it. Now the netif discovery,
  the UDP send path (incl. the dual-stack-safe IP_ADDR4 build and the
  default destination BEFORE any SET_NET), the DMA-counter ring wrap and
  the DWT µs clock are all pinned on the PC — probe-FAIL verified by
  reintroducing the very bug. The 2026-09-29 bench added the clock trap
  of the epoch: **CYCCNT counts c_k (SYSCLK >> D1CPRE)**, while
  `SystemCoreClock` / `HAL_RCC_GetHCLKFreq()` on the H7 carry the BUS
  clock (c_k >> HPRE — 240 MHz in the standard 480 MHz config; the H7
  HAL's GetHCLKFreq literally returns SystemD2Clock). Dividing by the
  bus value ran the µs clock at exactly 2.00× wall — the divisor is now
  decoded once from the registers (`HAL_RCC_GetSysClockFreq() >> D1CPRE`)
  and the stub tests model the real board topology (SYSCLK 480 / D1CPRE
  /1 / bus 240), so both the original bug and the first wrong fix fail
  them.
- The twin: `python3 tools/mirrors/mirror_hw_proto.py selftest` — **164/164**.
  (R243j pins the per-poll send budget — 2048 samples/poll, excess
  generated-and-dropped — in both the twin and `ENF_POLL_BATCH_MAX`;
  §12f pins the capture analyzer: frequency, Vpp, the volts mapping
  (0 V = −32768, VDDA = +32767), noise hysteresis.)
- Golden sync: `python3 tools/mirrors/mirror_hw_proto.py vectors --check`
  (static check #94 verifies the committed header matches the twin).
- **Bench, both planes, one command** (needs `pip install pyserial` on the
  PC — the only optional dependency, bench mode only):
  ```
  python3 tools/mirrors/mirror_hw_proto.py bench --com COM7 --baud 1000000
  ```
  It sends the command battery over serial, validates everything on UDP
  (PING round-trip, GET_INFO, config parity + checksum, START, a 2 s
  stream with DSEQ/format/loss validation, STOP + END_OF_SESSION
  reconciliation, post-session parity, response-cache proof, the µs-clock
  probes as HARD checks, and serial silence) and prints a counted verdict
  — 12 steps. Protocol bytes are **never** shown unless `--monitor` is
  passed (the concealment law, even in the tooling; the serial-silence
  step's failing detail shows a debug-noise snippet — that is evidence,
  not protocol). The verdict is span-based (R244d) — the session is
  judged against its own measured START→STOP span with the response
  latencies decomposed — and every drain is time-bounded (R244e: a
  count-capped drain under a flood waits seconds for FUTURE arrivals
  while the awaited answer sits unscanned; that exact bug made a healthy
  device look like a mystery for three board runs).
- **Bench self-test, no hardware** (R244e's lesson — the bench is code
  too, and it had bitten the board three times before it got a harness):
  `python3 tools/mirrors/mirror_hw_proto.py benchsim` — the real bench
  against the twin over loopback, three scenarios: a healthy device
  (every step PASS, prompt START, ~1.00× probes), a 2×-fast clock
  (STREAM + µs-clock must FAIL) and an executable model of the
  pre-R245a poisoned-cursor bug (STREAM must FAIL and the wrap
  diagnostic must print).
- Device simulator (no hardware needed):
  `python3 tools/mirrors/mirror_hw_proto.py serve` — TCP :50002 is the
  serial-command harness (commands in, nothing back); UDP is the default
  stream. The TCP ENFS listener runs at :50001; the selector activates
  TCP packet sending. P1b: the simulator speaks ENGINE by default (a
  rate/1000 Hz sine, fw `-p1d`); `--p0` restores the legacy pattern source.
- **The analog eye (P1b, R247)** — until the C# scope window is wired,
  this is how the analog chain gets SEEN:
  ```
  python3 tools/mirrors/mirror_hw_proto.py capture --com COM5 --baud 1000000 --rate 200000 --channels 7
  ```
  One engine session (RAW i16, ch0), then a report: sample count, dseq
  gaps, device finals, min/max/mean in counts AND volts (Vref assumed
  3.3 — `--vref`), a hysteresis zero-crossing frequency estimate, a
  min/max envelope plot of the whole window and a zoom plot of the
  first ~2.5 cycles (the waveform shape). `--csv FILE` dumps the
  samples. It also runs against the simulator:
  `--com socket://127.0.0.1:50002` (verified: the twin's 200 Hz engine
  sine measures 199.7–199.9 Hz).

## P1: the ADC engine (R246) — CLOSED ON THE BOARD 2026-09-30 (`-p1e`: the analog loopback 50.4 Hz / 99.8 Hz, Vpp 2.83 V, 0 gaps)

`enf_stm32_port.c` now carries the real engine, SELF-CONTAINED by the
runtime-config law (no CubeMX objects, no Cube edits — the same doctrine
as the ENF stream adapter): **ADC1 on PA3 (INP15)**, 16-bit, kernel clock
PCLK2/4 = 30 MHz (the ≤36 MHz law), paced by **TIM6 TRGO** at exactly
`cfg.rate` (ARR = 240 MHz/rate − 1), drained by **DMA1_Stream1**
(Stream0 is the UART command plane) into a **16384-sample circular
ring** in D2 SRAM at 0x3000C000 (past the lwIP descriptors and the heap
pool — if the Cube memory map ever moves, move `ENF_ADC_RING_PTR` with
it). The CPU never writes the ring, so invalidate-before-read is always
line-safe and gated on NDTR movement (R243h). The engine surfaces
through the port hooks (`engine_start/stop/status/sample`) and the
library's poll consumes it under the same accounting as ever — see
HW_PROTOCOLS §3.18. Values are raw codes, offset-binary → signed at the
border (`raw ^ 0x8000`); the C# side converts to volts. **P1f (R250)
replaced the single engine with THREE (one ADC per channel) and moved
the kernel to the 36 MHz async source — see the P1f section below; the
P1 1.6 MS/s ceiling is superseded by the 2.0 MS/s window.**

> **R739 correction — the numbers below are NOMINAL, and the board runs
> at half of them.** On Rev V silicon (> Rev Y) the ADC kernel clock is
> divided by 2 inside the die, so the 36 MHz PLL2P delivers an 18 MHz
> analog clock. Every "2.117 MS/s" in this README is that nominal
> figure; the measured ceiling at the 16-bit / 8.5-cycle default is
> **1.059 MS/s**, and the port refuses anything above it (R700). The
> 3-arm / 3-channel link budget binds at 1.620 MS/s anyway, so raising
> the clock would buy at most that. Full analysis, including why the
> HAL's automatic BOOST setting already sits on the correct rung, is in
> **`docs/ADC_CLOCK_RESEARCH.md`**.

### P1f (R250): the 3-engine front end — one ADC per channel + the PWM generator

ENF's ruling (R249/R250, synced against his helper v0.2 CubeMX source):
one pin per ADC, each converting exactly one channel, each paced by ITS
OWN timer — and his two implementation rulings of 2026-09-30: **ADC3's
DMA is DMA1_Stream5** (CubeMX had drawn BDMA_Channel0, the D3 trap:
BDMA writes only SRAM4 0x38000000 while the rings live in D2 — the S5
switch keeps all three engines on one proven pattern), and the engines
adopt the **36 MHz async kernel** (the helper's PLL2 tree,
`ADC_CLOCK_ASYNC_DIV1`): 17 cycles = 472 ns → a 2.117 MS/s hard ceiling
**at the nominal clock**. The port enforces that ceiling through
`port_rate_ceiling_hz()`, which divides by what the silicon delivers —
so on a Rev V part the same line reads 1.059 MS/s and the arm refuses
above it (R700; see the correction note above and
`docs/ADC_CLOCK_RESEARCH.md`). The 16-bit ARR also gained an honest
**floor**: a rate below 240 MHz/65536 ≈ 3663 Hz has no PSC=0 solution
and is REJECTED at START (the -p1a..-p1e builds silently truncated ARR
there — a latent bug nobody had configured a slow enough rate to see).

| CH | pin | ADC | pacing | DMA | ring |
|----|-----|-----|--------|-----|------|
| CH1 | PA3 | ADC1_INP15 | TIM6_TRGO | DMA1_S1 (req 9) | 0x3000C000 |
| CH2 | PA6 | ADC12_INP3 | TIM8_TRGO | DMA1_S4 (req 10) | 0x30014000 |
| CH3 | PF7 | ADC3_INP3 | TIM3_TRGO | DMA1_S5 (req 115) | 0x3001C000 |
| PWM out | PH10 | TIM5_CH1 (AF2) | — | none (pure hardware) | — |

The three engines arm as a unit; the session mask (any subset of 0x07 —
the P1 single-channel law is RETIRED) selects what gets packed, and
production follows the **intersection law**: W = min(W_i) — the slowest
engine paces the session, the fastest engine's ring lap is what loses
samples. Counters are in **GRID units** (one unit = one sample per
active channel — a 3-channel ENFS packet with 240 windows carries 240
units, not 720; `produced == sent + dropped` holds as ever). **The PWM
generator** (`ENF_PWM_Setup(freq_hz, duty_pct)`, auto-started at
**1 kHz / 30%** — the §12 acceptance numbers) drives PH10 at zero CPU;
the bench loop **PH10 → PF7** gives CH3 a known signal, and the edge-
immune round-5 metrology reads its frequency AND duty. The `capture`
tool grew `--channels MASK` (1 = CH1 default, 3 = CH1+CH2, 7 = all
three) and reports per-channel freq + duty (above-mid fraction).

Two bugs the round itself caught (both pinned probe-FAIL in the twin):
(1) the twin's `_flush_tail` packed the STOP tail from the **P0
pattern** even in engine mode — invisible while tails stayed under ~350
samples, loud as 37k ramp samples at the end of a lossy 3-channel sim
capture (the freq estimate read 6× high); the session's real sample
source now flows through one path (the C never had the bug). (2) the
C's send/drop accounting multiplied by the channel count — the grid law
above is now twin-pinned (§12g).

### P1b: the three real-HAL fixes + the DAC test tones (R247)

The first `-p1a` build on ENF's machine failed with **three errors, all
the same class: API shapes written from memory instead of copied from the
real headers** (the stubs had faithfully mirrored the wrong memory too):

1. `__HAL_RCC_ADC_CLK_ENABLE()` — **does not exist on the H7** (that is
   the L4 name). The ADC1/2 bus clock is `RCC->AHB1ENR.ADC12EN` — the
   port now writes the register directly (macro names drift across H7
   HAL releases; the CMSIS bit does not).
2. `ADC_SAMPLETIME_6CYCLES_5` — not on this family either (the H7 list
   is 1.5/2.5/8.5/16.5/…). Now `ADC_SAMPLETIME_8CYCLES_5`, which also
   fixes the cycle math: 16-bit conversion = t_sample + N/2 + 0.5
   (AN5354 Table 11) = 8.5 + 8.5 = **17 cycles** = 566.7 ns → a 1.76 MS/s
   hard ceiling, the 1.6 cap keeps ~10% margin (was "15 cycles, 25%").
   LQFP176 honesty (AN5354 Table 12): 16-bit no-missing-codes is only
   guaranteed to a 10 MHz kernel — the 30 MHz scope setting trades that
   DNL guarantee for rate (a precision dial is P2).
3. `HAL_ADCEx_Calibration_Start` — the newer H7 HAL takes THREE
   arguments: `(&hadc1, ADC_CALIB_OFFSET, ADC_SINGLE_ENDED)`.

Every new shape since (the DAC tones, the DMA requests DAC1_CH1=67 /
CH2=68, TIM7_TRGO = TSEL 0b0110, the DAC12EN/ADC12EN bits) was verified
against the real `stm32h7xx-hal-driver` headers before writing — and the
stubs now mirror the REAL names, so this class of bug can never pass the
host battery again. **The DAC test tones (R247)**: `ENF_DAC_TestTones()`
puts a 50 Hz sine on PA4 and a 100 Hz sine on PA5 (~2.81 Vpp, buffered) —
wire PA4 → PA3 with one jumper and `capture` must read ~50 Hz. See
HW_PROTOCOLS §3.19 for the contract and the P1b MANUAL_TESTS card for the
procedure.

### P1c (R247b): the first board round read back — the cold-register guard

The first `-p1b` board round proved the ENGINE perfect (three captures:
**199,926–199,971 S/s measured** at a configured 200 kS/s, dseq gaps 0,
dropped 0, produced = sent — and three clean sessions on ONE boot, which
is the R245a proof on hardware) but every analog reading sat at a dead
**~0.21 V regardless of what was wired to PA3** (DAC1, DAC2, open — the
means were within 160 counts of each other): the ADC never saw the DAC,
because **the DAC tones never ran**. Prime suspect, found and fixed: the
DAC conflict guards read `DAC1->CR` and the stream CRs BEFORE their bus
clocks were enabled — a register read on an unclocked peripheral is
undefined and can read as "owned", silently refusing the start.
`-p1c` enables the clocks FIRST, and `ENF_DAC_TestTones()` now prints a
one-line boot self-report (`DBG dac: CR=… SR=… DOR1=… DOR2=… S2=… S3=…
TIM7.CR1=… TIM7.CNT=…` — read it with the terminal open; a refused start
also speaks). The `capture` tool's head accounting was fixed with it:
the session's first ~100 ms used to arrive before the tool adopted the
sid and went uncounted (produced 225,620 vs 205,347 counted, dropped=0 —
the device was honest); now the window opens at the START command and
**received == produced** (loopback-verified: 227,181 == 227,181).

### P1d (R247c): the rail test PASSED on hardware — and the tool now asks by itself

The `-p1c` board round: **PA3 → GND reads 0.000 V (min −32768 exact),
PA3 → 3V3 reads 3.16–3.20 V (max +30719)** — the ADC input chain, the
channel mapping and the volts conversion are PROVEN on real silicon
(the ~3.2 V reading is his rail being ~3.2 V; the tool assumes VREF
3.30, `--vref` recalibrates). The DAC pins, however, still read dead
(~0.21 V on PA4-wired AND PA5-wired captures) — and the `-p1d` round
then named the suspect in ONE run: `DBG dac: … NOT STARTED —
ENF_DAC_TestTones() was never called` — the main.c line was missing
(a floating pin reads room noise, which is why every "frequency"
differed between runs).

So `-p1d` makes the diagnosis self-service: (1) the port prints the
DAC state **once per second from the poll path** (`DBG dac: fw=…
CR=… SR=… DOR1=… DOR2=… S2=… S3=… TIM7…` — and since P1f the **PWM state rides the
same line**: `DBG pwm: TIM5.CR1=… PSC=… ARR=… CCR1=…`, R244g debug text — "NOT
STARTED" with the exact missing-call hint when `ENF_DAC_TestTones()`
was never called); (2) `capture` sends a **PING first** and prints
the fw string in band (a stale flash is now visible in every report);
(3) `capture` **echoes the device's DBG lines** from serial RX into
its report. One capture run answers all three questions by itself.
(Side note from the round: PA5's periodic ~1 V spikes at ~1.8 Hz on a
floating input = antenna pick-up, most plausibly the ~100 ms STATS/ETH
transmit cadence — a driven pin will not show it.)

### P1e (R247d): the tones AUTO-START — the missing-line failure mode is gone

The `-p1d` diagnosis was right but the FIX still depended on a manual
main.c line — the exact dependency that already cost three flashes. So
`ENF_STM32_Init()` now starts the tones itself (bring-up scaffolding
must not depend on a manual call); the explicit
`ENF_DAC_TestTones()` stays valid (idempotent) and
`ENF_DAC_TestTones_Stop()` still frees PA4/PA5. A refused start is
REPORTED by the once-per-second diag with a reason code (tables /
DMA-owned / DAC-owned) — "NOT STARTED" never hides a silent refusal
again. The ONLY main.c edit from now on is the version string.

## The P0 pattern source

Until the ADC engine lands (P1), `ENF_P0Sample` drives the stream: a
deterministic signed ramp per channel — clearly marked (`-p0` in the
version, documented here), so both transport paths, all six transfer
modes, loss accounting and parity can be proven on the bench **before**
any analog trust is claimed. P1 swaps `sample_fn` for the ADC DMA engine; the
wire layer does not change.
