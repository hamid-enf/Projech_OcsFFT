<!-- GENERATED FILE - DO NOT EDIT BY HAND.
     Produced by tools/build_project_graph.py (v1.0.0).
     Regenerate:  python3 tools/build_project_graph.py
     The battery check `check_r708_project_graph_fresh` fails if this
     file stops matching the tree. Edit the generator, not the output. -->

# Interfaces, ABI and File Formats

Everything that crosses a boundary. Change anything on this page and
you have changed a contract that something on the other side believes.

## 1. ENF-CTL command table

Declared in `firmware/enf/enf.h`. Opcode order, which is also the order they were added.

| Opcode | Command | Notes |
|---|---|---|
| 0x01 | `ENF_CMD_PING` | commands */ |
| 0x02 | `ENF_CMD_GET_INFO` |  |
| 0x03 | `ENF_CMD_GET_STATUS` |  |
| 0x04 | `ENF_CMD_GET_CONFIG` |  |
| 0x10 | `ENF_CMD_SET_ACQ_CONFIG` |  |
| 0x11 | `ENF_CMD_START` |  |
| 0x12 | `ENF_CMD_STOP` |  |
| 0x13 | `ENF_CMD_SET_TRIGGER` |  |
| 0x14 | `ENF_CMD_REPLAY_SETUP` | Optional RAW ENFS packet replay: setup [version=1] before START, then fetch [sid u8][dseq u32 LE] from the bounded packet-retention window. The origin |
| 0x15 | `ENF_CMD_SET_NET` |  |
| 0x16 | `ENF_CMD_SET_FFT_CONFIG` | R280: the on-board FFT channel (his FFTA library). Legal while STREAMING - the analyzer's live config changes must reach the board without Stop/Run (h |
| 0x17 | `ENF_CMD_SET_DAC` | ---- R282m: the AWG (his «هر دو دک» order) — SET_DAC 0x17 ------------ The HOST plans the integers (the C# Core DacClock: N points, PSC, ARR — the exa |
| 0x18 | `ENF_CMD_SET_DAC_DATA` | the DATA plane: the wire's TLV length is ONE byte (255 max), so the table rides a BINARY frame, not a TLV — [channel u8][pad u8 = 0] [count u16 LE][co |
| 0x19 | `ENF_CMD_SET_PWM` | ---- R148: the PWM outputs (his «اول بریم روی بخش خروجی ها») ---------- SET_PWM is DAC-shaped by law: the HOST solves the integers (the C# Core PwmClo |
| 0x1A | `ENF_CMD_SET_PWM_PATTERN` | ---- R151: SET_PWM_PATTERN (docs/PWM_PATTERN_DESIGN.md) ---------------- Variable-duty PWM: a per-period CCR table the timer's update-DMA plays foreve |
| 0x1B | `ENF_CMD_SET_PWM_PATTERN_DATA` |  |
| 0x1C | `ENF_CMD_SET_LOGIC` | R160: the LOGIC CAPTURE plane (the Logic Analyzer's real source). SET_LOGIC   (0x1C) config TLVs: rate/depth/trigger/pre -> echo LOGIC_ARM   (0x1D) st |
| 0x1D | `ENF_CMD_LOGIC_ARM` |  |
| 0x1E | `ENF_CMD_LOGIC_STOP` |  |
| 0x1F | `ENF_CMD_LOGIC_BLOCK` |  |
| 0x20 | `ENF_CMD_LOGIC_MAXPERF` | R174.12: [enable u8] hardware Max-Performance mode — stops competing ADC, DAC/AWG, boot TestTones (DMA1), and PWM/Pattern (DMA2 + SDRAM) engines so th |
| 0x21 | `ENF_CMD_LOGIC_STREAM_ARM` | R185: continuous circular-DMA Logic Analyzer Live streaming: LOGIC_STREAM_ARM  (0x21) start TIM4 + DMA2 in DMA_CIRCULAR mode -> echo LOGIC_STREAM_READ |
| 0x22 | `ENF_CMD_LOGIC_STREAM_READ` |  |
| 0x23 | `ENF_CMD_PWM_SYNC_START` | R189: synchronous multi-timer PWM pattern release ([mask u8] -> [started_mask u8]). Releases held timers (armed via ENF_TAG_PAT_HOLD = 1) back-to-back |
| 0x24 | `ENF_CMD_DECODE_CAPS` | -> [protoMask u16][slots u8][ver u8] |
| 0x25 | `ENF_CMD_DECODE_CONFIG` | <- N x 22-byte slot records |
| 0x26 | `ENF_CMD_DECODE_READ` | -> the R606 decode reply envelope |
| 0x27 | `ENF_CMD_ENCODER_CAPS` | -> [ver u8][maxPoints u16][maxChunkWords u16][features u16] |
| 0x28 | `ENF_CMD_GET_PROFILE` | R682 (B28 / B30): GET_PROFILE — the board's OWN cycle table. Both rows stalled on the same thing: the only timing numbers anyone could produce were ho |
| 0x29 | `ENF_CMD_DECODE_STATS` | -> [index u64][raw gap samples u32][pending frame drops u32] |
| 0x2A | `ENF_CMD_REPLAY_GET` |  |
| 0x2B | `ENF_CMD_SET_STREAM_TRANSPORT` | R817: SELECTABLE STREAM TRANSPORT (transport-neutral ENFS payloads). SET_STREAM_TRANSPORT [mode u8] returns the applied mode as TLV 0x07. Its response |

## 2. Profile slots

The board's own cycle table. **Decoded BY INDEX on the host** - the
index is the ABI, the name is a comment.

| Index | Name |
|---:|---|
| 0 | `ENF_PROF_ADC_DMA_ISR` |
| 0 | `ENF_PROF_CAP_ADC_OVR_TIME` |
| 0 | `ENF_PROF_CAP_DATA_TX_REFUSED_SITE` |
| 0 | `ENF_PROF_CAP_LOSS_CURSOR_SCHEMA` |
| 1 | `ENF_PROF_PACK` |
| 1 | `ENF_PROF_WIRE_VER` |
| 2 | `ENF_PROF_STREAM_SEND` |
| 3 | `ENF_PROF_FFT` |
| 4 | `ENF_PROF_DAC_REFILL` |
| 5 | `ENF_PROF_PWM_UPDATE` |
| 6 | `ENF_PROF_HDR_BYTES` |
| 6 | `ENF_PROF_LOGIC_ISR` |
| 7 | `ENF_PROF_CTL_DISPATCH` |
| 8 | `ENF_PROF_BRACKET_OVERHEAD` |
| 9 | `ENF_PROF_STREAM_COPY` |
| 10 | `ENF_PROF_LOGIC_PUMP` |
| 11 | `ENF_PROF_ADC_STAGE_COPY` |
| 12 | `ENF_PROF_ADC_CACHE_INVALIDATE` |
| 13 | `ENF_PROF_ADC_STATUS_POLL` |
| 14 | `ENF_PROF_ADC_RAW_BLOCK` |
| 15 | `ENF_PROF_ENF_POLL` |
| 16 | `ENF_PROF_ADC_STAGE_MDMA` |
| 17 | `ENF_PROF_ADC_STAGE_MDMA_CACHE` |
| 18 | `ENF_PROF_MDMA_PENDING_CH1` |
| 18 | `ENF_PROF_REC_BYTES` |
| 19 | `ENF_PROF_MDMA_PENDING_CH2` |
| 20 | `ENF_PROF_MDMA_PENDING_CH3` |
| 21 | `ENF_PROF_MDMA_MODE` |
| 22 | `ENF_PROF_MDMA_CFG_CH1` |
| 23 | `ENF_PROF_MDMA_CFG_CH2` |
| 24 | `ENF_PROF_MDMA_CFG_CH3` |
| 25 | `ENF_PROF_MDMA_START_FAIL` |
| 26 | `ENF_PROF_MDMA_ERROR` |
| 27 | `ENF_PROF_MDMA_GUARD_TC` |
| 28 | `ENF_PROF_MDMA_GUARD_MARGIN` |
| 29 | `ENF_PROF_MDMA_GUARD_REARM` |
| 30 | `ENF_PROF_ADC_LOSS_W_SPREAD` |
| 31 | `ENF_PROF_ADC_LOSS_NO_COMMON` |
| 32 | `ENF_PROF_DATA_TX_REFUSED` |
| 33 | `ENF_PROF_DIAGNOSTIC_CAPS` |
| 34 | `ENF_PROF_ADC_TC_COVERED` |
| 35 | `ENF_PROF_ADC_TC_EXTRA` |
| 36 | `ENF_PROF_ADC_TIME_EXTRA` |
| 37 | `ENF_PROF_REPLAY_UNAVAILABLE` |
| 38 | `ENF_PROF_REPLAY_SID` |
| 39 | `ENF_PROF_REPLAY_EMPTY` |
| 40 | `ENF_PROF_REPLAY_SLOT_MISMATCH` |
| 41 | `ENF_PROF_ADC_FREEZE_OFFSET_CH1` |
| 42 | `ENF_PROF_ADC_FREEZE_OFFSET_CH2` |
| 43 | `ENF_PROF_ADC_FREEZE_OFFSET_CH3` |
| 44 | `ENF_PROF_ADC_TC_AT_FREEZE_CH1` |
| 45 | `ENF_PROF_ADC_TC_AT_FREEZE_CH2` |
| 46 | `ENF_PROF_ADC_TC_AT_FREEZE_CH3` |
| 47 | `ENF_PROF_REPLAY_CAPACITY` |
| 48 | `ENF_PROF_ADC_TIME_EXTRA_CH1` |
| 49 | `ENF_PROF_ADC_TIME_EXTRA_CH2` |
| 50 | `ENF_PROF_ADC_TIME_EXTRA_CH3` |
| 51 | `ENF_PROF_DAC_UNDERRUN_CH1_MS` |
| 52 | `ENF_PROF_DAC_UNDERRUN_CH2_MS` |
| 53 | `ENF_PROF_ADC_OVR_CH1_MS` |
| 54 | `ENF_PROF_ADC_OVR_CH2_MS` |
| 55 | `ENF_PROF_ADC_OVR_CH3_MS` |
| 56 | `ENF_PROF_SITES` |

## 3. Limits and thresholds, extracted from source

These are the numbers that have drifted before. Each is read out of the
file named beside it every time this page is generated.

| Constant | Value | Unit | Site | Governs |
|---|---|---|---|---|
| `ENF_MTU_PAYLOAD` | **1472** | bytes | `firmware/enf/enf.h:48` | UDP payload ceiling - one datagram, never fragmented |
| `ENF_LOGIC_STREAM_MAX_PAIRS` | **340u** | pairs | `firmware/enf/enf.h:1078` | LA stream slice, firmware side |
| `ENF_LOGIC_BLOCK_MAX_PAIRS` | **240u** | pairs | `firmware/enf/enf.h:1076` | LA block reply |
| `ENF_LOGIC_STREAM_READ_MAX_PAIRS` | **236u** | pairs | `firmware/enf/enf.h:1096` | LA stream read reply |
| `ENF_LOGIC_BLOCK_SCAN_MAX` | **8192u** | samples | `firmware/enf/enf.h:1125` | bounded scan inside one block |
| `ENF_LOGIC_POLL_MAX_BLOCKS` | **64u** | blocks | `firmware/enf/enf.h:1124` | poll-mode drain budget |
| `LA_DIRECT_MAX_RATE` | **2000000u** | samples/second | `firmware/enf/enf_stm32_port.c:5848` | MODE SWITCH: at or below -> direct path; strictly above -> FIFO path + hold-back |
| `LogicLaws.MinRateHz` | **1000** | Hz | `OcsFFT_Solution/src/OcsFFT.Core/Signals/LogicLaws.cs:20` | slowest legal LA rate |
| `LogicLaws.StandardMinRateHz` | **10000** | Hz | `OcsFFT_Solution/src/OcsFFT.Core/Signals/LogicLaws.cs:21` | slowest rate in standard mode |
| `LogicLaws.MaxRateHz` | **40000000** | Hz | `OcsFFT_Solution/src/OcsFFT.Core/Signals/LogicLaws.cs:22` | fastest LA rate in standard mode |
| `LogicLaws.MaxPerfRateHz` | **48000000** | Hz | `OcsFFT_Solution/src/OcsFFT.Core/Signals/LogicLaws.cs:23` | fastest LA rate in Max-Performance mode |
| `LogicLaws.TimerClockHz` | **240000000** | Hz | `OcsFFT_Solution/src/OcsFFT.Core/Signals/LogicLaws.cs:25` | the timer clock every LA divisor is solved against |
| `LogicLaws.MaxDepth` | **262144** | samples | `OcsFFT_Solution/src/OcsFFT.Core/Signals/LogicLaws.cs:28` | above this the acquisition switches to streaming |
| `LogicLaws.GroupLanes` | **13** | lanes | `OcsFFT_Solution/src/OcsFFT.Core/Signals/LogicLaws.cs:118` | lanes in one capture group |
| `LogicLaws.StreamSliceMaxSamples` | **8192** | samples | `OcsFFT_Solution/src/OcsFFT.Core/Signals/LogicLaws.cs:813` | host-side stream slice |
| `AutoResumeMaxSamples` | **2000000** | samples | `OcsFFT_Solution/src/OcsFFT.App/Views/LogicAnalyzerWindow.xaml.cs:11357` | a COUNT of samples - NOT the firmware's 2 MS/s rate switch |
| `LiveChartMaxTailSamples` | **1L << 20** | samples | `OcsFFT_Solution/src/OcsFFT.App/Views/LogicAnalyzerWindow.xaml.cs:536` | live chart tail window |
| `LaSessionFile.MaxLaWords` | **50 * 1000 * 1000** | words | `OcsFFT_Solution/src/OcsFFT.Core/Capture/LaSessionFile.cs:73` | refusal ceiling for a session payload |
| `LaSessionFile.MaxHeaderBytes` | **8L * 1024 * 1024** | bytes | `OcsFFT_Solution/src/OcsFFT.Core/Capture/LaSessionFile.cs:74` | refusal ceiling for a session header |
| `LaSessionFile.PayloadChunkBytes` | **64 * 1024** | bytes | `OcsFFT_Solution/src/OcsFFT.Core/Capture/LaSessionFile.cs:574` | streaming chunk size |

> Two constants in this table are both 2,000,000 and they are **different
> quantities**: one is samples per second in the firmware, one is a count
> of samples in the host UI. Conflating them has already cost time.

## 4. Cross-checks between the two sides

Facts that exist on BOTH sides of a boundary and must agree. This
is the only place in the repository that compares a host constant
with a hardware one.

| Check | Verdict | Detail |
|---|---|---|
| host TimerClockHz == Cube timer clock | ok | host 240,000,000 Hz vs Cube 240,000,000 Hz (agree) |
| preset LA rates divide the timer clock exactly | ok | 1/2/5/10/20 MS-s: all exact |
| LA_DIRECT_MAX_RATE vs AutoResumeMaxSamples | **HAZARD** | both are 2,000,000 but one is samples PER SECOND (firmware mode switch) and one is a COUNT of samples (host UI). One second of capture at any rate above the first crosses both at once. |
| LogicLaws.MaxRateHz vs LA_DIRECT_MAX_RATE | **INFO** | host offers up to 40,000,000 S/s; firmware leaves the direct path strictly above 2,000,000 S/s |
| LogicLaws.MaxPerfRateHz vs LA_DIRECT_MAX_RATE | **INFO** | host offers up to 48,000,000 S/s; firmware leaves the direct path strictly above 2,000,000 S/s |
| STREAM_READ_MAX_PAIRS <= BLOCK_MAX_PAIRS | ok | 236 <= 240 |
| one LA stream slice fits one datagram | ok | 1399 B of frame+payload vs 1472 B payload ceiling |
| MaxDepth / StreamSliceMaxSamples | ok | 262,144 samples = 32 slices of 8,192 |

`HAZARD` and `INFO` are not failures - they are shapes a reader
must know about. `MISMATCH`, `VIOLATION` and `OVERFLOW` are.

## 5. On-disk formats

### ENF logic-analyzer session (`.enfla`)

Writer: `OcsFFT_Solution/src/OcsFFT.Core/Capture/LaSessionFile.cs`

| Symbol | Value |
|---|---|
| `Magic` | `"ENFLAS01"` |
| `SchemaVersion` | `1` |
| `SegmentedSchemaVersion` | `2` |

### ENF unified capture (`.enfcap`)

Writer: `OcsFFT_Solution/src/OcsFFT.Core/Capture/CaptureFile.Unified.cs`

| Symbol | Value |
|---|---|
| `UnifiedSchemaVersion` | `2` |
| `MaxUnifiedPayloadBytes` | `1024L * 1024 * 1024` |

### ENF capture (legacy) (`.enfcap`)

Writer: `OcsFFT_Solution/src/OcsFFT.Core/Capture/CaptureFile.cs`

| Symbol | Value |
|---|---|
| `Magic` | `"ENFCAP1"` |
| `SchemaVersion` | `1` |

### Independent readers

A second implementation is the only thing that keeps a format honest:

- `sdk/python/README.md`
- `sdk/python/enf/__init__.py`
- `sdk/python/enf/__main__.py`
- `sdk/python/enf/reader.py`
- `sdk/python/test_reader.py`
