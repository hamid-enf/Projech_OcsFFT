# ENF OcsFFT — Hardware Wire Protocols v1 (ENF-CTL · ENF-STREAM)

> The byte-exact contract between the STM32H743IIT6 library
> (`firmware/enf/`) and the C# `Stm32ControlLink`/`Stm32DataLink`.
> **Design law (ENF, standing):** the hardware supplies SAMPLES; every
> computation happens in the C# double engine — the data plane carries
> raw ADC codes and nothing else; scale/units travel as session
> metadata on the control plane. All multi-byte fields are
> **little-endian**. The v0 rehearsal (`FrameCodec`/`WireProtocol`,
> f64 chunks) stays in Core as the simulated-wire test harness; these
> two protocols supersede it for the real device.
>
> Both protocols ship with twins BEFORE the firmware: a Python golden
> twin (`tools/mirrors/mirror_hw_proto.py`) and host-build C unit tests
> (`firmware/enf/tests/`) — a frame bug caught on the PC never reaches
> the chip.

---

## 1. ENF-CTL v1 — the serial control plane (PC → device, request/response)

- Physical: UART, 8N1. Default **2,000,000 baud** (config-tunable;
  921600 fallback for older USB adapters). The control plane NEVER
  carries sample data — it stays light, deterministic, and storm-proof.
- Model: the HOST asks, the DEVICE answers. One outstanding request at
  a time; host timeout **100 ms**, **3 retries**; `SEQ` deduplicates
  retries on the device side. The device may send unsolicited `EVENT`
  frames (§1.4) — never otherwise.
- Commands are processed in the `ENF_Poll()` loop, never in IRQ
  context; a command is idempotent where marked. **STOP is always
  honored**, even mid-stream.

### 1.1 Frame layout (max 1034 bytes on the wire)

| Off | Size | Field | Value |
|---|---|---|---|
| 0 | 3 | SYNC | `'E' 'N' 'F'` = `45 4E 46` |
| 3 | 1 | VER | `0x01` |
| 4 | 1 | CMD | command code (§1.2); responses = code \| `0x80` |
| 5 | 1 | SEQ | host-chosen 0..255, echoed verbatim; `0` = device-initiated |
| 6 | 2 | LEN | payload length, 0..1024 |
| 8 | LEN | PAYLOAD | command-specific (TLV, §1.3) |
| 8+LEN | 2 | CRC16 | **CRC-16/MODBUS** (poly 0x8005, init 0xFFFF, reflected, no final xor) over bytes `3 .. 8+LEN-1` (VER..PAYLOAD), stored LE |

Receiver resync: on CRC failure or bad VER, hunt the next `45 4E 46`
(in-bounds check: LEN ≤ 1024 before reading) and drop the garbage,
counted. The device never answers a CRC-failed frame (it cannot know
its SEQ) — the host retry covers it.

### 1.2 Command set v1

| Code | Host→Device | Payload (request) | Payload (response, after STATUS) | Idempotent |
|---|---|---|---|---|
| 0x01 | **PING** | — | `u32 uptime_ms` + `char[] fw_version` | yes |
| 0x02 | **GET_INFO** | — | device descriptor TLVs (§1.3 table) | yes |
| 0x03 | **GET_STATUS** | — | live stats TLVs | yes |
| 0x10 | **SET_ACQ_CONFIG** | config TLVs | `u32 actual_rate_hz` + echoed TLVs | yes |
| 0x11 | **START** | — | `u8 sid` (the new session id) | no |
| 0x12 | **STOP** | — | `u32 total_produced` `u32 total_sent` `u32 total_dropped` | yes |
| 0x13 | **SET_TRIGGER** | trigger TLVs | echo | yes (executed from P3) |
| 0x60 | — | *device-initiated EVENT, SEQ=0* | `u8 event_code` + context TLVs | — |

**STATUS byte** (first payload byte of every response): `0x00` OK ·
`0x01` ERR_BAD_CMD · `0x02` ERR_BAD_LEN · `0x03` ERR_PARAM · `0x04`
ERR_ORDER (e.g. START without a config) · `0x05` ERR_BUSY · `0x06`
ERR_OVERRUN (DMA/ring overflowed during streaming; the stream
CONTINUES, the event is also raised as EVENT).

