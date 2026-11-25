# Encoder Studio — TIM1 shared channels and Continuous (implementation status)

Scope: Digital Output encoder pins. This is **not** an oscilloscope/Logic Analyzer sampling-rate change. The user reports ~40 ms CS lag on a 1-mega setting and UART sending once despite Continuous; no three-pin electrical trace or flashed firmware identity was provided. Do not claim that either physical symptom is verified fixed.

## Implemented in this round

- Core accepts **distinct TIM1 compare channels** for 2-/3-wire plans only when the connected firmware advertises `ENCODER_CAPS` feature `0x0008`. Other older firmware keeps the safe separate-timer restriction. TIM17 CH1/CH1N cannot serve two independent roles: one CCR. TIM12/PB15 has no pattern DMA and remains unavailable for encoder playback. All existing eligible outputs (including N pins as single-role outputs) are selectable.
- Firmware on the STM32 port can hold and arm several DMA2 streams sourced by TIM1_UP with one TIM1 counter; each owns one CCR (CH1/CH2/CH3). All held compares are re-primed together before releasing the counter. On this board, PA8/TIM1_CH1, PB14/TIM1_CH2N and PB1/TIM1_CH3N can now serve SPI SCLK/MOSI/CS. Logical high/low for N pins is transformed to CCR by Core; for a shared group the host requests zero DTG so an unrelated PWM dead-time setting cannot shift the N output edges. The old multi-timer route still works. The firmware refuses a mismatched timer plan, an active timer sibling or an incomplete held group rather than silently overriding it.
- The finite-burst reaper distinguishes a completed pattern's **driven idle CCR** from an unrelated static PWM owner, so a host-paced multi-wire repeat may re-arm the next burst. Stopping one shared pattern no longer disables UDE while sibling DMA streams are still running; CH1/CH1N aliases are parked when ownership changes.
- The UI now retains the active state of a hardware circular Continuous loop after upload acknowledgment; the same Run/Stop button actually sends STOP instead of just setting an orphan cancellation flag. The host-paced Continuous worker continues to use the separate repeat path. Connected-board capabilities are negotiated before building a TX plan. Default multi-wire pins prefer the shared TIM1 channels only if the board explicitly advertises support; old flashes keep independent-timer defaults.

## Encoder inventory (all use the same TX/clock/repeat/stop path)

| Encoder | Output roles | Core generation / boundary to preserve |
| --- | --- | --- |
| UART | TX | LSB-first start/data/parity/stop; Continuous circular or host-paced when table/gap exceeds hardware size. |
| Modbus RTU | TX | UART-like frame + CRC16; required inter-frame silence must survive repeats. |
| LIN | TX | Break, protected identifier, checksum; inter-frame idle. |
| 1-Wire | TX | Reset/slots; precomputed timing, not a bidirectional slave. |
| NEC IR | TX | Baseband envelope/timing; carrier modulation external if needed. |
| Manchester | TX | Symbol transitions and framing. |
| CAN wire | TX | Stuff/CRC/ACK waveform; not an arbitration-capable physical CAN transceiver. |
| I²C | SCL, SDA | Precomputed two-wire transaction; push-pull and no live ACK/clock stretching. |
| SMBus | SCL, SDA | As above plus PEC; not a responsive open-drain master. |
| SPI | SCLK, MOSI, CS | CPOL/CPHA 0..3; three compare roles can use TIM1 CH1/CH2N/CH3N when advertised. Commands crossing an unsafe DMA slice remain refused. |
| I²S | SCK, WS, SD | Philips stereo frames; three roles can use TIM1 or independent timers. |

This round does **not** rewrite per-protocol bit/CRC/PEC algorithms: the shared-TIM1 and repeat changes affect their common hardware path. Synthetic decode tests do not replace physical bus validation.

## End-to-end throughput audit (follow-up)

The common path is **UI rate/queue/gap → Core clock divider and <=4096-cell segment → `SetPwmPatternEx` plan/chunks/echo per output → firmware staging → timer CCR DMA → pin**. The protocol's synthetic decode validates the authored words, not transfer latency or DMA liveness. In Continuous there are two fundamentally different execution classes:

