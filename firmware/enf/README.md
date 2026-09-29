# firmware/enf — the ENF acquisition library (P0: the wire protocols)

The library-centric firmware for the STM32H743IIT6 board (EWB-STM32H743-NANO
FULL V6.0). **ENF passes handles only** — the library never touches HAL or
lwIP itself, so the same sources build in the host C tests on the PC and
will port to the G/F series (and an FPGA) unchanged.

Wire contract: `docs/HW_PROTOCOLS.md` v1.1 — pinned **byte-exact** by the
golden twin `tools/mirrors/mirror_hw_proto.py` (run before this code was
written; the twin caught 6 of its own author's bugs in the process).

P0 scope: the complete ENF-CTL command plane (serial, PC→device) and the
complete ENF-STREAM encoder (UDP, device→PC — data, responses, events,
stats). The sample source is the deterministic **P0 pattern** (fw version
`-p0`); the ADC engine replaces it in P1 through the same `sample_fn` hook.

## Files

| File | Role |
|---|---|
| `enf.h` | the public API (port vtable, config, device) — the only header to include |
| `enf_internal.h` | internals shared by the .c files |
| `enf_crc.c` | CRC-16/MODBUS |
| `enf_config.c` | effective-config model: atomic apply, timer-ladder rate resolution, canonical echo + checksum |
| `enf_pack.c` | window wire sizes + the P0 pattern source |
| `enf_stream.c` | the six packers + datagram/chunk emitters + the data batch |
| `enf_ctl.c` | the command parser (resync, bounded) + dispatcher (cache, gates) |
| `enf_device.c` | `ENF_Init` / `ENF_Poll` |
| `enf_stm32_port.c/.h` | **the only HAL/lwIP file** — UART1 DMA RX, send-only UDP, DWT µs clock |
| `tests/test_host.c` + `tests/run.sh` | host C tests (81/81) vs `tests/enf_goldens.h` (twin-generated — never hand-edit) |

## Integrating into the Cube project (ENF's machine — HAL files untouched)

1. **STM32CubeIDE**: copy the whole `enf/` folder next to `Core/` in the
   project, then *Project Properties → C/C++ Build → Settings → MCU GCC
   Compiler → Includes* add `enf` (and `enf` is already found for the
   adapter's includes of `usart.h`/`lwip.h` via the project's own paths).
   Add the `.c` files to the build (drag the folder into the project
   explorer → "copy files" or link it; exclude nothing).
2. **`Core/Src/main.c`, USER CODE BEGIN Includes**:
   ```c
   #include "enf_stm32_port.h"
   ```
3. **USER CODE BEGIN 2** (after all MX inits, including `MX_LWIP_Init()`):
   ```c
   ENF_STM32_Init();
   ENF_Init(&ENF_DeviceInstance, ENF_STM32_Port(), "enf-hw 0.1.0-p0");
   ```
4. **USER CODE BEGIN WHILE** (inside `while (1)`):
   ```c
   ENF_Poll(&ENF_DeviceInstance);
   ```
That is the entire integration — four lines in USER-CODE blocks, zero
edits to any Cube-generated file. (Keil/IAR: add the same sources; the
adapter needs `usart.h`, `lwip.h` and the lwIP headers on the path.)

**Bench network defaults** (runtime, no Cube edits): the adapter sets the
device to `192.168.137.2/24` at init; datagrams flow to
`192.168.137.1:50000` (changeable live via SET_NET). Set the PC's Ethernet
adapter to static `192.168.137.1`. Serial: whatever USART1 is configured
at (the v0.1 template: 1 Mbaud 8N1) — the protocol is baud-agnostic.

## Testing

- Host C tests (PC, any C99 compiler): `firmware/enf/tests/run.sh` — **81/81**.
- Adapter stub tests (same run.sh): `enf_stm32_port.c` is compiled AND
  behaviour-tested on the host against the fake HAL/lwIP headers in
  `tests/stubs/` — **26/26**. This is the R243a lesson made law: the
  adapter once referenced `gnetif` (a Cube-generated global no header
  declares) and only ENF's ARM build caught it. Now the netif discovery,
  the UDP send path (incl. the dual-stack-safe IP_ADDR4 build and the
  default destination BEFORE any SET_NET), the DMA-counter ring wrap and
  the DWT µs clock are all pinned on the PC — probe-FAIL verified by
  reintroducing the very bug.
- The twin: `python3 tools/mirrors/mirror_hw_proto.py selftest` — **101/101**.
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
  reconciliation, post-session parity, response-cache proof) and prints a
  counted verdict. Protocol bytes are **never** shown unless `--monitor`
  is passed (the concealment law, even in the tooling).
- Device simulator (for the future C# links, no hardware needed):
  `python3 tools/mirrors/mirror_hw_proto.py serve` — TCP :50002 stands in
  for the serial wire (commands in, nothing back), UDP streams out.

## The P0 pattern source

Until the ADC engine lands (P1), `ENF_P0Sample` drives the stream: a
deterministic signed ramp per channel — clearly marked (`-p0` in the
version, documented here), so the entire UDP path, all six transfer modes,
loss accounting and parity can be proven on the bench **before** any
analog trust is claimed. P1 swaps `sample_fn` for the ADC DMA engine; the
wire layer does not change.