**Event codes:** `0x01` stream_overflow (with counts) · `0x02`
trigger_hit (P3) · `0x03` record_complete · `0x04` thermal/lockup
warning.

### 1.3 TLV encoding (both directions)

`[tag u8][len u8][value len bytes]`; unknown tags are SKIPPED
(forward-compatible — the PC can talk to a newer firmware), missing
tags keep their current value on the device. Canonical tag table:

| Tag | Field | Type | Notes |
|---|---|---|---|
| 0x01 | board_id | char[] | "STM32H743IIT6" |
| 0x02 | fw_version | char[] | semver + build |
| 0x03 | adc_count | u8 | 3 on this chip |
| 0x04 | hw_caps | u32 bitmask | bit0 dual_interleave, bit1 third_adc, bit2 dac, bit3 fast_gpio |
| 0x05 | sdram_bytes | u32 | 33554432 |
| 0x10 | channels_mask | u8 | bit0=ADC1-chA … one bit per enabled sampling unit |
| 0x11 | resolution_bits | u8 | 8/10/12/14/16 |
| 0x12 | rate_hz | u32 | per-unit target; response carries ACTUAL |
| 0x13 | acq_mode | u8 | 0=free-run, 1=single, 2=hw-interleaved(ADC1+2), 3=tri-phased |
| 0x14 | transfer_mode | u8 | 0=RAW, 1=MINMAX, 2=AVG, 3=SKIP |
| 0x15 | decim_k | u16 | the K of modes 1..3 |
| 0x16 | record_samples | u32 | 0 = stream-only |
| 0x17 | pre_trigger | u32 | samples (P3) |
| 0x18 | post_trigger | u32 | samples (P3) |
| 0x19 | trig_level_code | i16 | (P3) |
| 0x1A | trig_slope | u8 | 0=rising, 1=falling, 2=both |
| 0x20 | vref_uv | u32 | e.g. 3300000 — the C# scales codes→volts AT THE BORDER |
| 0x21 | fullscale_code | u16 | 2048/4096/… per resolution |
| 0x22 | ch_gain_num/den | i32,i32 | future analog front-end scaling |
| 0x30 | stat_produced | u32 | GET_STATUS |
| 0x31 | stat_sent | u32 | datagrams handed to lwIP |
| 0x32 | stat_dropped | u32 | ring-overflow drops |
| 0x33 | stat_link_mbps | u8 | measured goodput ×10 |

### 1.4 Worked examples (real CRCs, computed — never invented)

```
PING request (SEQ=07):
45 4E 46 01 01 07 00 00 A9 FD

PING response (uptime 123456 ms, "enf-hw 0.1.0"):
45 4E 46 01 81 07 11 00 00 40 E2 01 00 65 6E 66 2D 68 77 20 30 2E 31 2E 30 7D 05

SET_ACQ_CONFIG (SEQ=01): channels=1 · resolution=16 · rate=1000000 ·
mode=free-run · transfer=RAW:
45 4E 46 01 10 01 12 00 10 01 01 11 01 10 12 04 40 42 0F 00 13 01 00 14 01 00 7F 9A

its ACK (STATUS=00, actual rate 1000000):
45 4E 46 01 90 01 05 00 00 40 42 0F 00 A9 2C
```

---

## 2. ENF-STREAM v1 — the Ethernet data plane (device → PC, one-way)

- Transport: **UDP**, device→PC. Default ports: device `50001` → PC
  `50000` (both CTL-configurable). Payload ≤ **1472 bytes** (MTU 1500 −
  IP 20 − UDP 8) — **no IP fragmentation, ever**.
- **Fire-and-forget**: no ACKs, no retransmit. Loss is DETECTED via the
  per-session datagram sequence (`DSEQ`) and COUNTED — the C# side's
  gap-accounting law (already shipped in `WireDevice`): the stream
  continues at the right index, a gap is reported, never fabricated.