- **Autonomous circular:** one entire pass and its required idle gap fit <=4096 carrier ticks. Once uploaded, the timer and DMA circle without a host packet per repeat. This is the preferred maximum-throughput mode; UI now defaults Repeat Idle Gap to **Max/0** (while respecting the last command's Post Delay and protocol minimum at the wrap).
- **Host-paced:** a long pass, large idle gap or multi-segment queue needs STOP/REARM-sized protocol transactions and Windows thread timing for each repeat/segment. Each output needs a plan plus `ceil(points / negotiatedChunkWords)` acknowledged data frames, and multi-wire needs a sync command. For three 4096-point wires and 255-word chunks that is at least **3 × (1 + 17) + 1 = 55 command/ACK round trips per pass**; it cannot honestly promise a microsecond/millisecond repeat interval. The UI now names this mode, displays a nominal upper bound and a measured **host dispatch** rate and slowest upload time (not pin measurements), and warns when the requested nominal rate is missed. It never presents this class as deterministic hardware Continuous.

At 1 MHz **SPI bit clock**, the compiled word-update rate is 4 MHz: a 4096-point hardware table spans at most 1.024 ms. A 10 ms idle gap alone costs 40,000 cells, so it cannot fit that table; Max/0 plus the command's required idle may fit. At 1 Mbaud UART the table spans at most 4.096 ms. This distinction explains why a previously default 10 ms gap could make a fast Continuous selection appear to fire only in isolated bursts. It does not prove the reported physical UART stop or CS lag is gone.

The port now tries every unused DMA2 pattern stream before touching its output; it skips foreign enabled streams and HAL init refusals instead of failing merely because Stream0 was unavailable. If all four are busy, it refuses without reconfiguring the pin. Firmware tests exercise both the fallback and refusal. The Core now enforces the final command's Post Delay and minimum wrap idle on **all** repeated plans, including multi-segment host-paced passes, and reports the actual clamped interval instead of an optimistic rate.

## Test coverage and limits

- `firmware/enf/tests/run.sh` on the final firmware diff passed: host **747/747** (normal and ASan/UBSan), FFTA **205/205** (normal and ASan/UBSan), CMSIS-fast FFTA **208/208**, and port stub **349/349** (normal and ASan/UBSan) after the throughput follow-up. `tools/mirrors/mirror_r681_encoder_wire.py`: **149/149** after the wire-capability edit. The source change to Core self-tests adds a 1 MHz SPI shared-TIM1 continuous synthetic round-trip and old/new capability checks, but no .NET SDK or Windows/WPF runtime is installed here, so these were **not executed** locally. The UI fake-dispatcher probe adds a Continuous button-state/STOP regression and likewise was **not executed** locally.
- The stub confirms register/stream ownership and TIM1 held-start, **not** real DMAMUX arbitration at 4 MHz, PWM N-pin rise time, SPI CS relative delay, clock jitter or a long-running UART loop. Three TIM1 CCR streams still compete for memory and DMA2 bandwidth; a common timer removes counter-start phase error but cannot prove the reported 40 ms is gone. The firmware currently reports circular DMA as running based on its slot state rather than a sampled stream-error/EN health query exposed to UI; therefore hardware liveness and a maximum *guaranteed* sustained pin rate remain unproven. The code uses RAM_D1 buffers with cache clean; verify the flashed build's linker map and actual DMA error flags.
- “Any pin” means any independently controllable board output that physically supports encoder pattern playback; it does **not** mean a GPIO with no PWM/DMA hardware (e.g. PB15/TIM12) or two pins sharing one CCR (PB9/PB7 TIM17 CH1/CH1N) can independently transmit arbitrary bus roles. I²C/SMBus here are predetermined push-pull waveforms and are not general open-drain/ACK-responsive hardware masters.

## Required board acceptance before claiming physical resolution

1. Flash the exact firmware built from this branch and verify `ENCODER_CAPS` includes `0x0008`; confirm `pat_buf` is in internal RAM_D1 in the actual `.map`. Measure PA8/PB14/PB1 on a common timebase at 1 MHz **SPI bit rate** (4 MHz word-update clock), all four SPI modes, Single/Nx/Continuous, 1-byte and 127-byte packets, and mixed pin assignment. Record CS-to-first-SCLK edge and drift over >=60 seconds, plus DMA stream errors and NDTR. Compare old three-timer and new shared-TIM1 routes.
2. Measure UART at 9600, 115200 and higher supported rates in Continuous with Max/0 and 10 ms repeat gap; watch >60 seconds, STOP and restart; include 2-command and long-table host-paced cases. Distinguish UI acknowledgment from actual pin activity.
3. Exercise every protocol and eligible output with short/long queue, repeated segments, cancellation during upload, simultaneous static PWM/LA resource contention, old firmware and flash reset. Do not claim full hardware correctness without these tests.
