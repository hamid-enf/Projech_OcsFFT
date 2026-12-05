# ENF OcsFFT — Hardware Wire Protocols v1.3 (ENF-CTL · ENF-STREAM)

> The byte-exact contract between the STM32H743IIT6 library
> (`firmware/enf/`) and the C# `Stm32ControlLink`/`Stm32DataLink`.
> **Design law (ENF, standing):** the hardware supplies SAMPLES; every
> computation happens in the C# double engine — the data plane carries
> raw ADC codes and nothing else; scale/units travel as session
> metadata on the control plane. All multi-byte fields are
> **little-endian**.
>
> **v1.2 (R280, ENF's order, 2026-10-04):** **(5) THE FFT PLANE** — the
> hardware-FFT parity (his order: every software FFT config gets its
> hardware twin on the board, the results under the FFT measurements
> panel; **opt-in only**, the panel's checkbox, never persisted): the
> `0x16 SET_FFT_CONFIG` command (the ONE command deliberately legal
> while streaming — the analyzer's live-change law), the five value
> TLVs `0x24..0x28`, and the `0xFC`/`0x05` results event (47 bytes) —
> §2.6. The event family is now first-class on the PC side (the
> overflow reports once silently counted as garbage are counted by
> name). The design law stands everywhere else: the data plane still
> carries raw ADC codes and nothing else; the FFT plane is a PARITY
> instrument, a second opinion on the same samples, never a
> replacement for the C# double engine.
>
> **R281 (2026-10-04, same v1.2 wire — not one wire byte changed):**
> implementation laws only, from his live bench: the engine's FAST
> backend (§2.6's speed build), the CRC's silicon law (§1.1), and the
> wire-console tap on the PC side (a VIEW of the wire, never a wire
> change).
>
> **v1.2 ADDENDUM (2026-11-27):** **§2.1 — additive `0x0020` SAMPLE_INDEX on
> stream data datagrams.** The 8-byte absolute sample index follows the
> timestamp: FLAGS bit 5, always set on data datagrams; CTL/EVENT/STATS/EOS
> and the control carrier (SID=0) are byte-for-byte unchanged. The
> data-datagram header is now **28 B** (12 + 8 tstamp + 8 sidx) and the
> chunks start at offset 28. Motivation: at 3 MS/s the host used to
> reconstruct the sample axis from DSEQ loss bookkeeping; the absolute
> index removes that inference (the certified-phase work). The C#
> `Stm32DataLink` parser (`EnfProtocol.cs`), the Python twin
> (`mirror_hw_proto.py`) and the firmware C all implement exactly this,
> and the twin's golden battery pins it byte-for-byte (§2.4's worked
> example is regenerated accordingly). New FLAGS within a version are
> additive (§4), so an old host that ignores unknown FLAGS bits still
> parses the datagram — but it MUST skip the 8 sidx bytes by reading the
> FLAGS, never by assuming offset 20; a parser with a hard-coded chunk
> offset 20 is not wire-compatible with v1.2 data datagrams.
>
> **v1.3 ADDENDUM (2026-12-05):** additive `SET_STREAM_TRANSPORT`
> (`0x2B`) selects UDP (`0`) or TCP (`1`) for the ENF stream plane. UDP
> remains the default and unchanged legacy path. In TCP mode the board is
> the listener on port `50001`; the host connects outbound. Every ENFS
> packet becomes one record `[length u16 LE][ENFS bytes]` (12..1472
> bytes). The selector response is sent on the old path and the board
> changes only after that response is accepted; an exact cached retry may
> complete the switch after an initial send refusal. A different command
> cancels the pending switch. The control request still travels over the
> serial command plane; all ENF stream messages remain application-level
> board-to-host.

> **v1.1 (ENF's directives, 2026-09-28):** **(1) STRICT ONE-WAY PLANES**
> — the serial link carries ONLY command requests, PC → device (the
> software's serial port transmits, period); the selected stream path carries
> sample data, every control response and event. At the application layer,
> Ethernet carries only device → PC ENF messages: UDP is send-only, and the
> TCP listener accepts host connections but discards host payload (TCP ACKs
> are transport mechanics, not an ENF back-channel). **(2) THE FULL TRANSFER-MODE FAMILY** — min-max was
> one method, not the method: RAW / MIN-MAX / AVERAGE / RMS / SUM /
> SKIP, each a first-class configuration. **(3) CONFIG-FIRST +
> CONFIG-PARITY** — every session starts with SET_ACQ_CONFIG; the
> device's EFFECTIVE config is echoed back and becomes the single
> truth both sides keep; divergence is impossible by construction.
> **(4) CONCEALMENT** — protocol traffic is never shown in the serial
> console unless ENF explicitly opts in (§4).
>
> Both protocols ship with twins BEFORE the firmware: a Python golden
> twin (`tools/mirrors/mirror_hw_proto.py`) and host-build C unit tests
> (`firmware/enf/tests/`) — a frame bug caught on the PC never reaches
> the chip.

---

## 1. ENF-CTL v1.1 — the serial COMMAND plane (PC → device, one-way)

- Physical: UART, 8N1, default **115200 baud** (command frames are
  tiny and rare — reliability over speed; a full 1 KB config burst is
  ~90 ms, one-time; 921600 is a Cube-time option if that ever annoys).
  The wiring is **two wires: PC-TX → device-RX + GND** — the device's
  UART TX is unused by the protocol (§2 carries everything back).
- Model: the HOST sends commands; the DEVICE answers with
  **CTL_RESPONSE ENFS messages on the currently selected stream path**
  (§2.2/§2.8) — never on the serial line. One outstanding command at a
  time; host timeout **100 ms**, **3 retries**; both loss directions are
  covered by the device's
  **response cache**: a re-received command with a matching
  `(CMD, SEQ)` re-sends the cached response WITHOUT re-executing
  (retry-safety: a lost answer plus a resend must not double-execute).
  R244a: the cache is **epoch-scoped** — a START or STOP that actually
  *executes* clears it first (the boundary command's own response is
  cached after the clear, so its retries stay idempotent). A run that
  dies mid-session can never poison the next run through a stale
  cached answer.
  (a retried START can never start twice).
- **STOP is blind-capable:** if all retries time out (data plane
  wedged), the host still sends STOP once more and treats the device
  as stopped-pending — the device stops on receipt; it needs no
  confirmation to act.
- Commands are processed in the `ENF_Poll()` loop, never in IRQ
  context. **STOP is always honored**, even mid-stream.

### 1.1 Frame layout (the UART frame, max 1034 bytes)

| Off | Size | Field | Value |
|---|---|---|---|
| 0 | 3 | SYNC | `'E' 'N' 'F'` = `45 4E 46` |
| 3 | 1 | VER | `0x01` |
| 4 | 1 | CMD | command code (§1.2) |
| 5 | 1 | SEQ | host-chosen 0..255, echoed in the response on the current stream path |
| 6 | 2 | LEN | payload length, 0..1024 |
| 8 | LEN | PAYLOAD | command-specific (TLV, §1.4) |
| 8+LEN | 2 | CRC16 | **CRC-16/MODBUS** (poly 0x8005, init 0xFFFF, reflected, no final xor) over bytes `3 .. 8+LEN-1` (VER..PAYLOAD), stored LE |

Receiver resync: on CRC failure or bad VER, hunt the next `45 4E 46`
(in-bounds check: LEN ≤ 1024 before reading) and drop the garbage,
counted. A CRC-failed command is never executed and never answered —
the host retry covers it.

**The CRC's implementation law (R281 — he enabled the H7 CRC unit):**
the portable implementation is TABLE-DRIVEN (one lookup per byte — the
old bitwise loop cost ~8 shifts per byte on every datagram's span), and
it is `ENF_WEAK`: a Cube build that defines `ENF_CRC_HW` overrides it
with the silicon unit (poly 0x8005, init 0xFFFF, REV_IN by byte,
REV_OUT enabled, byte format). THE OVERRIDE NEVER TRUSTS ITSELF — the
port self-checks at boot on two known vectors (the MODBUS check value
`"123456789"` → `0x4B37`, and the §1.5 PING span → `0xFDA9`) and falls
back to the software law on ANY mismatch: a wrong peripheral config can
never corrupt the wire. The bitwise reference (`ENF_Crc16Reference`)
stays as the yardstick both for the boot check and the host battery.

### 1.2 Command set v1.3

| Code | Command | Payload (request) | Response (current stream path, §2.2/§2.8) | Idempotent |
|---|---|---|---|---|
| 0x01 | **PING** | — | `u32 uptime_ms` + `char[] fw_version` | yes |
| 0x02 | **GET_INFO** | — | device descriptor TLVs (§1.4) | yes |
| 0x03 | **GET_STATUS** | — | live stats TLVs | yes |
| 0x04 | **GET_CONFIG** | — | the full EFFECTIVE config echo (§1.4) — the parity probe | yes |
| 0x10 | **SET_ACQ_CONFIG** | config TLVs | `u16 cfg_checksum` + the full effective config echo (§1.3) | yes |
| 0x11 | **START** | — | `u8 sid` (the new session id) | no (cache-deduped) |
| 0x12 | **STOP** | — | `u32 produced` `u32 sent` `u32 dropped` | yes |
| 0x13 | **SET_TRIGGER** | trigger TLVs | echo | yes (executed from P3) |
| 0x15 | **SET_NET** | `u32 dest_ip` `u16 dest_port` | echo — where UDP flows | yes |
| 0x16 | **SET_FFT_CONFIG** (v1.2) | FFT TLVs (§2.6) | `u16 ck` + the effective FFT config echo — the same checksum-AND-values parity law as 0x10 | yes (legal WHILE STREAMING — the live-change law) |
| 0x17 | **SET_DAC** (v1.3, R282m) | DAC TLVs (§2.7): a CONFIG (channel+points+psc+arr+target-mHz) arms the receiver, or a STOP (channel+enable 0) | `u16 ck` + the DAC state echo (§2.7) — the same parity law | yes (config re-arms; stop idempotent; legal WHILE STREAMING) |
| 0x18 | **SET_DAC_DATA** (v1.3, R282m) | BINARY `[ch u8][pad u8=0][count u16 LE][count x u16 LE codes]` — the TLV length byte tops at 255, a table chunk cannot ride a TLV | `u16 ck` + the DAC state echo — the received cursor is the progress truth | no (each frame appends at the device's own cursor; count 1..510: 4 + 2x510 = 1024, the payload ceiling exact) |
| 0x2B | **SET_STREAM_TRANSPORT** (v1.3) | `[mode u8]`: `0=UDP`, `1=TCP` | TLV `0x07` echoing the requested mode; ACK is emitted on the old path before commit | yes (same `(CMD,SEQ)` and exact selector payload) |

`SET_STREAM_TRANSPORT` is legal only while analog and logic acquisition are
stopped. UDP is always available; TCP is accepted only when the board's
listener is ready, otherwise the response is `ERR_PARAM`. A legacy UDP-only
flash answers `ERR_BAD_CMD`: a host requesting UDP may keep the unchanged UDP
behavior, while an explicit TCP request must fail clearly. For a valid
selector, the response contains exactly TLV `[0x07, 0x01, mode]` and is
transmitted using the *current* path. The device commits the new mode only
after the complete response is accepted by the port. If that send fails,
only a cached retry with the same `(CMD,SEQ)` and exact one-byte selector
payload can commit it; a different command or changed selector payload
cannot. Thus UDP→TCP ACK uses UDP and TCP→UDP ACK uses TCP. Open prepares both receive paths, sends STOP/SET_NET/PING/GET_INFO,
then applies the selector; the TCP client reconnects until the board accepts
it, and the host waits for the connection after a successful TCP ACK.

**STATUS byte** (first payload byte of every response): `0x00` OK ·
`0x01` ERR_BAD_CMD · `0x02` ERR_BAD_LEN · `0x03` ERR_PARAM · `0x04`
ERR_ORDER · `0x05` ERR_BUSY · `0x06` ERR_OVERRUN.

**Optional START refusal evidence.** On `START` / `ERR_PARAM`, a port
that implements `engine_start_fault` may append exactly 20 bytes after
STATUS: `[0x41,0x53,version=1,stage,engine,resolution,hal_status,0,revision:u32 LE,actual_res:u32 LE,expected_res:u32 LE]`.
`engine` is 1..3 (ADC1..3), or 0 if no engine was selected; `hal_status`
is the returned HAL status (0..3), or `0xFF` when no HAL call supplies
one. The two RES fields are the masked register field and its expected
value on a readback mismatch; otherwise both are `0xFFFFFFFF` (unknown).
`revision` is the raw `HAL_GetREVID()` value. Stage codes are defined in
`firmware/enf/enf.h` (`ENF_ADC_START_*`); unknown codes must not be
translated into a guessed cause. The body is emitted only when
`engine_start` failed and the optional port supplied a fault, not on
other ERR_PARAM paths. An older firmware/port may send no body and older
PC software may ignore it; success still returns exactly one SID byte.
Retries replay the cached response. This is diagnostic evidence about the
reported branch, **not proof of analog sampling or hardware health**.

### 1.3 THE CONFIG-FIRST LAW + THE CONFIG-PARITY LAW

**«همیشه ابتدا باید کانفیک ست بشه»** — the session cycle is fixed:

```
SET_ACQ_CONFIG  →  START  →  (stream)  →  STOP  →  SET_ACQ_CONFIG …
```

- START without a config since power-on → **ERR_ORDER** (refused,
  never defaulted — the device never guesses what ENF wanted).
- SET_ACQ_CONFIG / SET_TRIGGER / SET_NET / SET_STREAM_TRANSPORT while
  streaming → **ERR_ORDER** (reconfiguration only while stopped).
- The config is **sticky** across sessions until re-set or reboot —
  and always queryable (GET_CONFIG).

**«جزییات کانفیگ بین سخت‌افزار و نرم‌افزار همواره همسان بماند»** —
parity by construction, not by hope:

1. The SET_ACQ_CONFIG response echoes the **FULL EFFECTIVE config** —
   not what was requested, what the device RESOLVED (actual rate from
   the timer ladder, actual resolution, mode, K, record depth, …) as
   TLVs, plus a **`u16 cfg_checksum`** = CRC-16/MODBUS over that
   canonical TLV byte string (tags ascending, exactly as echoed).
2. The C# side stores the effective echo as **THE truth**: the run,
   the live scope, the saved `.enfcap` (the effective config is
   embedded in the capture metadata) and the `.enfsession` all carry
   it — replay and analysis can never diverge from what the hardware
   actually did.
3. On connect (and on demand) the C# issues **GET_CONFIG** and
   verifies the checksum; a mismatch is a HARD error in the UI
   («config diverged — re-configure»), never a silent display of
   assumptions.

### 1.4 TLV encoding

`[tag u8][len u8][value len bytes]`; unknown tags are SKIPPED
(forward-compatible), missing tags keep their current value on the
device. Canonical tag table:

| Tag | Field | Type | Notes |
|---|---|---|---|
| 0x01 | board_id | char[] | "STM32H743IIT6" |
| 0x02 | fw_version | char[] | semver + build |
| 0x03 | adc_count | u8 | 3 on this chip |
| 0x04 | hw_caps | u32 bitmask | bit0 dual_interleave, bit1 third_adc, bit2 dac, bit3 fast_gpio |
| 0x05 | sdram_bytes | u32 | 33554432 |
| 0x06 | dest_ip / dest_port | u32, u16 (6 B) | the SET_NET echo — same layout as the SET_NET payload |
| 0x07 | stream_transport | u8 | SET_STREAM_TRANSPORT response echo: 0=UDP, 1=TCP |
| 0x10 | channels_mask | u8 | one bit per enabled sampling unit |
| 0x11 | resolution_bits | u8 | 8/10/12/14/16 |
| 0x12 | rate_hz | u32 | requested; the ECHO carries the resolved ACTUAL |
| 0x13 | acq_mode | u8 | 0=free-run, 1=single, 2=hw-interleaved(ADC1+2), 3=tri-phased |
| 0x14 | transfer_mode | u8 | **0=RAW, 1=MINMAX, 2=AVG, 3=SKIP, 4=RMS, 5=SUM** (§2.3) |
| 0x15 | decim_k | u16 | the aggregation window K of modes 1..5 |
| 0x16 | record_samples | u32 | 0 = stream-only |
| 0x17 | pre_trigger | u32 | samples (P3) |
| 0x18 | post_trigger | u32 | samples (P3) |
| 0x19 | trig_level_code | i16 | (P3) |
| 0x1A | trig_slope | u8 | 0=rising, 1=falling, 2=both |
| 0x20 | vref_uv | u32 | e.g. 3300000 — the C# scales codes→volts AT the border |
| 0x21 | fullscale_code | u16 | per resolution |
| 0x22 | ch_gain_num/den | i32,i32 | future analog front-end scaling |
| 0x30 | stat_produced | u32 | GET_STATUS |
| 0x31 | stat_sent | u32 | datagrams handed to lwIP |
| 0x32 | stat_dropped | u32 | ring-overflow drops |
| 0x33 | stat_link_mbps | u8 | measured goodput ×10 |

### 1.5 Worked examples — the UART commands (real CRCs, computed)

```
PING (SEQ=07):
45 4E 46 01 01 07 00 00 A9 FD

SET_ACQ_CONFIG (SEQ=01): channels=1 · resolution=16 · rate=1000000 ·
mode=free-run · transfer=RAW:
45 4E 46 01 10 01 12 00 10 01 01 11 01 10 12 04 40 42 0F 00 13 01 00 14 01 00 7F 9A

SET_STREAM_TRANSPORT TCP (SEQ=31):
45 4E 46 01 2B 31 01 00 01 BB 30
```

The RESPONSES to these commands are ENFS messages on the currently
selected UDP or TCP path — §2.2 and §2.8.

---

## 2. ENF-STREAM v1.3 — the device-to-host stream plane (carries EVERYTHING back)

- **UDP remains the default** and unchanged legacy transport: device
  `192.168.137.2:50001` → PC `192.168.137.1:50000` (`SET_NET` changes
  the UDP destination). Payload ≤ **1472 bytes** (MTU-safe, no IP
  fragmentation). The board's UDP socket is send-only.
- Optional **TCP mode** uses the board as a listener at
  `board-ip:50001`; the host connects outbound. ENF still sends only
  device→host application data/responses/events on that connection (TCP
  ACKs are transport mechanics, not a host-to-board ENF data channel).
  TCP records are defined in §2.8.
- Both transports carry the same byte-identical ENFS packets after record
  framing is removed. `DSEQ`, SID, flags and chunks are transport-neutral.
  **Fire-and-forget for data; cache-and-retry for control responses**
  (§1). UDP loss is detected via `DSEQ` and counted, never retransmitted;
  TCP uses its ordered reliable byte stream. A lost control response is
  covered by command retry + the device response cache.

### 2.1 Datagram layout

| Off | Size | Field | Value |
|---|---|---|---|
| 0 | 4 | SYNC | `'E' 'N' 'F' 'S'` = `45 4E 46 53` |
| 4 | 1 | VER | `0x01` |
| 5 | 1 | SID | **0 = the control carrier** (responses/events outside any session); ≥1 = streaming session id, increments on every START — a stale SID is dropped silently by the PC (a STOP/START race can never mix sessions) |
| 6 | 2 | FLAGS | bit0: timestamp present · bits1..3: sample format (§2.3) · bit4: stats chunk present · bit5 (`0x0020`): absolute sample index present — always on data datagrams since v1.2 · bits6..7: reserved |
| 8 | 4 | DSEQ | datagram sequence, `u32` — per session when SID≥1; a free-running control counter when SID=0 (diagnostics) |
| 12 | 8 | TSTAMP | `u64` device tick (µs since boot) of the FIRST sample — present iff FLAGS bit0 (set on every data datagram in v1) |
| 20 | 8 | SIDX | `u64` absolute index of the FIRST sample in this datagram — present iff FLAGS bit5 (v1.2 addendum: every data datagram) |
| 12, 20 or 28 | … | CHUNKS | one or more chunks, back to back (28 when both TSTAMP and SIDX ride — the data-datagram case) |

### 2.2 Chunk types

**Chunk** = `[CH u8][N u16][DATA N bytes]`. `CH` 0..N-1 = sampling
unit (matches `channels_mask` bit position). Reserved ids:

| CH | Type | Payload |
|---|---|---|
| 0xFC | **EVENT** | `u8 event_code` + context TLVs — 0x01 stream_overflow (counted by name on the PC since v1.2), 0x02 trigger_hit (P3), 0x03 record_complete, 0x04 thermal/lockup warning, **0x05 fft_results (v1.2, §2.6 — the 47-byte hardware-parity report)** |
| 0xFD | **CTL_RESPONSE** | `[resp_cmd u8][seq u8][status u8][response TLVs…]` — the answer to a §1 command |
| 0xFE | **STATS** | `[u32 produced][u32 sent][u32 dropped][u32 dma_overruns]` — every ~100 ms so the PC UI shows honest live loss |
| 0xFF | **END_OF_SESSION** | after STOP: `[u32 produced][u32 sent]` — the PC reconciles its gap counter against the device's own count and reports the true loss |

### 2.3 Sample formats + THE TRANSFER-MODE FAMILY (FLAGS bits 1..3)

ENF: min-max was one method — the family is a first-class config
(`transfer_mode` + `decim_k`, §1.4 tag 0x14/0x15). All aggregation is
**on-device, per window of K samples**, per channel:

| Mode | Wire format (FLAGS code) | Bytes per sample | Preserves | Loses | Made for |
|---|---|---|---|---|---|
| **RAW** | I16 (0) / I8 (1) | 2 / 1 | everything | nothing (within the link budget) | full fidelity ≤ ~5 MS/s; record mode at any rate |
| **MINMAX** | MINMAX32 (2): `[i16 min][i16 max]` per window | 4/K | **every extreme — a 1-sample glitch is never hidden** | the shape between extremes | the top rates, glitch hunting, the display feed (our R232 PeakDetect philosophy) |
| **AVG** | AVG16 (3): `i16` mean of K (round-half-away-from-zero) | 2/K | the trend; noise averaging (HiRes) | peaks | noise floor work, slow signals |
| **SKIP** | I16 (0) of every Kth sample | 2/K | periodic shape when band-limited | everything between kept samples | the cheapest quick view |
| **RMS** | RMS16 (5): `i16` sqrt(mean x²) of K (rounded) | 2/K | the power envelope | waveform, phase | power / audio / vibration monitoring |
| **SUM** | SUM32 (6): `i32` Σ of K | 4/K | energy per window (charge!) | everything else | coulomb counting, energy — feeds the C# PowerProfiler |

**The honest bandwidth table @ 7.2 MS/s (i16, ~80 Mbit/s budget):**

| Mode | K | Mbit/s | Fits? |
|---|---|---|---|
| RAW | — | 115.2 | ✗ (fits to ~5 MS/s) |
| MINMAX | 2 | 115.2 | ✗ (K=2 min-max IS both samples) |
| MINMAX | 4 | 57.6 | ✓ |
| AVG / SKIP / RMS | 2 | 57.6 | ✓ |
| SUM | 4 | 57.6 | ✓ |
| RECORD mode | — | (download after STOP) | ✓ any ADC rate |
**THE PC SIDE SPEAKS THE FAMILY NOW (R282, 2026-10-04 — not one wire byte changed):**
the C# parser decoded only RAW/I8 until R281 — every aggregate datagram
counted as **Garbage** (the promissory class: the firmware packed the
family since P0, the twin mirrored it, the app never read it). Since R282:

* **The decode:** MINMAX32 interleaves each window's `[min][max]` into the
  stream in order (the display keeps every peak); AVG16/RMS16 read one i16
  per window; SUM32 lands in its own `SumWindows` list — an i32 that never
  truncates into the i16 sample stream. SKIP rides plain I16 (no code of
  its own — `enf_stream.c` line 75), so the RAW path already covers it.
* **The K TLV is conditional:** tag 0x15 rides the SET only with an
  aggregate mode — a RAW session's payload stays byte-identical to the
  R278 goldens, and the board's own gate forces k=1 on RAW anyway.
* **Selectable from the PC:** the scope's acquisition row carries XFER + K
  (RAW default, no persistence for tool toggles); `Configure` sends mode+K,
  the echo must verify BOTH, and the client refuses the misconfigurations
  before the wire (an aggregate needs K ≥ 2; RAW ignores K).
* **The honest rates:** `EnfStreamLimits.WireValuesPerSecond` (MINMAX ships
  2·rate/K wire values per channel, the rest rate/K) feeds a mode-aware
  sender ceiling — 3 × 1 MS/s RAW still refuses, 3 × 1 MS/s MINMAX ÷4 =
  1.5 M wire-values/s ships. `EffectiveSampleRateHz` (MINMAX 2·rate/K, else
  rate/K) becomes the app's ONE grid — the taps, the meters, the FFT, the
  recorder and the tap header all ride it; Capture Rate ≠ Transfer Rate,
  and the display never mistakes one for the other.
* **The RX meter:** the census line carries `rx=<datagrams/s>/<B/s>/ovf=`
  from the device's own counters — the receive plane's delivery against
  the demand, per second (his «آیا استاندارد و به‌اندازه دریافت
  می‌کنی؟» gets its number).


Per-channel transfer modes are a v2 extension (the TLV space allows
it); v1 is session-global.

### 2.4 Worked examples (real bytes, computed)

```
A data datagram — SID=1, FLAGS=0x0021 (tstamp + sample index, I16),
DSEQ=42, t=0, sample index=0,
CH=0 (channels_mask bit position, R243 ruling), N=8 (DATA byte length,
R243 ruling), four samples [+100, −200, +300, −400] in the SIGNED i16
wire domain (R243 ruling):
45 4E 46 53 01 01 21 00 2A 00 00 00 00 00 00 00 00 00 00 00
00 00 00 00 00 00 00 00 00 08 00 64 00 38 FF 2C 01 70 FE
(39 bytes — the golden `g_dgram_data_doc` the firmware host battery
pins, byte for byte)

The ACK to the §1.5 SET_ACQ_CONFIG — SID=0 (control carrier, no
tstamp, chunks at offset 12), control DSEQ=5, CTL_RESPONSE with the FULL
parity echo: [resp 0x90][seq 01][status 00][u16 cfg_checksum = 0x6773]
[the 14 canonical echo TLVs, tags ascending] (87 bytes total — computed
by the twin, verified by the host C tests):
45 4E 46 53 01 00 00 00 05 00 00 00 FD 48 00 90 01 00 73 67 10 01 01
11 01 10 12 04 40 42 0F 00 13 01 00 14 01 00 15 02 01 00 16 04 00 00
00 00 17 04 00 00 00 00 18 04 00 00 00 00 19 02 00 00 1A 01 00 20 04
A0 5A 32 00 21 02 FF FF 22 08 01 00 00 00 01 00 00 00

The PING response — [resp 0x81][seq 07][status 00][uptime 123456]
["enf-hw 0.1.0"]:
45 4E 46 53 01 00 00 00 04 00 00 00 FD 13 00 81 07 00 40 E2 01 00
65 6E 66 2D 68 77 20 30 2E 31 2E 30

An EVENT datagram — stream_overflow on the control carrier (SID=0),
context as stat TLVs (R243 ruling): produced 1000000 / sent 999000 /
dropped 1000:
45 4E 46 53 01 00 00 00 06 00 00 00 FC 13 00 01 30 04 40 42 0F 00 31 04
58 3E 0F 00 32 04 E8 03 00 00
```

### 2.5 The loss contract (both ends already believe it)

The device counts `produced` vs `sent` vs `dropped`; the PC counts
received datagrams and reconstructed samples; after STOP the
END_OF_SESSION chunk lets the PC state the session truth:
`received/produced`, the gap list, the honest verdict. **A lost
datagram is a counted gap in the record — never interpolated, never
hidden.** A lost CONTROL RESPONSE is recovered by the host retry + the
device response cache (§1) — the only retransmission in the whole
system, and it rides the command plane, not the data plane.

---

### 2.6 THE FFT PLANE (v1.2 — R280, the hardware-parity instrument)

**The law:** the board's own FFT engine (the FFTA port,
`firmware/enf/enf_fft_engine.c`) runs the SAME config the C# analyzer
runs, on the SAME stream, and reports its results back — a second
opinion rendered beside the software's in the FFT analyzer's parity
panel. OPT-IN ONLY (the panel's checkbox, never persisted); disabled,
the engine costs one branch per poll.

**SET_FFT_CONFIG (0x16)** — five value TLVs, tags after the firmware's
free `0x24..0x28` span (an old flash answers `ERR_BAD_CMD`; the panel
reports "flash predates R280" and keeps the software analyzer):

| Tag | Field | Type | Law |
|---|---|---|---|
| 0x24 | enable | u8 | 0/1 — the only gate; 0 = the engine goes silent |
| 0x25 | window | u8 | the ENGINE's own enum: 0 Rect · 1 Hann · 2 Hamming · 3 Blackman · 4 FlatTop · 5 Kaiser (β 8.6) · 6 Gaussian (σ 0.4). **Blackman-Harris has no counterpart — the C# side refuses it by name**; the parametric PARAMETERS do not ride the wire (FFTA's own defaults) |
| 0x26 | size | **u16** | 256..8192 power of two by default (`ENF_FFT_MAX_LOG2` = 13, single-sourced in `enf.h` — his memory map's law: the 14 ceiling's arena+scratch = 384 K does not fit his measured 204.4 K app in 512 K RAM_D1; 16384 rides a `LOG2=14` override where RAM allows), **refused at the command**: anything above the build's arena answers `ERR_PARAM` (32768 was the silent-drop trap the R280a fixup closed), never a committed config the engine silently cannot run |
| 0x27 | remove_dc | u8 | 0/1 — the analyzer's own checkbox |
| 0x28 | channel | u8 | 0..2, must be in the session's channels mask |

Echo = `[u16 ck LITTLE-ENDIAN][the five TLVs]` (ck = CRC-16 of the TLV
span, carried LE like every u16 on this wire — v1.2 fixup: the C#
battery's first hand-written golden laid the value down big-endian and
his console caught it, 2813/1) — the
same checksum-AND-values parity as SET_ACQ_CONFIG. Legal while
STREAMING (the one command that is — the analyzer's live-change law);
a shape change (size/rate/window/dc) re-inits the engine's context.

**THE RESULTS EVENT (0xFC, ev 0x05 — 47 bytes):**

| Off | Field | Type | Law |
|---|---|---|---|
| 0 | ev | u8 | 0x05 |
| 1 | seq | u32 | the engine's own sequence (per session) |
| 5 | f0 | u32 | mHz (the parabolic interpolation's fundamental) |
| 9 | A1 | f32 | V — the PEAK-BIN amplitude (the C# lobe-fit reads the true tone; the divergence is documented, not an error) |
| 13 | RMS | f32 | V — the time-domain RMS of the RAW pulled window, **DC included** (the C# TotalRms law; measured BEFORE the processor windowed the buffer) |
| 17 | SNR | f32 | dB — the engine's own law (signal = the single peak bin's power; the C# guard law sums the whole lobe — the ~2-3 dB definitional delta is documented in mirror_r280 C4) |
| 21 | THD | f32 | % |
| 25 | SINAD | f32 | dB |
| 29 | ENOB | f32 | bit |
| 33 | SFDR | f32 | dB |
| 37 | floor | f32 | dB — the engine's mean-amplitude floor, converted to dB (−240 when silent) |
| 41 | peak_bin | u16 | |
| 43 | window | u8 | the engine code in force |
| 44 | size_log2 | u8 | |
| 45 | flags | u8 | bit 0 = DC was removed |
| 46 | rsv | u8 | 0 |

### 2.7 THE DAC PLANE (v1.3 — R282m, the AWG upload)

His «فاز اصلی» order: both dock channels (0 = DAC1_OUT1/PA4,
1 = DAC1_OUT2/PA5), any wave, any frequency. **The host owns the
integers** (the C# Core `DacClock` planner: N points, PSC, ARR — the
exactness lives in the clock, never in bent samples, the R229 law on
wire); **the device obeys and echoes its own state after EVERY frame.**

**SET_DAC (0x17)** — the TLV plane:

| Tag | Field | Type | Law |
|---|---|---|---|
| 0x29 | enable | u8 | 0 = the STOP frame (parks the pin; the table stays) |
| 0x2A | channel | u8 | 0 = PA4, 1 = PA5 |
| 0x2B | points | u16 | N, 16..4096 — the table length |
| 0x2C | psc | u16 | the host's timer prescaler (both TIM7 and TIM2 sit on APB1 at 240 MHz — ONE planner math, exact for both channels) |
| 0x2D | arr | u16 | the host's timer period |
| 0x2E | target_mhz | u32 | mHz, informational (the integers rule) |

A CONFIG frame (points+psc+arr present) ARMS the receiver: received = 0,
running = 0; a running channel is parked first (a half-old waveform
never plays). A STOP frame (enable 0, no points) parks the pin
idempotently.

**SET_DAC_DATA (0x18)** — the BINARY plane (the TLV length byte tops at
255; a table chunk cannot ride a TLV): `[ch u8][pad u8 = 0][count u16
LE][count x u16 LE codes]`, count 1..510 (4 + 2x510 = 1024 = the
payload ceiling, exact). The device appends at ITS OWN cursor; the
completing chunk hands the whole table to the port (its law: copy into
the 32-B-aligned DMA buffer, CLEAN the D-cache over the used span
rounded up to a line, NDTR = N, timer + DMA + DAC armed). Ch A rides
TIM7 TRGO (TSEL 6, the proven TestTones path), ch B rides TIM2 TRGO
(TSEL 1); a pacing over the 1 Msps DAC wall (AN4566) is refused by the
PORT with the numbers; the TestTones conflict resolves by takeover (the
newer command wins, the DBG line says so).

**The echo (both commands)** = `[u16 ck LE][TLVs]`, ck = CRC-16 of the
TLV span (the same checksum-AND-values parity as 0x10/0x16):

| Tag | Field | Type | Law |
|---|---|---|---|
| 0x31 | points | u16 | the table length the device holds |
| 0x32 | psc | u16 | as configured |
| 0x33 | arr | u16 | as configured |
| 0x34 | received | u16 | codes stored so far — the progress truth the host verifies per frame |
| 0x35 | running | u8 | the completing chunk applied and the engine started |

The host's law (EnfDevice.SetDacWaveform): every frame's echo is
verified (points/psc/arr must match the plan; received must equal the
cumulative codes sent — an ACKed-but-not-stored chunk is refused WITH
THE NUMBERS; a true response-loss resend rides the same seq and the
board's (cmd,seq) cache, never double-storing); the final echo must
show received = N and running = 1. An old flash answers ERR_BAD_CMD
(the panel reports "flash predates R282m").

**The engine's own laws** (pinned by `firmware/enf/tests/test_ffta_parity.c`,
27/27): one analysis per FULL NEW window of the configured channel (the
cursor is `produced` — grid samples since START; the pull reads the
last N samples through the port's `sample_fn` at absolute indices); the
i16→volts law is the wire's own (`(raw+32768)/65535·vref`); the metric
guard is the WINDOW's ENBW (`exclusionBins = ceil(ENBW)+4` — the C#
preset's own skirt law; without it an off-bin tone's skirt counts as
noise and SNR reads ~44 dB low); RMS is accumulated before
`FFTA_ProcessF32` (the processor works in the time buffer).

**The arena's placement (the linker question, pinned — and MEASURED,
his map):** the engine's five static arrays are PLAIN `.bss` — no
section attribute, no linker-script requirement (the library's own
`libs/FFT_lib/platform/ffta_memory_sections.ld` is optional integrator
guidance; FFTA itself forces nothing). At LOG2=14 the arena is exactly
**262,160 B ≈ 256 KB** (time 65,536 + win 65,536 + spec 8193×8 =
65,544 + mag 32,772 + phase 32,772); at the default LOG2=13 it is
131,088 B = 128 KB; CPU-ONLY — the samples arrive through `sample_fn`,
the SAME pull the stream packer uses, so the cache-coherency law is
inherited and the engine opens NO new DMA path. **His own map closed
the budget**: RAM_D1 460.42/512 KB on the R280 build = his app's
204.40 KB + the LOG2=14 arena's 256.02 KB (to 0.1 KB). A stock script that heaps `.bss` into
RAM_D1 therefore needs NO edit, and the script's own
`._user_heap_stack` guard turns an overflow into a LINK ERROR — a
misfit can never land silently. The optional DTCM upgrade (the
library's "fast work buffers" home): the arena fits a 128 K DTCMRAM
only at `ENF_FFT_MAX_LOG2` ≤ 12 (64 KB at N=4096; the 128.0 KB at
N=8192 just misses) — the ceiling is single-sourced in `enf.h`, so a
build-time drop tightens the wire's own size refusal automatically;
the placement itself would ride
`__attribute__((section(".dtcmram")))` + the fragment's `.dtcmram`
output section. Post-rebuild check: the `.map` must show
`_fft_time`/`_fft_win`/`_fft_spec`/`_fft_mag`/`_fft_phase` in RAM_D1
(0x2400_xxxx) and `.bss` + `._user_heap_stack` inside 512 K.

**THE SPEED BUILD (R281 — his bench: «خیلی کند … سیستم سنگین شده»):**
the engine selects `FFTA_BACKEND_NATIVE_FAST` — with his build's
`FFTA_USE_CMSIS_DSP` it rides `arm_rfft_fast` (his own ~µs bench at
N=4096); the first draft hardcoded the portable reference and his board
ran an O(N²) DFT per analysis. The CMSIS path needs its own memory:
`backendScratch` = **2N floats** (the CFFT is in-place and its in/out
must not alias) + the state — both wired in the engine, sized by the
arena. THE RECIPES (one source, two builds):

| Build | Defines | Arena home | Ceiling | RAM_D1 total (his 204.4 K app) |
|---|---|---|---|---|
| default (CMSIS) | his `FFTA_USE_CMSIS_DSP` (+ the fast-atan2/accum/profiling defines) | `.bss` → RAM_D1 | **8192** (`LOG2=13`) | 204.4 + 128.0 arena + 64.0 scratch ≈ **396 K / 512 K (77%)** |
| default (no CMSIS) | — (the host batteries) | `.bss` → RAM_D1 | 8192 | 204.4 + 128.0 ≈ 332 K (65%) — the scratch pays ZERO (R281a) |
| **the DTCM speed build** | the CMSIS defines + `ENF_FFT_ARENA_DTCM` + `ENF_FFT_MAX_LOG2=12` | `.dtcmram` (his linker section) | **4096** — the `#error` guard makes LOG2>12 a BUILD error (64 K + 32 K + state ≈ 96 K of the 128 K DTCM) | RAM_D1 back to his app alone (~204 K, 60% free) |
| LOG2=14 override | `ENF_FFT_MAX_LOG2=14` | `.bss` → RAM_D1 | 16384 | 204.4 + 256.0 + 128.0 = **588 K — DOES NOT LINK** on his board (needs ≤128 K of other .bss) |

The same parity battery runs BOTH backends on the host (`run.sh`'s
`test_ffta_parity_cmsis` — CMSIS-DSP compiles on the host through its
own `__GNUC_PYTHON__` path): one law, both backends, both green. The
DTCM ceiling drop is honest on the wire too — a size the build cannot
run is refused at the command (`ERR_PARAM`, the R280a law).

### 2.8 Selectable stream transport (v1.3)

`SET_STREAM_TRANSPORT` selects the delivery path for the complete ENF
stream plane: CTL_RESPONSE, events, stats, end markers, and acquisition
data. It changes no ENFS header, chunk, DSEQ, or sample encoding. The existing
10,000,000-byte/s admission limit is unchanged: its established estimate uses
the legacy UDP packet-cost model and is not a measured TCP-throughput promise
(it does not price the TCP record prefix or TCP/IP headers separately).

| Mode | Board role | Host role | Wire record |
|---|---|---|---|
| `0` UDP (default) | Send-only UDP source, normally `board-ip:50001` | Bind configured UDP listen port; pin packets to the board IPv4 address | One complete ENFS packet per UDP datagram |
| `1` TCP | Listen on TCP port `50001`; accept one active host peer (a newer peer replaces the old one) | Connect outbound to `board-ip:50001`; reconnect after a peer reset | `[length u16 LE][ENFS packet]` |

The 2-byte TCP length is the ENFS packet size only (12..1472 bytes); it
does not include the prefix. A TCP `Read` is not a packet boundary: hosts
must support split prefixes, split payloads, and multiple coalesced records.
After removing the prefix, the bytes are identical to the UDP packet and
are passed to the same parser. The device does not accept host application
payload on the TCP connection; only TCP-level acknowledgements travel in
the reverse direction.

`SET_NET` still configures the UDP destination only. TCP uses the board IP
from host settings and the fixed board listener port. On Open, the host
starts both UDP and TCP receive paths before issuing control commands;
TCP clients retry while a lazy listener is not yet ready. The host sends
STOP → SET_NET → PING → GET_INFO → SET_STREAM_TRANSPORT and waits for the
TCP peer after a successful TCP ACK. The ACK ordering and retry/cancel
behavior are part of §1.2. A selector received while analog or logic
acquisition is active is refused with `ERR_ORDER`; transport changes occur
only at a stopped-session boundary.

## 3. IMPLEMENTATION RULINGS (R243 — pinned by the twin before the C)

The v1.1 text left four details ambiguous and carried three wrong example
bytes; the twin caught every one of them before the firmware was written.
These rulings are now THE contract (byte-pinned in
`tools/mirrors/mirror_hw_proto.py` and `firmware/enf/tests/enf_goldens.h`):

1. **resp_cmd** in CTL_RESPONSE = `CMD | 0x80` (0x81 PING, 0x90 SET, …).
2. **Data chunk CH** = the channels_mask **bit position** (0-based); the
   §2.4 example said CH=1 with mask=0x01 — corrected to CH=0.
3. **Chunk N** = the DATA **byte length** for every chunk type (a skipping
   parser needs bytes to skip unknown chunks); the §2.4 data example said
   4 for 8 bytes — corrected. Sample count derives from N and the format.
4. **The wire sample domain is SIGNED i16/i8** (the format names and the
   §2.4 negatives say so; round-half-away-from-zero only makes sense
   signed). The device converts ADC codes → signed at the pack boundary;
   the C# converts back via the echo's vref/fullscale. MINMAX is the
   signed min/max (the signal extremes); SUM is i32; RMS clamps at 32767.
5. **EVENT context** is TLVs (tags 0x30/0x31/0x32), not raw u32s; events
   ride SID=0. STATS rides the session SID (FLAGS bit4). END_OF_SESSION
   rides the ENDED session's SID, after the STOP response.
6. **The rate ladder is the timer truth**: rate = 240 MHz / integer
   divisor, nearest, backed off under the mode cap. 3.6 MHz is NOT
   representable (240/3.6 = 66.67) → the single-ADC top is **3 582 090
   Hz**; 240/33 = 7 272 727 exceeds the 7.2 M cap → **7 058 824 Hz**;
   tri-phased → **10 434 783 Hz**. A REQUEST above the cap is ERR_PARAM
   (in any TLV order — (rate, mode) is validated as a pair after all
   TLVs, including the sticky-rate case); a sticky rate above a NEW
   mode's cap is ERR_PARAM. Exact top rates need the P1 trigger-timer
   kernel mux — never a lie in the echo.
7. **Order gates:** START before any SET → ERR_ORDER; START while
   streaming → ERR_ORDER; SET/SET_TRIGGER/SET_NET/SET_STREAM_TRANSPORT
   while streaming → ERR_ORDER; STOP is idempotent (reports the last
   session's finals).
   `record_samples > 0` → ERR_PARAM until P3. Empty TLV payload = legal
   no-op re-commit. TAG_FULLSCALE (0x21) is derived — incoming ignored.
8. **The response cache** is a single slot (one outstanding command per
   the host law); a re-received (CMD,SEQ) re-emits the identical chunk in
   a NEW datagram (new control DSEQ) without re-executing.
9. **GET_CONFIG from power-on** echoes the effective DEFAULT config with
   its checksum (parity exists before the first SET; START still refuses
   until one explicit SET — config-first).
10. **Parser bounds:** LEN>1024 is rejected before waiting for the
    payload; any bad frame (VER/CRC/LEN) drops ONE byte and re-hunts (a
    valid frame buried in the garbage is still found); the pending buffer
    is bounded (2048) — under a garbage flood the oldest bytes go first,
    counted as garbage. The C library and the twin share the bound
    (static check #94).
11. **The per-poll send budget (R243j):** the device sends at most
    **2048 samples per ENF_Poll** (aligned to K); the excess of the
    time-based deficit is *generated-and-dropped* — counted in `dropped`
    with one overflow event — and `produced` still tracks the full
    generation. WHY: the send path can block ~wire-time per datagram;
    an unbounded catch-up batch starves the command plane (the 512-byte
    UART ring overflows in ~5 ms at 1 Mbaud — STOP gets shredded, the
    session runs away; observed live on the R243 bench). The command
    plane's responsiveness is sacred; throughput limits are reported
    honestly through the loss contract instead. Pinned in the twin +
    `ENF_POLL_BATCH_MAX` (static check #94).
12. **The datagram emit threshold + hold/flush (R243k):** a data
    datagram is sent only when its chunk payload is ≥ **700 bytes**
    (or on flush). At low rates with a fast loop, tiny datagrams drown a
    slow link in per-frame ethernet overhead (observed: 200 kS/s
    delivered at 22% — ~13k tiny frames/s saturated the 10 Mbps link
    with preamble+header+IFG). The under-filled tail is **HELD** at the
    packing cursor (`pack_pos`), flushed on STOP so the finals stay
    exact; sub-window remainders that can never pack are counted
    dropped. The accounting invariant: **produced = sent + dropped +
    held**, and at session end **produced = sent + dropped** exactly.
    All three counters are in **SAMPLES** (a datagram's worth =
    windows × K × channels). The UART ring is **4096 bytes** (41 ms at
    1 Mbaud) — the send path may legitimately block a few ms per
    datagram on a slow wire, and the command plane must survive it.
    Pinned in the twin + `ENF_DG_EMIT_MIN` (static check #94).

13. **The session epoch clears the response cache (R244a):** a START
    or STOP that actually *executes* clears the cache first; the
    dispatcher then caches that boundary command's own response, so
    retries of the START/STOP stay idempotent and everything older is
    gone. WHY: cached answers are only valid within the session epoch
    they were produced in — the 2026-09-29 forensic (a bench re-run
    after a crashed attempt) showed the hazard class: a stale cached
    answer can neuter a safety command or validate a step without the
    device doing anything. With today's single-slot cache the law is
    mostly forward-compatibility, but its OBSERVABLE contract is pinned
    in the twin + host C tests: a blind STOP after a START always
    executes (kills any leftover session), and a START after a boundary
    always re-executes (sid advances).

14. **The µs-clock divisor is c_k, decoded from the registers (R244b):**
    DWT CYCCNT counts **c_k** — the CM7 CPU clock = `SYSCLK >> D1CPRE`.
    On the H7, `SystemCoreClock` and `HAL_RCC_GetHCLKFreq()` carry the
    **BUS clock** (c_k >> HPRE — 240 MHz in the standard 480 MHz
    CubeMX config; the H7 HAL's GetHCLKFreq literally returns
    `SystemD2Clock` while side-effecting `SystemCoreClock = c_k`, and
    older HAL/CMSIS pairs can leave the variable at the bus value
    too). Dividing CYCCNT by the bus value ran the µs clock at
    **exactly 2.00× wall** — bench-measured 2026-09-29: PING probe
    Δuptime 8.24 s vs Δwall 4.12 s, steady delivery 405 kS/s at a
    configured 200 kS/s. The port therefore computes the divisor ONCE
    at init as `HAL_RCC_GetSysClockFreq() >> D1CPRE` (register decode,
    no variables) and caches it. Pinned in the port stub tests with
    the real board topology (SYSCLK 480 / D1CPRE /1 / bus 240).

15. **The bench verifies, never trusts (R244c):** every safety
    assumption the bench makes about the device is CHECKED, never
    assumed. (a) The opening blind STOP uses a **fresh random SEQ
    every run** (a fixed SEQ can collide with a cached answer on an
    older firmware) and the bench **verifies the device actually went
    idle** — a quiet window with zero data datagrams — retrying with
    new seqs and aborting loudly if a leftover session survives; it
    also REPORTS what the stop found (idle vs killed-a-live-leftover,
    with the finals). (b) The STREAM window is **two-sided**
    (0.80×–1.15× of expected): over-delivery fails just like
    under-delivery — the 2026-09-29 run delivered **2.93×** expected
    and the old one-sided ≥90% check PASSED it. (c) The SET_ACQ echo
    is checked by **VALUE** (rate + resolution), not just checksum
    parity — a stale cached echo passes any checksum while the device
    silently runs a different config. (d) PING uptime must be
    monotonic across distinct-SEQ PINGs (a stale cached answer is
    flagged). (e) Progress prints carry the live implied rate vs the
    configured rate — a fast µs clock is visible in real time, not
    only in the post-mortem probes. (f) The verdict is **span-based**
    (R244d): the session's sample count is judged against its OWN
    measured span (START sent → STOP response, decomposed into
    start-response + window + stop-response latencies, all printed),
    and the pre-window / post-window counts are REPORTED — the parser
    counts everything the sid ever delivered, so a window-only
    expectation against a whole-session count is arithmetic garbage
    (the run that read "1.89×" had a perfect steady 200 kS/s).
    (g) The µs-clock probes are **hard verdict steps** (R244f): both
    the PING Δuptime-vs-Δwall ratio and the STATS arrival cadence must
    land in **0.95–1.05** — the session paces itself on `now_us`, so a
    ratio away from 1.00 distorts every rate, timestamp and uptime the
    device reports (the board measured 2.00×/1.9× on the
    variable-divisor builds before R244b). (h) **The serial plane is
    machine-checked for the one unbreakable law** (R244g): the device
    NEVER puts protocol bytes on its serial TX — the plane is PC→device
    by design and leakage would break the one-way contract and the
    concealment law; that FAILs the bench. Plain debug TEXT is the
    bring-up engineer's prerogative (reported as a note, never a FAIL)
    — the absolute-silence requirement applies from P1 productization
    onward, not to bring-up boards.

17. **The packing cursor is session-scoped (R245a):** START resets
    `pack_pos` together with produced/sent/dropped, and the poll resyncs
    `pack_pos ≤ produced` before the backlog arithmetic — a packing
    cursor may NEVER exceed the generation counter. WHY: the counters
    are u32; a cursor inherited from a previous session makes
    `(target − pack_pos)` wrap to ~2^32, the R243j budget "cut" then
    reports ~4.29e9 samples dropped, and the batch's
    `end = n_from + n_count` wraps so the packing loop never runs while
    the `produced := n` writer freezes the counter at ~2^32−2046 with
    sent=0 — the 2026-09-30 board freeze, reproduced number-for-number
    (session 2 of a boot: dropped = 4,294,544,715 exactly; session 3:
    frozen silent). The first session after every boot is clean, which
    is why every earlier bench was green. READING RULE: counters at
    2^32-scale = cursor poisoning, NEVER a clock fault (the probes
    said 1.00× and were right). Pinned: twin §12c + host C §13c (both
    fail on the pre-fix code — probe-FAIL verified) + the benchsim
    executable model of the old bug, which the bench must FAIL with
    the wrap diagnostic.

18. **The P1f engine contract (R250 — supersedes the R246 single-channel
    text):** the ADC engines live in the PORT (the only HAL file) and
    OWN production; the library stays portable and the protocol stays
    byte-identical. The port provides four optional hooks:
    `engine_start(rate)` (may REJECT and START then answers ERR_PARAM —
    the rate WINDOW is real silicon: at the 36 MHz ASYNC kernel
    (`ADC_CLOCK_ASYNC_DIV1`, the helper v0.2 PLL2 tree — the P1 30 MHz
    PCLK2/4 law is superseded) 16-bit conversion takes 17 cycles
    (8.5+8.5, AN5354 Table 11) = 472 ns → a 2.117 MS/s ceiling, the cap
    is 2.0 MS/s; and the 16-bit ARR FLOOR: a rate below 240 MHz/65536
    ≈ 3663 Hz has no PSC=0 solution and is refused rather than
    silently truncated — a latent -p1a..-p1e bug nobody had asked a
    slow enough rate to see), `engine_stop` (freezes the cursors; the
    finals stay readable — and after STOP the status NEVER reports new
    loss again: `lost` is only computed while any engine runs, the
    frozen-no-loss law, pinned in BOTH the port and the twin),
    `engine_status` (returns the GRID cursor W = **min(Wᵢ)** — the
    slowest engine paces the session, the INTERSECTION law — and
    through `*lost` the grid samples the fastest ring lapped past the
    pack cursor, each counted exactly once, once), and `engine_sample`
    (feeds the SAME `sample_fn` hook the packer already pulls).
    THREE engines, one per channel — ENF's ruling: one pin per ADC,
    each converting exactly one channel, each paced by its own timer
    (level 1): CH1 = PA3/ADC1_INP15/TIM6_TRGO/DMA1_S1 (req 9, ring
    0x3000C000), CH2 = PA6/ADC12_INP3/TIM8_TRGO/DMA1_S4 (req 10, ring
    0x30014000), CH3 = PF7/ADC3_INP3/TIM3_TRGO/DMA1_S5 (req 115, ring
    0x3001C000 — ENF's 2026-09-30 ruling: NOT the CubeMX-drawn
    BDMA_Channel0; BDMA is the D3 trap, it only reaches SRAM4 while
    the rings live in D2 SRAM; ADC3 hangs on AHB4, its clock bit is
    RCC_AHB4ENR.ADC3EN with the dummy-read after enable). The session
    channels mask may be any subset of 0x07 — the P1 single-channel
    law is RETIRED. The arms roll back as a unit (a late failure
    disarms what already armed). Counters are in GRID units: one unit
    = one sample per ACTIVE channel (a datagram with 240 windows on
    three channels carries 240 units, not 720; the single-channel
    numbers are unchanged and `produced = sent + dropped` holds as
    ever — the grid law, twin-pinned §12g after the round caught the C
    still multiplying by nch). In engine mode W replaces the
    time-arithmetic target; ring laps are honest loss (dropped AND
    dma_overruns, one overflow event per session); the per-poll budget
    caps the SEND batch only — there is NO generate-and-drop in engine
    mode (the backlog lives in the rings: 16384 samples = 16.4 ms at
    1 MHz; LAW: the main loop must poll faster than ring_time/2).
    Values: raw 16-bit codes, offset-binary → signed at the border
    (`raw ^ 0x8000`: 0 V reads −32768, VDDA/2 reads 0, VDDA reads
    +32767); the PC converts to volts as (s + 32768)/65535 · VREF.
    The port enables its OWN GPIO clocks in arm (GPIOA/GPIOF —
    self-contained, never trusting Cube to have touched the pad).
    Pinned: twin §12e/§12g + host C §13d/§13g (probe-FAIL verified on
    the loss accounting and the grid law) + port stub §7 (20 checks:
    the per-ADC bring-up, the cursor math, the intersection law, the
    frozen-no-loss freeze) + benchsim's engine-mode scenarios.

19. **The DAC test tones are bring-up scaffolding, not protocol
    (R247):** ENF has no signal generator, so the board's own DAC1 is
    the analog reference: `ENF_DAC_TestTones()` (called once from
    main.c USER CODE 2) drives **PA4 = DAC1_OUT1 → 50 Hz sine** and
    **PA5 = DAC1_OUT2 → 100 Hz sine**, both mid 2048 ± 1750 counts
    (≈ 2.81 Vpp at VDDA 3.3 V, output buffer ON). TIM7 TRGO paces both
    channels at 20 kHz (ARR 11999, the same 240 MHz/rate shape as
    TIM6); DMA1_Stream2/Stream3 (DMAMUX requests DAC1_CH1=67,
    DAC1_CH2=68) stream 400-/200-step flash tables circularly into
    DHR12R1/R2. Register-level DAC (the HAL_DAC module may not be
    compiled in), register-level bus clocks (RCC_AHB1ENR.ADC12EN,
    RCC_APB1LENR.DAC12EN — the macro NAMES drift across H7 HAL
    releases; the -p1a build's three errors), HAL_DMA/HAL_TIM for the
    rest. Idempotent + conflict-guarded (an owned stream/DAC → honest
    -1, and `-p1c` makes a refused start SPEAK — a boot `DBG dac:` line
    reports the live CR/SR/DOR/NDTR/TIM7 state, R244g debug text); the
    guards read the registers only AFTER the bus clocks are enabled (a
    read on an unclocked peripheral is undefined and can read as "owned"
    — the first `-p1b` board round: the tones never started and every
    capture read a dead ~0.2 V pin). From `-p1d` the state is printed
    once per SECOND from the poll path (a boot print is missed whenever
    the terminal opens after boot) and `capture` PINGs first (the fw
    string, in band) and echoes the DBG lines — one capture run answers
    by itself: which build, was the call made, what the registers do.
    From `-p1e` the tones AUTO-START inside `ENF_STM32_Init()` (the
    -p1b/-p1d rounds lost three flashes to a missing main.c line —
    bring-up scaffolding must not depend on a manual call); a refused
    start carries a reason code in the diag line (tables / DMA-owned /
    DAC-owned), so "NOT STARTED" never hides a silent refusal. `ENF_DAC_TestTones_Stop()` frees
    PA4/PA5 back. The analog
    loopback is one wire: PA4 → PA3, then `capture` must read
    ~50 Hz. The protocol DAC (R211: 2 DAC + 16 PWM/latch) replaces
    this in its own epoch — the scaffolding is DELETED then.
    Pinned: port stub §8 (13 checks) + the twin's `serve --engine`
    → `capture` loopback (the analyzer: twin §12f). The capture tool
    (`mirror_hw_proto.py capture --com COM5 --rate 200000`) is the
    analog eye until the C# scope window exists: samples →
    counts/volts/frequency + envelope and zoom plots.

20. **The PWM generator is bring-up scaffolding, not protocol (R250):**
    ENF has no signal generator and the ENF-CTL DAC/PWM epoch (R211)
    has not landed — but the bench needs a known signal with a known
    DUTY to prove CH3 end-to-end. `ENF_PWM_Setup(freq_hz, duty_pct)`
    (register-level, port-only) drives **PH10 = TIM5_CH1 (AF2,
    push-pull, very-high)**: PSC = ceil(240M/f/65536), ARR =
    240M/(PSC+1)/f − 1, CCR1 = duty·(ARR+1)/100 — a pure-hardware
    waveform at zero CPU, any frequency the 16-bit PSC/ARR ladder can
    express. `ENF_STM32_Init()` AUTO-STARTS it at **1 kHz / 30 %**
    (the §12 acceptance numbers — the -p1d/-p1e lesson: scaffolding
    must not depend on a manual call); `ENF_PWM_Stop()` parks it. The
    once-per-second diag rides the DAC line (`DBG pwm: TIM5.CR1= …
    PSC= … ARR= … CCR1= …`) and every Setup prints a boot/retune
    self-report. The bench loop is ONE wire: **PH10 → PF7** and CH3
    must read ~1 kHz at ~30 % duty (the round-5 metrology reads both,
    edge-immune). With the loop in place the tone map becomes
    PA4→PA3 = 50 Hz, PA5→PA6 = 100 Hz, PH10→PF7 = 1 kHz/30 % — all
    three engines provable with three jumpers. `capture` grew
    `--channels MASK` (1 = CH1, the default and the pre-P1f
    behaviour; 3 = CH1+CH2; 7 = all three) and reports per-channel
    counts/volts/frequency/duty (above-mid fraction). Deleted with the
    DAC scaffolding when the R211 protocol lands. Pinned: port stub
    §9 (7 checks: the auto-start values, the PH10 pad config, the
    retune math at 2 kHz/50 % and 100 kHz, bad-input refusal, stop
    parks, restart) + the twin's —echo-pwm bench round.


16. **Host-tool drains are TIME-bounded, not just count-bounded
    (R244e):** a receive loop capped only by a datagram COUNT waits
    for FUTURE arrivals to fill the cap — under a steady flood that is
    seconds of waiting, during which the awaited control response sits
    parsed-but-unscanned and the device streams on. Measured on the
    loopback twin: "START response in 3.00 s" from a device answering
    in 0.05 s; the same starvation made every board session run ~3.8 s
    against a 2 s window and inflated the first progress print of all
    three bench runs (the "early burst" theory is RETRACTED — the
    device was innocent). Every drain carries a wall-clock cap
    (~50 ms); leftovers come on the next call. Pinned by the new
    `benchsim` mode: the real bench exercised against the twin over
    loopback — a healthy device must score 10/10 with a prompt START
    and ~1.00× probes, and a simulated 2×-fast clock must FAIL the
    STREAM verdict. The bench is code too; it had bitten the board
    three times (R243i hang, R243k detector, R244e starvation) before
    it got a regression harness of its own.

## 4. Versioning & compatibility law

- `VER` gates parsing: an unknown major → the frame/datagram is
  skipped and counted; new FLAGS/TAGS/chunk types are additive within
  a version.
- The C# side keys every behavior off GET_INFO's `hw_caps`/descriptor —
  capability-driven, never model-driven (the same PC build talks to a
  1-ADC G-series port or an FPGA later).
- The protocol numbers (frames, CRCs, TLVs, datagrams) are pinned by
  `tools/mirrors/mirror_hw_proto.py` and host C tests before either
  endpoint is written — the twin-polices-its-author law, now in C.

## 5. THE CONCEALMENT LAW (الگو لو نره)

The project's control frames must not be visible in the software's
serial environment unless ENF explicitly asks for them:

1. The STM32 control link owns its **own port instance** — separate
   from the user-facing Serial Console instrument (which keeps serving
   ENF's other devices untouched).
2. Control traffic (commands, and any protocol diagnostics) is
   **never rendered in the Serial Console** and **never written to
   logs or session files by default**.
3. The only place protocol bytes can be seen is a separate,
   **opt-in Protocol Monitor** window (a checkbox in the STM32 panel,
   default OFF) — for ENF's own debugging, session-scoped, off by
   default at every launch.