- The PC sends nothing on this plane in v1. (v2 option, only if
  measured need: a low-rate consume-report datagram for adaptive
  pacing — the frame format reserves FLAGS bit 7 for it.)

### 2.1 Datagram layout

| Off | Size | Field | Value |
|---|---|---|---|
| 0 | 4 | SYNC | `'E' 'N' 'F' 'S'` = `45 4E 46 53` |
| 4 | 1 | VER | `0x01` |
| 5 | 1 | SID | session id — **increments on every START**; a datagram with a stale SID is dropped silently by the PC (a STOP/START race can never mix sessions) |
| 6 | 2 | FLAGS | bit0: timestamp present · bits1..3: sample format (§2.2) · bit4: stats chunk present · bits5..6: reserved · bit7: reserved (v2 pacing) |
| 8 | 4 | DSEQ | datagram sequence, `u32`, per session, starts 0 |
| 12 | 8 | TSTAMP | `u64` device tick (µs since boot) of the FIRST sample — present iff FLAGS bit0 (every datagram in v1; ~µs-class end-to-end timing for free) |
| 20 | … | CHUNKS | one or more chunks, back to back |

**Chunk** = `[CH u8][N u16][DATA N × fmt]`. `CH` = 0-based sampling
unit (matches `channels_mask` bit position). Two reserved channel ids:
`CH=0x00` … is a REAL channel (unit 0) — the reserved ids are `0xFE` =
**stats chunk** (`[u32 produced][u32 sent][u32 dropped][u32
dma_overruns]`, emitted every ~100 ms so the PC UI shows honest live
loss) and `0xFF` = **end-of-session** (after STOP: `[u32
total_produced][u32 total_sent]` — the PC reconciles its gap counter
against the device's own count and reports the true loss).

### 2.2 Sample formats (FLAGS bits 1..3)

| Code | Format | Bytes/sample | Produced by transfer_mode |
|---|---|---|---|
| 0 | **I16** — signed raw ADC code, right-justified | 2 | RAW @ 16-bit |
| 1 | **I8** — signed, right-justified | 1 | RAW @ 8-bit |
| 2 | **MINMAX32** — `[i16 min][i16 max]` per aggregation window | 4/K | MINMAX |
| 3 | **AVG16** — `i16` mean of K | 2/K | AVG |
| 4 | SKIP = I16 of every Kth sample | 2/K | SKIP |

Max samples per datagram: I16 → 724; I8 → 1448; MINMAX32 @K=2 → 362
windows. Recommended fill: ~512 samples (leaves header headroom, keeps
per-datagram cost tiny). At 5 MS/s RAW that is ~9.8 k datagrams/s —
comfortable for lwIP raw-API on a 480 MHz M7.

### 2.3 Worked example (real bytes)

```
SID=1, FLAGS=0001h (tstamp, fmt=I16), DSEQ=42, t=0, CH=1, four
samples [+100, −200, +300, −400]:
45 4E 46 53 01 01 01 00 2A 00 00 00 00 00 00 00 00 00 00 00
01 04 00 64 00 38 FF 2C 01 70 FE
```

### 2.4 The loss/gap contract (both ends already believe it)

The device counts `produced` (ADC) vs `sent` (handed to lwIP) vs
`dropped` (ring overflow); the PC counts received datagrams and
reconstructed samples. After STOP, the end-of-session chunk lets the PC
state the session truth: `received/produced`, the gap list, and the
honest verdict. **A lost datagram is a counted gap in the record —
never interpolated, never hidden.**

---

## 3. Versioning & compatibility law

- `VER` gates parsing: an unknown major → the frame is skipped and
  counted; new FLAGS/TAGS are additive within a version.
- The C# side keys every behavior off GET_INFO's `hw_caps`/descriptor —
  the same PC build talks to a 1-ADC G-series port or an FPGA later
  (capability-driven, never model-driven).
- The protocol numbers (frames, CRCs, TLVs) are pinned by
  `tools/mirrors/mirror_hw_proto.py` and host C tests before either
  endpoint is written — the twin-polices-its-author law, now in C.
