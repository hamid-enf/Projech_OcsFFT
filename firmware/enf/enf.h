/*
 * enf.h — the ENF acquisition library for STM32H743 (P0: the wire protocols).
 *
 * The public face of firmware/enf/. ENF passes HANDLES only (ENF_Port); the
 * library never touches HAL/lwIP itself — every board call lives in
 * enf_stm32_port.c, so the same sources build on the PC host tests and will
 * port to the G/F series (and an FPGA) unchanged.
 *
 * Wire contract: docs/HW_PROTOCOLS.md v1.3, pinned byte-exact by
 * tools/mirrors/mirror_hw_proto.py (the golden twin) and host tests.
 * All multi-byte fields little-endian. CRC-16/MODBUS.
 *
 * P0 scope: the full ENF-CTL command plane + the full ENF-STREAM encoder,
 * driven by a deterministic pattern source (sample_fn — the ADC engine
 * replaces it in P1). Plane law: serial receives commands only; the
 * selected UDP/TCP stream path sends ENFS application data board→host.
 */

#ifndef ENF_H
#define ENF_H

#include <stdint.h>
#include <stddef.h>

#ifdef __cplusplus
extern "C" {
#endif

/* ---- ENF_WEAK (R281): the port may STRONG-override a selected library
 * law with a silicon implementation (the H7 CRC peripheral overrides
 * ENF_Crc16 when the Cube build defines ENF_CRC_HW). The override must
 * stay BIT-EXACT with the reference law — the port self-checks at boot
 * and falls back to software on any mismatch (never trust an untested
 * peripheral config with the wire). */
#if defined(__GNUC__) || defined(__clang__)
#define ENF_WEAK __attribute__((weak))
#else
#define ENF_WEAK
#endif

/* ---- wire constants (mirrored in the twin; do not diverge) ------------- */

#define ENF_PROTO_VER        0x01

#define ENF_MAX_PAYLOAD      1024
#define ENF_MAX_FRAME        (8 + ENF_MAX_PAYLOAD + 2)   /* 1034 */

#define ENF_MTU_PAYLOAD      1472                        /* UDP, no frag */
#define ENF_DATA_HEADER_BYTES 28u                       /* 12-byte base + timestamp + sample index */

/* commands */
#define ENF_CMD_PING         0x01
#define ENF_CMD_GET_INFO     0x02
#define ENF_CMD_GET_STATUS   0x03
#define ENF_CMD_GET_CONFIG   0x04
#define ENF_CMD_SET_ACQ_CONFIG 0x10
#define ENF_CMD_START        0x11
#define ENF_CMD_STOP         0x12
#define ENF_CMD_SET_TRIGGER  0x13
/* Optional RAW ENFS packet replay: setup [version=1] before START, then
 * fetch [sid u8][dseq u32 LE] from the bounded packet-retention window.
 * The original packet is resent on the selected stream path; a cache miss
 * is reported, never replaced with synthetic ADC codes. */
#define ENF_CMD_REPLAY_SETUP 0x14
#define ENF_CMD_SET_NET      0x15
/* R817: SELECTABLE STREAM TRANSPORT (transport-neutral ENFS payloads).
 * SET_STREAM_TRANSPORT [mode u8] returns the applied mode as TLV 0x07.
 * Its response travels on the CURRENT stream path; the port changes only
 * after that old-path response has been accepted by stream_send. */
#define ENF_CMD_SET_STREAM_TRANSPORT 0x2B
#define ENF_STREAM_TRANSPORT_UDP 0u
#define ENF_STREAM_TRANSPORT_TCP 1u
#define ENF_TAG_STREAM_TRANSPORT 0x07u
#define ENF_TCP_STREAM_PORT      50001u
#define ENF_CMD_REPLAY_GET   0x2A
#define ENF_REPLAY_VERSION   1u
/* R284: 8192 -> 4096. This ring is UDP's ONLY recovery path — a datagram lost
 * in flight is gone, and the only thing that can answer the host's "resend
 * dseq N" is this cache.
 *
 * R285 CORRECTED THE MEASUREMENT BEHIND THIS NUMBER. The note here used to
 * justify 4096 as "58x the largest host backlog ever measured, 70 datagrams".
 * The R282.700 UDP bench measured the actual backlog, and it is not 70:
 *
 *   trace 5, 3.00 MS/s, 129 s: replayPendingHigh = 4,006 datagrams (98% of
 *            this cache — one good burst from the first failure)
 *   trace 6, 3.00 MS/s,  83 s: replayPendingHigh = 6,182 datagrams, i.e.
 *            1.51x this cache. 6,182 > 4,096, so most of that backlog was
 *            ALREADY UNANSWERABLE when the host asked, and the run paid for
 *            it in missing samples (planarMissing = 123,420).
 *
 * So the honest statement is: 4096 slots is the MOST THIS BANK CAN HOLD, not
 * a cushion with room to spare. The bank is full — the staging ring is 24 MiB
 * of the 32, and the template's 1 MiB shortfall (docs/HW_TEMPLATE_REVIEW.md
 * section 6) leaves ~1.19 MiB — so 4096 cannot be raised without taking depth
 * from the ADC stage, and cutting it (the 2048 that was considered) is now
 * provably wrong rather than merely undesirable: it would put the measured
 * backlog 3x outside the cache instead of 1.5x.
 *
 * The old 70-datagram figure is deleted, not softened: it described the
 * OLDER 8192-slot cache, not this one, and it is the reason nobody looked at
 * the replay path while the bench was losing samples in it. */
#define ENF_REPLAY_SLOTS     4096u
#define ENF_REPLAY_SLOT_BYTES (ENF_MTU_PAYLOAD + 8u)
#define ENF_REPLAY_TAG_BYTES (ENF_REPLAY_SLOTS * 8u)
#define ENF_REPLAY_BYTES (ENF_REPLAY_SLOTS * ENF_REPLAY_SLOT_BYTES + ENF_REPLAY_TAG_BYTES)
/* R280: the on-board FFT channel (his FFTA library). Legal while
 * STREAMING - the analyzer's live config changes must reach the board
 * without Stop/Run (his order: the same config, both sides). */
#define ENF_CMD_SET_FFT_CONFIG 0x16

/* R160: the LOGIC CAPTURE plane (the Logic Analyzer's real source).
 *   SET_LOGIC   (0x1C) config TLVs: rate/depth/trigger/pre -> echo
 *   LOGIC_ARM   (0x1D) start the port's timer+DMA engine
 *   LOGIC_STOP  (0x1E) stop it
 *   LOGIC_BLOCK (0x1F) one block: [from u32][pairs u16] ->
 *                      [seq][flags][first][samples][rate][pairs] + pairs
 * The block is RUN-LENGTH (index, word per change) — a deep quiet record
 * costs a few dozen bytes. All fields little-endian (the frame carries
 * the CRC; the block does not repeat it). */
#define ENF_CMD_SET_LOGIC    0x1C
#define ENF_CMD_LOGIC_ARM    0x1D
#define ENF_CMD_LOGIC_STOP   0x1E
#define ENF_CMD_LOGIC_BLOCK  0x1F
/* R174.12: [enable u8] hardware Max-Performance mode — stops competing ADC,
 * DAC/AWG, boot TestTones (DMA1), and PWM/Pattern (DMA2 + SDRAM) engines so
 * the Logic Analyzer owns DMA2 + SDRAM for a 48 MS/s request (board throughput unverified). */
#define ENF_CMD_LOGIC_MAXPERF 0x20
/* R185: continuous circular-DMA Logic Analyzer Live streaming:
 *   LOGIC_STREAM_ARM  (0x21) start TIM4 + DMA2 in DMA_CIRCULAR mode -> echo
 *   LOGIC_STREAM_READ (0x22) [max RLE pairs u16] -> [dropped u32]
 *       (+ LogicBlock when samples > 0; current firmware chooses masked
 *        RLE or packed per block, older firmware may send RLE only)
 * Never stops TIM4 between frames; eliminates the 65,504-sample single-shot gap. */
#define ENF_CMD_LOGIC_STREAM_ARM  0x21
#define ENF_CMD_LOGIC_STREAM_READ 0x22
/* R189: synchronous multi-timer PWM pattern release ([mask u8] -> [started_mask u8]).
 * Releases held timers (armed via ENF_TAG_PAT_HOLD = 1) back-to-back at CNT = 0
 * so 2-wire (I2C/SMBus) and 3-wire (SPI/I2S) protocol encoders start with <10 ns skew. */
#define ENF_CMD_PWM_SYNC_START    0x23
/* R628 - on-board decode. The engine, the frame codec and the reply
 * envelope all shipped in R604..R606; these three opcodes are the wire
 * that was missing, and without them the board answers ST_BAD_CMD and
 * every decoder runs on the PC however capable the flash is. */
#define ENF_CMD_DECODE_CAPS   0x24   /* -> [protoMask u16][slots u8][ver u8] */
#define ENF_CMD_DECODE_CONFIG 0x25   /* <- N x 22-byte slot records */
#define ENF_CMD_DECODE_READ   0x26   /* -> the R606 decode reply envelope */
#define ENF_CMD_DECODE_STATS  0x29   /* -> [index u64][raw gap samples u32][pending frame drops u32] */

/* The decode wire version this flash speaks. The host reads it from
 * CAPS and may refuse a mismatch; bump it only when a record layout or
 * the reply envelope changes, never for a new protocol (that is what
 * the caps mask is for). */
#define ENF_DEC_WIRE_VERSION  2u

/* ---- R681: ENCODER_CAPS (0x27) ----------------------------------------
 * The pattern-upload wire (0x1A plan, 0x1B table) shipped in R151 with
 * NO version and NO capability exchange, so the host had to ASSUME the
 * table limit, the chunk limit and the feature set. That is the same
 * flaw 0x24 fixed for the decode wire, and it fails the same way: not
 * with an error, but with a confident WRONG upload. A disagreeing board
 * could only object by failing an echo -- half way through a transfer
 * that has already reconfigured the output.
 *
 * 0x27 takes no body and answers EXACTLY ENF_ENC_CAPS_REPLY bytes:
 *   [ver u8][maxPoints u16 LE][maxChunkWords u16 LE][features u16 LE]
 * A pre-R681 flash answers ST_BAD_CMD, which is a LEGAL answer -- the
 * host then uses its pre-R681 constants and records that it never
 * negotiated. The reply must describe what this flash ACTUALLY does:
 * advertising a bit the code does not implement is precisely the lie
 * this command exists to end. */
#define ENF_CMD_ENCODER_CAPS  0x27   /* -> [ver u8][maxPoints u16][maxChunkWords u16][features u16] */

/* R682 (B28 / B30): GET_PROFILE — the board's OWN cycle table.
 *
 * Both rows stalled on the same thing: the only timing numbers anyone
 * could produce were host estimates, and a PC cannot estimate an H7's
 * interrupt latency, cache behaviour or bus contention. So the board
 * measures itself with the DWT cycle counter it already runs for
 * now_us, and ships the table.
 *
 *   request:  [] (empty) or [u8 reset]  -- reset != 0 clears AFTER replying,
 *                                          so a soak can read-and-restart in
 *                                          one round trip without losing the
 *                                          window it just read
 *   response: [ver u8][sites u8][cyc_per_us u32] then `sites` records of
 *             [site u8][flags u8][count u32][min u32][max u32][mean u32]
 *
 * cyc_per_us is shipped so the host converts cycles to time with the
 * SAME divisor the firmware computed from the RCC registers. A host
 * that applies its own idea of the core clock reproduces exactly the
 * 2.00x error the port's own comment records.
 *
 * Sites with count == 0 are omitted: a site that never ran is not a row.
 */
#define ENF_CMD_GET_PROFILE   0x28
#define ENF_PROF_WIRE_VER     1u

/* The named sites. Decoded BY INDEX on the host, so this list is
 * append-only forever. */
#define ENF_PROF_ADC_DMA_ISR   0u   /* B30: the ADC/DMA half+complete ISR */
#define ENF_PROF_PACK          1u   /* B30: sample packing (enf_pack.c)   */
#define ENF_PROF_STREAM_SEND   2u   /* B30: the selected stream hand-off */
#define ENF_PROF_FFT           3u   /* B30: one FFT frame                 */
#define ENF_PROF_DAC_REFILL    4u   /* B30: DAC buffer refill             */
#define ENF_PROF_PWM_UPDATE    5u   /* B30: PWM/pattern update            */
/* R705c (LA acquisition audit M-4c): THIS SLOT IS A MISNOMER, AND THE
 * NAME CANNOT CHANGE.
 *
 * It is decoded BY INDEX on the host and pinned as an ABI by
 * mirror_r682_profile_wire.py, so renaming it would break a wire to fix
 * a word. The word is wrong all the same: there is NO LA capture ISR in
 * this tree. An exhaustive grep over firmware/ finds zero hits for
 * HAL_DMA_RegisterCallback, XferCpltCallback, DMA2_Stream4_IRQHandler
 * and MultiBufferStart_IT -- the logic DMA runs free in circular mode
 * and nothing interrupts on it.
 *
 * What this slot actually brackets is port_logic_stream_read(), the RLE
 * drain, running in THREAD context from the main while(1) via the
 * control plane. So it cannot show LA interrupt latency, because there
 * is none to show, and a reader who budgets "the ISR" against it is
 * measuring the wrong thing: the drain's cost is bounded by how often
 * the main loop gets to it, not by an interrupt's deadline.
 *
 * Read it as ENF_PROF_LOGIC_DRAIN. The alias below says so in code. */
#define ENF_PROF_LOGIC_ISR     6u   /* B02: the LA drain, THREAD context  */
/* R705c: the honest name for slot 6. Same index -- this is a second
 * spelling, not a second site -- so new code can say what it means
 * without touching the host's by-index decode. */
#define ENF_PROF_LOGIC_DRAIN   ENF_PROF_LOGIC_ISR
#define ENF_PROF_CTL_DISPATCH  7u   /* B30: one control frame, end to end */
/* The bracket measuring ITSELF. Every number above includes the cost of
 * the two CYCCNT reads and the ENF_ProfAdd around it; this site is an
 * EMPTY bracket, sampled at init, so the host can see that constant and
 * subtract it. A profiler that hides its own overhead is a profiler that
 * reports the overhead as the work. */
#define ENF_PROF_BRACKET_OVERHEAD 8u
/* A-FW-06 asks whether zero-copy TX is worth the ownership redesign.
 * That question needs ONE number nobody has: what fraction of the send
 * is the payload copy? STREAM_SEND brackets the whole hand-off
 * (pbuf_alloc + memcpy + lwIP); this site brackets ONLY the memcpy. The
 * difference is the ceiling on what zero-copy could ever recover, and a
 * board that reports it turns the row from an opinion into arithmetic. */
#define ENF_PROF_STREAM_COPY   9u
/* R710 (v2-1 M-2, queue item 1 of the v2 adjudication): the RLE pump's
 * own drain -- la_rle_pump_from_dbm, which is the leg a Live logic
 * session actually runs. Until now it was the one hot path in the LA
 * plane with no bracket at all, and that absence is why v2-1's C-1
 * ("the pump copies a span it validated once and may be lapped
 * mid-copy") could be argued but not decided: nobody could say what one
 * pass costs on the silicon.
 *
 * WHY A NEW SITE AND NOT SLOT 6. The audit proposed reusing
 * ENF_PROF_LOGIC_DRAIN -- "same slot, same index, no rename". Two
 * reasons not to. First, slot 6 brackets port_logic_stream_read, the
 * raw-word poll leg: a 236-pair poll copy and a 512-sample
 * compress-and-queue pass are not the same unit of work, and one
 * accumulator holding both reports a mean that describes neither.
 * Second, this repository's own R705c gate requires slot 6 to be ENDed
 * in exactly ONE place and requires that place to be
 * port_logic_stream_read -- so the proposed edit turns a shipped mirror
 * red, which is the gate doing its job. The site list is append-only
 * forever; appending is precisely the sanctioned operation here.
 *
 * THE UNIT LAW. One observation is exactly LA_PUMP_CHUNK_WORDS (512)
 * raw samples -- the copy out of the ring plus the RLE push, i.e. the
 * whole per-sample cost of the pump. Partial tail chunks are NOT
 * sampled: a 7-sample chunk is a different unit, and averaging it with
 * full ones yields a cost per pass that belongs to no pass. So the
 * denominator is the unit itself,
 *
 *     cycles per raw sample = mean / 512
 *
 * with no companion counter to drift out of step, and count * 512 is
 * how many samples the number was measured over. That quotient times
 * the sample rate, against the core clock, is what decides whether the
 * pump can keep up at all -- the question C-1 and 5.3 both turn on and
 * that no host-side estimate can answer. */
#define ENF_PROF_LOGIC_PUMP          10u
#define ENF_PROF_ADC_STAGE_COPY      11u /* D2 DMA ring -> SDRAM stage */
#define ENF_PROF_ADC_CACHE_INVALIDATE 12u /* D-cache invalidate before ADC reads */
#define ENF_PROF_ADC_STATUS_POLL     13u /* NDTR/cursor/lap/status accounting */
#define ENF_PROF_ADC_RAW_BLOCK       14u /* ADC stage/ring -> RAW wire payload */
#define ENF_PROF_ENF_POLL            15u   /* complete ENF_Poll invocation, including command/session/aux work */
#define ENF_PROF_ADC_STAGE_MDMA      16u   /* D2 -> SDRAM MDMA copy wall time */
#define ENF_PROF_ADC_STAGE_MDMA_CACHE 17u  /* cache maintenance around MDMA stage writes */
/* Once per job still awaiting its callback at 1 ms, by ADC channel.
 * Observation only: no abort, fallback, or completeness claim. */
#define ENF_PROF_MDMA_PENDING_CH1    18u
#define ENF_PROF_MDMA_PENDING_CH2    19u
#define ENF_PROF_MDMA_PENDING_CH3    20u
/* These append-only rows encode diagnostic states/events, not cycle timings. */
#define ENF_PROF_MDMA_MODE           21u /* value: 0 compiled out, 1 ready, 2 unavailable, 3 no SDRAM stage */
#define ENF_PROF_MDMA_CFG_CH1        22u /* validation failure bitmask */
#define ENF_PROF_MDMA_CFG_CH2        23u
#define ENF_PROF_MDMA_CFG_CH3        24u
#define ENF_PROF_MDMA_START_FAIL     25u /* event counts */
#define ENF_PROF_MDMA_ERROR          26u
#define ENF_PROF_MDMA_GUARD_TC       27u
#define ENF_PROF_MDMA_GUARD_MARGIN   28u
#define ENF_PROF_MDMA_GUARD_REARM    29u /* successful rebind at a later START */
/* Observations only on loss/refusal, not durations. Values are saturated
 * grid samples; counts are poll/refusal observations, not lost packets. */
#define ENF_PROF_ADC_LOSS_W_SPREAD   30u /* fastest minus slowest published cursor */
#define ENF_PROF_ADC_LOSS_NO_COMMON  31u /* max(0, oldest_max - slowest cursor) */
#define ENF_PROF_DATA_TX_REFUSED     32u /* stream datagram send failures */
#define ENF_PROF_DIAGNOSTIC_CAPS     33u /* START-time schema bitmask, not cycles */
#define ENF_PROF_CAP_LOSS_CURSOR_SCHEMA    0x01u
#define ENF_PROF_CAP_DATA_TX_REFUSED_SITE  0x02u
#define ENF_PROF_CAP_ADC_OVR_TIME          0x04u
/* Cursor-source observations, counted only when relevant; no samples. */
#define ENF_PROF_ADC_TC_COVERED      34u /* new callback already covered by published/NDTR cursor */
#define ENF_PROF_ADC_TC_EXTRA        35u /* TC bound exceeds elapsed-time extra laps */
#define ENF_PROF_ADC_TIME_EXTRA      36u /* elapsed-time bound exceeds TC extra laps */
#define ENF_PROF_REPLAY_UNAVAILABLE  37u /* disabled replay or missing port send */
#define ENF_PROF_REPLAY_SID          38u /* request SID is zero or not the current SID */
#define ENF_PROF_REPLAY_EMPTY        39u /* indexed cache slot has no published packet */
#define ENF_PROF_REPLAY_SLOT_MISMATCH 40u /* occupied slot has another SID or dseq */
/* STOP-only observations, relative to the lowest enabled channel. They
 * include any cursor inference and an ADC conversion still in flight. */
#define ENF_PROF_ADC_FREEZE_OFFSET_CH1 41u
#define ENF_PROF_ADC_FREEZE_OFFSET_CH2 42u
#define ENF_PROF_ADC_FREEZE_OFFSET_CH3 43u
#define ENF_PROF_ADC_TC_AT_FREEZE_CH1 44u
#define ENF_PROF_ADC_TC_AT_FREEZE_CH2 45u
#define ENF_PROF_ADC_TC_AT_FREEZE_CH3 46u
#define ENF_PROF_REPLAY_CAPACITY     47u /* enabled START cache slot count */
/* Elapsed milliseconds from the shared ADC timer start, diagnostic only. */
#define ENF_PROF_ADC_TIME_EXTRA_CH1  48u
#define ENF_PROF_ADC_TIME_EXTRA_CH2  49u
#define ENF_PROF_ADC_TIME_EXTRA_CH3  50u
#define ENF_PROF_DAC_UNDERRUN_CH1_MS 51u
#define ENF_PROF_DAC_UNDERRUN_CH2_MS 52u
/* Poll-observed ADC sticky overrun times; several hardware events can
 * coalesce, and HAL/IRQ behavior may clear the flag before observation. */
#define ENF_PROF_ADC_OVR_CH1_MS      53u
#define ENF_PROF_ADC_OVR_CH2_MS      54u
#define ENF_PROF_ADC_OVR_CH3_MS      55u

/* No new site for R284's evicted replay slot: 56 rows is what the 1024-byte
 * response carries (56 x 18 + header), so a 57th site would not fit and would
 * change the wire. An evicted slot is by definition "occupied, holding a
 * different dseq" — ENF_PROF_REPLAY_SLOT_MISMATCH (40) says exactly that, and
 * it is counted there in enf_stream.c. */
#define ENF_PROF_SITES               56u

#define ENF_PROF_REC_BYTES    18u   /* one encoded row */
#define ENF_PROF_HDR_BYTES     6u   /* [ver][sites][cyc_per_us u32] */

typedef struct {
    uint32_t count;
    uint32_t min;
    uint32_t max;
    uint64_t total;
} ENF_ProfSite;

typedef struct {
    ENF_ProfSite site[ENF_PROF_SITES];
    uint8_t      saturated;   /* sticky: some accumulator stopped being exact */
} ENF_Prof;

/* Bump with the LAYOUT of the 0x1A/0x1B payloads, never for a new
 * capability -- that is what the feature mask is for. Mirrors
 * EnfProtocol.EncoderWireVersion. */
#define ENF_ENC_WIRE_VERSION  1u

/* Fixed width, checked exactly on both sides, so a host and a board
 * that disagree are refused by LENGTH instead of half-parsed. */
#define ENF_ENC_CAPS_REPLY    7u

/* Words per 0x1B chunk. DERIVED, not chosen: the frame is a 4-byte
 * header plus 4 bytes per word and the payload buffer is the limit, so
 * this number cannot drift away from what the parser will accept. */
#define ENF_ENC_MAX_CHUNK_WORDS ((ENF_MAX_PAYLOAD - 4u) / 4u)   /* 255 */

/* Feature bits of the 0x27 reply. Mirrors EnfProtocol.EncoderFeature*. */
#define ENF_ENC_FEAT_CONTINUATION 0x0001u  /* honours the 0x1B flags byte */
#define ENF_ENC_FEAT_HELD_START   0x0002u  /* R189 hold_start + 0x23 release */
#define ENF_ENC_FEAT_FINITE_REPEAT 0x0004u /* R189 DMA_NORMAL burst count */
#define ENF_ENC_FEAT_SHARED_TIM1  0x0008u /* held TIM1 CH1/CH2N/CH3N share counter via DMAMUX */

/* R681: byte 1 of a 0x1B payload was a hard-zero "reserved" pad that
 * the parser REJECTED when non-zero, so the host may only send these
 * once the board has advertised ENF_ENC_FEAT_CONTINUATION. LEGACY is
 * still 0x00 and still means exactly what it meant -- a chunk whose
 * position is implied by the running count -- so a pre-R681 host is
 * byte-for-byte unchanged. FINAL is what makes a TRUNCATED upload
 * detectable: the board can now compare the host's "that was the last
 * one" against its own received/points and refuse the disagreement,
 * instead of waiting forever for words that are never coming. */
#define ENF_PAT_CHUNK_LEGACY  0x00u
#define ENF_PAT_CHUNK_MORE    0x01u
#define ENF_PAT_CHUNK_FINAL   0x02u

/* One slot record on the 0x25 wire, in bytes. The host builds exactly
 * this in EnfDevice.Decode.cs; the two numbers must agree or the board
 * silently misreads lane assignments.
 *
 * R630 WIDENED THIS FROM 12 TO 22, AND THE 12 WAS A REAL BUG.
 * ENF_DecodeConfig carries six fields the 12-byte record never had a
 * place for -- base_lane, lanes, ws_lane, tms_lane, tdo_lane and
 * reset_q16 -- and R628's handler tried to recover them by OVERLOADING
 * the SPI lane bytes (base_lane from clk, lanes from bits, ws/tdo from
 * cs, tms from miso). The host never agreed to that: HwDecodeConfig has
 * its own BaseLane/Lanes/WsLane/TmsLane/TdoLane/ResetQ16 fields and sets
 * them independently, and its own Refusal() REQUIRES the strobe to sit
 * outside the data field. So base_lane = clk_lane made
 * ENF_DecodeConfigure's own "the strobe would latch itself" test true
 * for EVERY parallel configuration, I2S got ws_lane = 0xFF whenever the
 * host left CS unused, JTAG got no TMS or TDO at all, and 1-Wire got a
 * zero reset threshold that cannot tell a reset from a write-0. Four of
 * the ten engines were unusable from the host and the R628 battery did
 * not see it, because every test it wrote was SPI -- the one protocol
 * the short record happens to describe completely.
 *
 * The layout, which EnfDevice.Decode.cs builds byte for byte:
 *
 *   0  slot            11  cell_q16 >> 24
 *   1  proto           12  base_lane   PARALLEL: lowest data lane
 *   2  clk_lane        13  lanes       PARALLEL: how many data lanes
 *   3  data_lane       14  ws_lane     I2S word select
 *   4  miso_lane       15  tms_lane    JTAG
 *   5  cs_lane         16  tdo_lane    JTAG
 *   6  bits            17  reserved, must be 0
 *   7  opts            18  reset_q16 & 0xFF   1-WIRE threshold, 16.16
 *   8  cell_q16 & 0xFF 19  reset_q16 >> 8
 *   9  cell_q16 >> 8   20  reset_q16 >> 16
 *  10  cell_q16 >> 16  21  reset_q16 >> 24
 *
 * 22 is deliberately NOT a multiple of 12. A body of 1..ENF_DEC_SLOTS
 * v1 records is 12, 24, 36 or 48 bytes and none of those divides by 22,
 * so an old host talking to this flash is refused with ST_BAD_LEN
 * instead of being half-parsed into confident, wrong lane assignments;
 * 22, 44, 66 and 88 likewise never divide by 12. The wire version is
 * bumped to 2 as well, so the mismatch is named before it is felt. */
#define ENF_DEC_CFG_RECORD    22u

/* Frames one 0x26 read may carry. A FULL frame is 16 bytes and the
 * reply buffer is 1024, so 48 full frames plus the envelope and the
 * bitmap fit with room to spare; anything the engine makes beyond this
 * is COUNTED into the envelope's dropped field, never dropped quietly.
 * ENF_DecodeBuildReply places only what truly fits, so this number can
 * never overrun the buffer -- it only bounds the staging array. */
#define ENF_DEC_READ_FRAMES   48u

/* status codes */
#define ENF_ST_OK            0x00
#define ENF_ST_BAD_CMD       0x01
#define ENF_ST_BAD_LEN       0x02
#define ENF_ST_PARAM         0x03
#define ENF_ST_ORDER         0x04
#define ENF_ST_BUSY          0x05
#define ENF_ST_OVERRUN       0x06
/* R170: the LOGIC port's own start codes — the portable layer maps them to
 * statuses, so "bad parameter" stops standing in for a hardware resource.
 * (his bench: every ARM answered 0x03 and the host blamed the flash) */
/* R171.2 (his bench: 0x06 on every ARM and no way to see WHICH call failed):
 * the port answers with the exact STEP, not a class. The ctl layer folds them
 * into statuses for the older host, and carries the raw code in the refusal's
 * body so the window can print the sentence that names the call. */
#define ENF_LOGIC_ERR_CONFIG       (-1)   /* rate/depth/groups/period */
#define ENF_LOGIC_ERR_TIMER_OWNED  (-2)   /* the pace timer is a PWM output */
#define ENF_LOGIC_ERR_DMA_INIT     (-3)   /* Port H stream: HAL_DMA_Init */
#define ENF_LOGIC_ERR_DMA_START    (-4)   /* Port H stream: HAL_DMA_Start */
#define ENF_LOGIC_ERR_DMA_D_INIT   (-5)   /* Port D stream: HAL_DMA_Init */
#define ENF_LOGIC_ERR_DMA_D_START  (-6)   /* Port D stream: HAL_DMA_Start */
#define ENF_LOGIC_ERR_TIMER_INIT   (-7)   /* HAL_TIM_Base_Init */
#define ENF_LOGIC_ERR_TIMER_START  (-8)   /* HAL_TIM_Base_Start */
#define ENF_LOGIC_ERR_STREAM_BUSY  (-9)   /* every DMA2 stream a pattern owns */

#define ENF_ST_UNSUPPORTED   0x07   /* R160: this build has no such engine —
                                     * the honest "not on this board", never a
                                     * pretend success */

/* chunk ids */
#define ENF_CH_EVENT         0xFC
#define ENF_CH_CTL_RESPONSE  0xFD
#define ENF_CH_STATS         0xFE
#define ENF_CH_END_OF_SESSION 0xFF

/* events */
#define ENF_EV_OVERFLOW      0x01
#define ENF_EV_TRIGGER       0x02
#define ENF_EV_RECORD_COMPLETE 0x03
#define ENF_EV_THERMAL       0x04
/* R280: the FFT results event - payload = ENF_FftResultsPacket (47 B,
 * little-endian, the layout enf_fft.c owns). Rides the session dseq
 * like STATS (a session product, not a control answer). */
#define ENF_EV_FFT_RESULTS   0x05
/* R186: autonomous Double-Buffer DMA -> SDRAM RLE Logic Analyzer stream push
 * event on ENF_CH_EVENT (0xFC) with sid=0 (ctl_dseq):
 *   [0x06][push_seq u16 LE][dropped_samples u32 LE][ENF_LogicBlock ...]
 * Eliminates UART command-poll round-trip latency. UDP remains the default;
 * TCP carries the same ENFS packet with record framing. The staging queue
 * holds data on transient backpressure instead of consuming it early. */
#define ENF_EV_LOGIC_STREAM  0x06

/* transfer modes */
#define ENF_TM_RAW           0
#define ENF_TM_MINMAX        1
#define ENF_TM_AVG           2
#define ENF_TM_SKIP          3
#define ENF_TM_RMS           4
#define ENF_TM_SUM           5

/* sample format codes (FLAGS bits 1..3) */
#define ENF_FMT_I16          0
#define ENF_FMT_I8           1
#define ENF_FMT_MINMAX32     2
#define ENF_FMT_AVG16        3
#define ENF_FMT_RMS16        5
#define ENF_FMT_SUM32        6
#define ENF_FMT_PACKED_RAW   7   /* negotiated v1 RAW, never aggregate */

#define ENF_HDR_FLAG_TIMESTAMP 0x0001u
#define ENF_HDR_FLAG_SAMPLE_INDEX 0x0020u // exact wire index for certified phase at 3M (max capability)

/* TLV tags */
#define ENF_TAG_BOARD_ID     0x01
#define ENF_TAG_FW_VERSION   0x02
#define ENF_TAG_ADC_COUNT    0x03
#define ENF_TAG_HW_CAPS      0x04
#define ENF_TAG_SDRAM_BYTES  0x05
#define ENF_TAG_NET_DEST     0x06
#define ENF_TAG_ADC_STAGE_DIAG 0x70 /* v1: flags u8, address u32, capacity samples u32 */
#define ENF_TAG_CHANNELS     0x10
#define ENF_TAG_RESOLUTION   0x11
#define ENF_TAG_RATE         0x12
#define ENF_TAG_MODE         0x13
#define ENF_TAG_TRANSFER     0x14
#define ENF_TAG_DECIM_K      0x15
#define ENF_TAG_RECORD       0x16
#define ENF_TAG_PRE_TRIG     0x17
#define ENF_TAG_POST_TRIG    0x18
#define ENF_TAG_TRIG_LEVEL   0x19
#define ENF_TAG_TRIG_SLOPE   0x1A
#define ENF_TAG_VREF_UV      0x20
#define ENF_TAG_FULLSCALE    0x21
#define ENF_TAG_GAIN         0x22
/* R278 (his sample-time order): the ADC sampling time in TENTHS of an
 * ADC-clock cycle - the H7 ladder 15/25/85/165/325/645/3875/8105 (AN2834
 * Table 2, the STM32H7 column). 0x23 sits after GAIN; a host older than
 * R278 never sends it (missing tag keeps the current value) and a flash
 * older than R278 skips it (the unknown-tag law) - both directions stay
 * wire-compatible, and the ECHO's presence is the version tell. */
#define ENF_TAG_SAMPLE_TIME 0x23
/* R280: the FFT config TLVs (SET_FFT_CONFIG; same TLV law as the
 * acquisition config - unknown tags are SKIPPED by the apply, so an
 * older flash ignores what it does not know and echoes the rest). */
#define ENF_TAG_FFT_ENABLE    0x24   /* u8:  0 off, 1 on */
#define ENF_TAG_FFT_WINDOW    0x25   /* u8:  FFTA_WindowType 0..6 */
#define ENF_TAG_FFT_SIZE      0x26   /* u16: pow2 256..65536 */
#define ENF_TAG_FFT_REMOVE_DC 0x27   /* u8:  0/1 */
#define ENF_TAG_FFT_CHANNEL   0x28   /* u8:  0..2 (mask bit index) */

/* ---- R282m: the AWG (his «هر دو دک» order) — SET_DAC 0x17 ------------
 * The HOST plans the integers (the C# Core DacClock: N points, PSC, ARR
 * — the exactness lives in the clock, never in bent samples); the device
 * obeys, echoes its own state after EVERY frame, and applies the table
 * the moment the last chunk lands. A frame is a CONFIG (points+psc+arr
 * -> the receiver arms, received=0), a CHUNK (data -> appended at the
 * device's own cursor; the completing chunk calls the port's apply), or
 * a STOP (enable=0). Old flashes answer ST_BAD_CMD (honest refusal). */
#define ENF_CMD_SET_DAC       0x17
/* the DATA plane: the wire's TLV length is ONE byte (255 max), so the
 * table rides a BINARY frame, not a TLV — [channel u8][pad u8 = 0]
 * [count u16 LE][count x u16 LE codes], count 1..510 (the 1024-byte
 * payload law). The echo is the same SET_DAC state law. */
#define ENF_CMD_SET_DAC_DATA  0x18
#define ENF_TAG_DAC_ENABLE    0x29   /* u8:  0 = stop the channel */
#define ENF_TAG_DAC_CHANNEL   0x2A   /* u8:  0 = DAC1_OUT1 (PA4), 1 = OUT2 (PA5) */
#define ENF_TAG_DAC_POINTS    0x2B   /* u16: points per cycle N (16..4096) */
#define ENF_TAG_DAC_PSC       0x2C   /* u16: the host's timer prescaler */
#define ENF_TAG_DAC_ARR       0x2D   /* u16: the host's timer period */
#define ENF_TAG_DAC_TARGET_MHZ 0x2E  /* u32: requested f in mHz (informational) */
#define ENF_TAG_DAC_DATA      0x2F   /* var: the chunk's u16 LE codes (even) */
/* the echo tags (the device's OWN state) */
#define ENF_TAG_DAC_E_POINTS   0x31  /* u16 */
#define ENF_TAG_DAC_E_PSC      0x32  /* u16 */
#define ENF_TAG_DAC_E_ARR      0x33  /* u16 */
#define ENF_TAG_DAC_E_RECEIVED 0x34  /* u16: codes stored so far (progress) */
#define ENF_TAG_DAC_E_RUNNING  0x35  /* u8 */
/* R118 (his dual-DAC bench: two channels applied seconds apart ran at
 * an undefined relative phase — each apply starts its OWN timer): the
 * SYNC verb — a channel-less SET_DAC frame carrying only this tag
 * restarts every RUNNING channel from sample 0 at one instant. The
 * echo's E_SYNCED mask names the channels actually restarted (the
 * device's truth; 0 = nothing was playing, an honest no-op). */
#define ENF_TAG_DAC_SYNC       0x36  /* req u8: 1 = sync all running channels */
#define ENF_TAG_DAC_E_SYNCED   0x37  /* echo u8: bitmask of channels the last SYNC restarted */
#define ENF_TAG_DAC_BUFFER     0x61  /* u8: 0 = Buffer OFF (MODE=010), 1 = Buffer ON (MODE=000), 2 = Auto */

/* ---- R148: the PWM outputs (his «اول بریم روی بخش خروجی ها») ----------
 * SET_PWM is DAC-shaped by law: the HOST solves the integers (the C#
 * Core PwmClockSolver — the DacClock exact-divide law with the
 * max-ARR factorization, duty as compare COUNTs, dead-time as the raw
 * BDTR DTG byte) and the device obeys them verbatim, validates
 * against its board table and echoes its OWN state (ck + TLVs) after
 * every frame. One frame, one OUTPUT (an index into the GET_INFO
 * descriptor's pwm_outputs table — never a raw timer/channel from the
 * wire: the board table is the only truth about which pin exists).
 * ARR/CCR ride u32 (TIM5 is a 32-bit counter — the one deliberate
 * widening vs SET_DAC's u16). A frame is a RUN (enable absent-or-1:
 * PSC+ARR+CCR ride it atomically; DTG/INVERT keep their stored value
 * when absent — the R278 law) or a STOP (enable=0: the pin parks).
 * Channels of one timer share its counter: a RUN writes the timer's
 * PSC/ARR (last wins) and the stored siblings follow (their CCRs are
 * the host's to recompute — the echo never invents a duty). */
#define ENF_CMD_SET_PWM        0x19
#define ENF_TAG_PWM_OUTPUT     0x38  /* u8:  descriptor output index */
#define ENF_TAG_PWM_ENABLE     0x39  /* u8:  0 = stop (park the pin) */
#define ENF_TAG_PWM_PSC        0x3A  /* u16: the host's timer prescaler */
#define ENF_TAG_PWM_ARR        0x3B  /* u32: the host's timer period */
#define ENF_TAG_PWM_CCR        0x3C  /* u32: the host's compare (duty counts) */
#define ENF_TAG_PWM_DTG        0x3D  /* u8:  BDTR dead-time byte (advanced timers) */
#define ENF_TAG_PWM_INVERT     0x3E  /* u8:  1 = flip the pin's active level */
/* the echo tags (the device's OWN state; 28 bytes on the wire) */
#define ENF_TAG_LOGIC_RATE     0x50  /* u32: samples per second */
#define ENF_TAG_LOGIC_DEPTH    0x51  /* u32: samples the engine records */
#define ENF_TAG_LOGIC_TRIGGER  0x52  /* u16 mask + u16 value (a soft trigger) */
#define ENF_TAG_LOGIC_PRE      0x53  /* u16: samples kept before the match */
#define ENF_TAG_LOGIC_GROUP    0x56  /* u8: R161 capture groups (0x01 H, 0x02 D, 0x03 both) */
#define ENF_TAG_LOGIC_DEPTH_MAX 0x57 /* u32: R163 the PORT's own record ceiling for
                                      * these groups — the host clamps to THIS
                                      * number instead of guessing one */
#define ENF_TAG_LOGIC_MAXPERF  0x58  /* u8: R174.12 hardware max-performance state (0/1) */
#define ENF_TAG_LOGIC_PUSH     0x59  /* u8: R186 autonomous ENF stream push active (0/1) */
#define ENF_TAG_LOGIC_LANE_MASK 0x5A /* u16: R189 active RLE lane bitmask (0xFFFF = all lanes, omitted at default) */
#define ENF_TAG_PAT_REPEAT     0x5B  /* u16: R189 0 = infinite circular loop (default), 1..65535 = finite DMA_NORMAL burst count */
#define ENF_TAG_PAT_HOLD       0x5C  /* u8:  R189 1 = arm halted at CNT=0 awaiting ENF_CMD_PWM_SYNC_START */
#define ENF_TAG_PAT_E_REPEAT   0x5D  /* u16: R189 echoed when repeat_count != 0 */
#define ENF_TAG_PAT_E_HOLD     0x5E  /* u8:  R189 echoed when hold_start != 0 */
#define ENF_TAG_LOGIC_PULL     0x5F  /* u32: per-lane GPIO PUPDR pull bias (2 bits/lane: 0=none,1=UP,2=DOWN; omitted when 0) */
#define ENF_TAG_LOGIC_FROM     0x54  /* u32: the block's first sample (request) */
#define ENF_TAG_LOGIC_PAIRS    0x55  /* u16: the pair budget (request) */
#define ENF_TAG_PWM_E_OUTPUT   0x47  /* u8 */
#define ENF_TAG_PWM_E_PSC      0x48  /* u16 */
#define ENF_TAG_PWM_E_ARR      0x49  /* u32 */
#define ENF_TAG_PWM_E_CCR      0x4A  /* u32 */
#define ENF_TAG_PWM_E_DTG      0x4B  /* u8 */
#define ENF_TAG_PWM_E_INVERT   0x4C  /* u8 */
#define ENF_TAG_PWM_E_RUNNING  0x4D  /* u8 */

/* ---- R151: SET_PWM_PATTERN (docs/PWM_PATTERN_DESIGN.md) ----------------
 * Variable-duty PWM: a per-period CCR table the timer's update-DMA
 * plays forever (zero CPU). The two-command idiom of SET_DAC /
 * SET_DAC_DATA rides again: 0x1A stores the plan (the SET_PWM tags +
 * PAT_POINTS), 0x1B streams the table in binary chunks
 * ([output u8][0x00][count u16 LE][count x u32 LE]); the completed
 * table applies atomically. Pattern only exists on outputs whose
 * descriptor flag bit4 is set (TIM12 has no DMA request in silicon). */
#define ENF_CMD_SET_PWM_PATTERN       0x1A
#define ENF_CMD_SET_PWM_PATTERN_DATA  0x1B
#define ENF_TAG_PAT_POINTS     0x3F  /* u16: table length 1..ENF_PAT_MAX_POINTS */
#define ENF_PAT_MAX_POINTS     4096u /* R152: 1024 -> 4096 (his long custom tables: formula/UART text need the room; 4 slots x 4096 x 4 B = 64 KiB of D1 bss — the pattern pool is the only big static here, and it still leaves the AXI SRAM mostly empty. The u16 wire fields (points / received) already cover it; DMA NDTR is 16-bit too) */
/* R166: the pattern pool's own size, named once — 4 slots x 4096 x 4 B.
 * The port asserts sizeof(pat_buf) against it and the ledger mirror
 * reads the same constant, so 'PAT_POOL x the ceiling' can never drift
 * away from the number the D1 budget was computed with. */
#define ENF_PAT_POOL_BYTES     65536u
/* R167: the AWG's own table pool (2 channels x 4096 points x 2 B = 16 KB).
 * Same DMA-read idiom as the pattern tables, so it takes the same section. */
#define ENF_AWG_POOL_BYTES     16384u
#define ENF_TAG_PAT_E_POINTS   0x4E  /* u16 */
#define ENF_TAG_PAT_E_RECEIVED 0x4F  /* u16: words stored so far (progress) */
#define ENF_TAG_PAT_E_SUM      0x50  /* u32: FNV-1a over the stored words' LE bytes */
#define ENF_TAG_PAT_E_RUNNING  0x51  /* u8 */
/* R185: ADC silicon pacing architecture (SET_ACQ_CONFIG / echo):
 *   0 = Synchronous Shared TIM6_TRGO across ADC1+ADC2+ADC3 (0 ns skew, frees TIM8 & TIM3 — DEFAULT)
 *   1 = Expert Independent Per-ADC Pacers (ADC1->TIM6, ADC2->TIM8, ADC3->TIM3)
 * Omitted from canonical echo when 0 so default SET_ACQ_CONFIG stays byte-exact with R278 goldens. */
#define ENF_TAG_ADC_PACING     0x52  /* u8: 0 = Shared TIM6_TRGO (default), 1 = Independent TIM6/8/3 */
#define ENF_ADC_PACING_SHARED_TIM6 0u
#define ENF_ADC_PACING_INDEPENDENT 1u

/* ---- R148: descriptor v2 (GET_INFO, additive — old hosts skip them) ---
 * «هر برد خودش رو معرفی کنه» (docs/PWM_DIO_ANALYSIS §4): the board
 * describes ITSELF; the host builds its racks from these bytes only
 * and a capability the board does not declare simply has no control.
 * pin_code = (port << 4) | pin with A=0 (PA8 = 0x08, PH10 = 0x7A). */
#define ENF_TAG_MODEL_NAME     0x40  /* char[]: human identity (display only) */
#define ENF_TAG_ADC_PIN_NAMES  0x41  /* NUL-separated pin labels, channel order */
#define ENF_TAG_PWM_OUTPUTS    0x42  /* per output: [timer u8][channel u8]
                                      * [pin_code u8][flags u8] — flags:
                                      * bit0 complementary pin present,
                                      * bit1 this pin IS the N output,
                                      * bit2 32-bit timer, bit3 advanced
                                      * (dead-time/BDTR), bit4 pattern-DMA */
#define ENF_TAG_DAC_COUNT      0x43  /* u8: R180 hardware DAC channel count (ENF_DAC_CHANNELS) */
#define ENF_TAG_DAC_PIN_NAMES  0x44  /* char[]: NUL-separated DAC output pin labels ("PA4\0PA5") */
#define ENF_TAG_LA_COUNT       0x45  /* u8: R183 hardware Logic Analyzer lane count (ENF_BOARD_LA_LANES = 7 on STM32H743; 16+ on FPGA) */
#define ENF_TAG_LA_PIN_NAMES   0x46  /* char[]: R183 NUL-separated LA pin labels ("PH8\0PH9\0PH11\0PH12\0PH13\0PH14\0PH15") */
#define ENF_TAG_LA_GROUPS      0x47  /* u8: R183 board-supported capture group mask (ENF_BOARD_LA_GROUPS = 0x01 on STM32H743 Port H) */
#define ENF_TAG_VREF_MEAS_UV   0x48  /* u32: R184 factory-trimmed VREFINT (0x1FF1E860) measured VDDA in uV */
#define ENF_TAG_LINK_BUDGET_BPS 0x49 /* u32: active transport link budget in bytes/s */
/* R282-round2 (bottleneck #1): [u32 TCP_SND_BUF][u32 TCP_WND], the two lwIP
 * knobs that decide the TCP ceiling. Additive and optional: an old host skips
 * the tag, and a port without TCP keeps TCP_WND = 0 ("unknown", never a
 * guess). The bench on af6a942 sat at 8192/8192 -- 59 Mbps against a 59.3
 * Mbps requirement -- and nothing in the log could say so; now GET_INFO does,
 * and the host prints it into its TCP ingress line. */
/* R285: this tag shipped on 0x4A, which ENF_TAG_PWM_E_CCR has owned since
 * R151. NOT a wire bug: the PWM echo is the body of a SET_PWM response and
 * this lives in GET_INFO, and tag numbers are scoped to the message body they
 * appear in — so nothing was ever mis-parsed on the bench. What was wrong is
 * that one header gave two unrelated facts the same literal, sitting four
 * lines apart, with a u32 on one side and u32+u32 on the other. The next
 * reader to walk a body for "0x4A" inherits a trap that parses cleanly
 * either way, and no test covered the pair.
 *
 * The tag moves; the PWM wire format R151 pinned against enf.h does not. It
 * also leaves 0x46..0x4F, the contiguous PWM-echo block, so a future echo
 * field cannot land on it. A host that predates this change simply does not
 * find the tag, which is the "old host skips an optional additive tag"
 * behaviour the format already promises — and a host that does look got
 * nothing before R285 anyway: the real defect was that no C# reader existed
 * for this tag at all, so the ceiling was published and never read. */
#define ENF_TAG_TCP_WINDOW 0x6A /* [u32 snd_buf][u32 wnd] bytes; 0 = unknown */
/* GET_INFO packed RAW descriptor: [wire version=1][width flags: 10/12/14].
 * This tag is outside all currently defined ENF TLV tags. */
#define ENF_TAG_PACKED_RAW_CAPS 0x60
/* Optional GET_INFO u32 little-endian: the silicon's HAL revision, not
 * an inferred clock. No port callback = no tag = conservative host clock. */
#define ENF_TAG_ADC_REVISION  0x62
/* R286: optional GET_INFO u32 little-endian — the CONVERTER ceiling this
 * device advertises, in Hz, separate from anything the host infers from the
 * board-ID string. Absent = the identity default stands (every flash before
 * R286), so a host that skips it sees exactly the old behaviour.
 *
 * IT IS TAKEN AT FACE VALUE, NOT CLAMPED TO ENF_ACQ_MODE0_CAP_HZ. The host's
 * first implementation DID clamp it, and that was wrong: the 24 MHz cap is a
 * property of THIS firmware's 240 MHz rate ladder, and a device that
 * synthesises its samples (the R286 simulated board, and any future DMA front
 * end) has no such ladder to be capped by. The clamp made the tag a no-op --
 * a 40 MS/s ceiling still admitted nothing above 24 MS/s. What replaces it is
 * the same discipline ENF_TAG_LINK_BUDGET_BPS already uses: the number is the
 * device's CLAIM, it is restated in the host's boot log by name, and the only
 * hard bound left is arithmetic hygiene.
 *
 * STM32 firmware has no reason to send this tag at all: its ceiling IS the
 * ladder. It exists so a non-ladder device can describe itself honestly
 * instead of lying about its board id.
 *
 * 0x6B, not the first free-looking number: 0x53 is already ENF_TAG_LOGIC_PRE
 * and 0x63 is ENF_TAG_LA_PULL_CAPS. The gap 0x6A..0x6F is the knob/descriptor
 * row this tag belongs to (0x6A is TCP_WINDOW), and 0x71+ are the FFT row. */
#define ENF_TAG_ADC_CEILING_HZ 0x6B
#define ENF_TAG_LA_PULL_CAPS  0x63  /* u8: GET_INFO bit0=hardware GPIO PUPDR pull-up/pull-down supported */
#define ENF_PACKED_RAW_VERSION 1u
#define ENF_PACKED_RAW_WIDTHS  0x07u
#define ENF_VREFINT_CAL_UV     3300000u /* RM0433 s25.4.32: ST factory VREFINT calibration rail (3.300000 V @ 30 C) */
#define ENF_PWM_FLAG_COMP      0x01u
#define ENF_PWM_FLAG_IS_N      0x02u
#define ENF_PWM_FLAG_WIDE32    0x04u
#define ENF_PWM_FLAG_ADVANCED  0x08u
#define ENF_PWM_FLAG_PATTERN   0x10u
/* hw_caps v2 bits (ENF_HW_CAPS): bit4 pwm outputs, bit8 a complementary
 * pair exists, bit7 pattern-pwm (R151) (bits 5 dio_out / 6 dio_in-LA
 * stay 0 until their rounds land — a 0 bit is an honest "not on this
 * firmware") */
#define ENF_CAPS_PWM           (1u << 4)
#define ENF_CAPS_PATTERN_PWM   (1u << 7)
#define ENF_CAPS_COMP_PAIR     (1u << 8)

#define ENF_TAG_STAT_PRODUCED 0x30
#define ENF_TAG_STAT_SENT    0x31
#define ENF_TAG_STAT_DROPPED 0x32
#define ENF_TAG_STAT_MBPS    0x33
/* GET_STATUS-only additive diagnostics block (TLV tag 0x34; tag values are
 * command-scoped, so this intentionally shares a number with DAC progress).
 * v1 payload is 72 bytes: [version, flags, transport, reserved], five u64
 * times/counters, then seven u32 queue/backlog values. */
#define ENF_TAG_STAT_DIAGNOSTICS 0x34u
#define ENF_STATUS_DIAG_VERSION  1u
#define ENF_STATUS_DIAG_BYTES    72u
#define ENF_STATUS_DIAG_CLOCK_VALID          0x01u
#define ENF_STATUS_DIAG_TXBUF_SUPPORTED      0x02u
#define ENF_STATUS_DIAG_TXBUF_CURRENT_VALID  0x04u
#define ENF_STATUS_DIAG_TXBUF_RUN_HWM_VALID  0x08u
#define ENF_STATUS_DIAG_TXBUF_WINDOW_HWM_VALID 0x10u
#define ENF_STATUS_DIAG_ADC_STAGE_VALID      0x20u
#define ENF_STATUS_DIAG_SESSION_VALID        0x40u
#define ENF_STATUS_DIAG_TX_REFUSAL_SEEN       0x80u
/* Additive v1.1 terminal evidence. STOP retains its 12-byte u32 prefix,
 * followed by 'W','6','4',version=1 and four u64 grid counters.
 * EOS retains its eight-byte prefix and carries this event in the same
 * datagram, so old parsers can still read the marker unchanged. */
#define ENF_EV_FINALS64      0x07u
#define ENF_EV_CAPACITY_STOP 0x08u /* physically frozen at retention high-water */
#define ENF_EV_HARDWARE_DIAGNOSTICS 0x09u /* version 1, 50-byte end-of-session hardware snapshot */
/* R284: a CONTINUITY GAP, published WHILE the Run continues.
 * Payload: [u64 skipped_total][u32 this_skip][u32 highest_backlog_samples].
 * It is a notice, not an end: the Run keeps going with the same paced clock,
 * and the sample index after the gap is still absolute. A host that ignores
 * the event still sees the same integer in `dropped`; a host that reads it
 * can draw the gap where it really is instead of discovering it at STOP. */
#define ENF_EV_GRID_SKIP     0x0Au
#define ENF_FINALS64_VERSION 1u

/* board facts (this build) */
#define ENF_ADC_COUNT        3
#define ENF_HW_CAPS          0x19F  /* dual_interleave|third_adc|dac|fast_gpio
                                      * |pwm(bit4)|pattern(bit7)|comp_pair(bit8)
                                      * — R148/R151 */
#define ENF_SDRAM_BASE       0xC0000000u  /* FMC SDRAM Bank 1 (SDNE0) */

/* ---- R1 region 6 (R682e): THE WIDTH, READ OFF THE PRODUCT'S OWN WIRING
 *
 * The row asked for the SDRAM width and every round so far answered
 * "that needs the datasheet and the board". It does not. The width is
 * already stated, twice, inside this repository, and `32 MiB` was
 * sitting here as a bare literal that neither statement was ever
 * checked against.
 *
 * WHERE THE WIDTH IS WRITTEN DOWN (firmware/cube/projeh_ocs_fft.ioc):
 *   - the data bus is FMC_D0..FMC_D15 and NOTHING ABOVE D15, with both
 *     byte lanes FMC_NBL0/FMC_NBL1 assigned  -> 16 data bits;
 *   - the address bus is FMC_A0..FMC_A12     -> 13 row bits;
 *   - FMC_A14_BA0 and FMC_A15_BA1 are wired as FMC_BA0/FMC_BA1 (the
 *     .ioc calls the mode `FourSdramBanks1`) -> 4 internal banks;
 *   - FMC.ColumnBitsNumber1 = FMC_SDRAM_COLUMN_BITS_NUM_9 -> 9 column
 *     bits. (This one IS in FMC.IPParameters; see the warning below.)
 *
 * AND THE SECOND STATEMENT, independent of the .ioc: this firmware
 * refuses to drive PD0/PD1/PD8..PD10/PD14/PD15 because they are the
 * SDRAM data pins (enf.h "FMC SDRAM and are untouched", the logic
 * capture's pin map, and the port's own mask). Those seven plus
 * PE7..PE15 are exactly a 16-bit bus. A 32-bit part would have to
 * claim sixteen more pins that this firmware hands to other engines.
 *
 * SO THE SIZE IS NOT A GUESS:
 *   2^13 rows * 2^9 columns * 4 banks * 2 bytes = 33,554,432 = 32 MiB,
 * which is the number that was already here - now derived from the
 * wiring instead of repeated next to it. (For the record this geometry
 * is a 256 Mbit x16 part; the datasheet would TELL us the same thing,
 * which is why not having it was never the blocker.)
 *
 * WHAT THE READING FOUND, AND IT IS NOT NOTHING: `FMC.IPParameters` in
 * the .ioc lists seventeen parameters - every timing, plus the column
 * bits - and does NOT list MemoryDataWidth, RowBitsNumber or
 * InternalBankNumber. The three fields that decide how many bytes
 * exist are the three CubeMX is not recording, so they are whatever
 * the generator's defaults are on the day somebody regenerates. The
 * bank the firmware believes in is therefore held together by a .ioc
 * that does not state it and a literal here that nothing compared to
 * anything. This block is the comparison. tools/static_checks.py
 * re-derives all four numbers FROM the .ioc pin map and fails if they
 * drift from these macros.
 *
 * STILL OWED TO THE BOARD (named, not counted): that the part fitted to
 * a given unit is the one the pin map describes, and the region origin
 * in the Cube linker template (0xC0100000 - one megabyte high, see
 * firmware/enf/enf_sdram.ld and docs/HW_TEMPLATE_REVIEW.md). Neither is
 * a width question. */
#define ENF_SDRAM_BUS_BITS   16u   /* FMC_D0..D15, NBL0+NBL1  */
#define ENF_SDRAM_ROW_BITS   13u   /* FMC_A0..A12             */
#define ENF_SDRAM_COL_BITS    9u   /* FMC.ColumnBitsNumber1   */
#define ENF_SDRAM_BANKS       4u   /* FMC_BA0, FMC_BA1        */
#define ENF_SDRAM_BYTES \
    ((1u << ENF_SDRAM_ROW_BITS) * (1u << ENF_SDRAM_COL_BITS) \
     * ENF_SDRAM_BANKS * (ENF_SDRAM_BUS_BITS / 8u))

/* ---- B12 (R662): THE WHOLE TENANCY, IN ONE PLACE ---------------------
 *
 * Every pool that asks for .sdram had its own ENF_STATIC_ASSERT, and
 * each one proved the same small thing: that the buffer is the size
 * its own macro says. Nothing anywhere added them up. A budget that is
 * only ever checked a term at a time is not a budget - the fifth pool
 * can be added without anyone noticing the bank is full, because no
 * line of code ever names the bank's capacity next to the sum.
 *
 * So the sum is named here, once, and enf_stm32_port.c asserts it
 * against the sizeof of the REAL OBJECTS - not against these numbers
 * repeated. Adding or growing a pool without coming back here is a
 * compile error, which is the only kind of budget that stays true.
 *
 *   adc_stage  3 x 4194304 x u16     24 MiB  ADC staging ring (.sdram)  [R284: was 6]
 *   replay     4096 x 1480 B     ~5.78 MiB  ADC ENFS packet cache (.sdram) [R284: was 8192]
 *   replay tags 4096 x u64         32 KiB  session epoch tags (.sdram) [R284]
 *   la_rle_q     2 x 65536 x u16    256 KiB  logic RLE queue (internal RAM)
 *   la_pool          49152 x u16     96 KiB  logic record pool (internal RAM)
 *   pat_buf      4 x  4096 x u32     64 KiB  pattern tables (internal RAM)
 *   awg_dma_buf  2 x  4096 x u16     16 KiB  DAC tables (internal RAM)
 * R284 (his order: the bank is only 55% used, use the rest): the replay ring
 * had served ZERO requests in 800 s of bench (replayReq=0 on every one of 758
 * TELEM lines across four runs; worst host queue depth 1.7% of capacity), so it
 * was cut to 4096 slots -- still 58x the largest backlog ever observed, and
 * still the only thing that can answer a host's resend request over UDP --
 * and the stage took the rest: 24 MiB, 4x the samples. Tenancy is now 29.81
 * MiB of the 32 MiB bank (93%), and the 2.19 MiB left is deliberate: the
 * linker template is one megabyte short (see below) and this must fit a
 * 31 MiB window before it can claim a 32 MiB one. The stage is what decides
 * whether a link shortfall ends a Run; the replay cache only helps a lossy one.
 * Finite burst/replay headroom does not cure sustained underspeed.
 * Any future "we are out of memory" belongs to RAM_D1 or to the wire
 * (see A-FW-05), and a plan that proposes to buy headroom by trimming
 * these pools is solving a problem this firmware does not have. */
/* R718: LA hot buffers left SDRAM (la_pool 96 KiB -> RAM_D2_LA / RAM_D1;
 * la_rle_word + la_rle_run 256 KiB -> RAM_D1).
 * R719: pat_buf (64 KiB) moved from 120 MHz 16-bit SDRAM into 240 MHz AXI
 * SRAM (RAM_D1 .dma_buffer_d1) so 3-wire 4 MHz pattern DMA2 streams (e.g.
 * 1 MS/s SPI SCLK+MOSI+CS) never starve CS on FMC row-miss contention.
 * AWG high-rate fix: awg_dma_buf (16 KiB) also moved from SDRAM into
 * RAM_D1 (.dma_buffer_d1) so >=1 MS/s DAC DMA1_Stream2/3 never hit FMC
 * SDRAM row-miss underrun (DAC_SR_DMAUDR1/2).
 * SDRAM tenants: adc_stage + replay slots and tags. */
#define ENF_SDRAM_ADSTAGE_BYTES  (3u * 4194304u * 2u)  /* 24 MiB, R284 */
#define ENF_SDRAM_TENANTS_BYTES  (ENF_SDRAM_ADSTAGE_BYTES + ENF_REPLAY_BYTES)
#define ENF_SDRAM_FREE_BYTES     (ENF_SDRAM_BYTES - ENF_SDRAM_TENANTS_BYTES)
#define ENF_TIM_CLK          240000000u  /* APB1 timer clock (480/2 core) */

/* ---- R166: SDRAM IS A SECTION, NEVER A POINTER -------------------------
 *
 * His order, verbatim: «از حافظه sdram به صورت پوینتری استفاده نکن از سکشنش
 * استفاده کن» — do not address SDRAM through a hand-written pointer; place
 * the buffers through its SECTION.
 *
 * Why the pointer is the wrong tool, in this project's own terms:
 *   - a pointer to 0xC0... bypasses the linker: nothing in the .map says the
 *     bytes exist, nothing refuses an overflow, and a second buffer written
 *     the same way can silently overlap the first;
 *   - a pointer knows nothing about alignment (32 B for the D-cache and for
 *     the DMA's burst), so every new buffer repeats the alignment promise;
 *   - a pointer cannot be checked at boot. A section can: the buffer's own
 *     address tells the truth, and this library prints it (see the port's
 *     `DBG mem:` line) instead of assuming.
 *
 * The section is `.sdram`, supplied by firmware/enf/enf_sdram.ld (a Cube
 * linker-script fragment the OWNER pastes in — this repo never edits Cube
 * files). Without that fragment the attribute still compiles, the buffer
 * lands wherever the orphan-section rule puts it (usually right back in
 * RAM_D1), and the boot line says so by name. Never silent.
 *
 * ENF_SECTION_SDRAM is the ONE spelling of the placement; a buffer that
 * wants SDRAM says exactly this and nothing else. */
#if defined(__GNUC__) || defined(__clang__)
#  define ENF_SECTION_SDRAM  __attribute__((section(".sdram"), aligned(32)))
#else
#  define ENF_SECTION_SDRAM  /* no placement language: stays in .bss */
#endif

/* ------------------------------------------------------------------
 * R606 - THE DECODE HOT PATH, and the three switches that move it.
 *
 * His request was "preprocessor directives, compiler pragmas, anything
 * that raises performance". Here they are, and every one of them is
 * OFF by default, because each one trades something real away and the
 * default build must stay the build that is known to work.
 *
 * ENF_DECODE_IN_ITCM    place the decode engine in ITCM-RAM
 * ENF_DECODE_O3         compile the decode engine at -O3
 * ENF_DECODE_HINTS      give the compiler the branch probabilities
 *
 * ---- 1. ITCM ------------------------------------------------------
 * The M7 fetches from ITCM in ONE cycle with no bus contention and no
 * cache to miss. Flash on this part is 2-3 wait states at 480 MHz; the
 * I-cache hides that until a capture evicts it, which is exactly when
 * the decode path is hottest. 64 KB of ITCM sits unused in this design.
 *
 * THE CATCH, and it is a real one: unlike `.sdram`, ITCM is NOT a
 * NOLOAD scratch section. The code must be COPIED from flash to ITCM
 * before main() runs. If the section is declared without the copy, the
 * board jumps into uninitialised RAM and HardFaults on the first
 * decoded edge. firmware/enf/enf_itcm.ld carries both the section and
 * the copy; paste it, or leave this switch at 0. That is why the
 * default is 0 and why nothing here turns it on for you.
 *
 * ---- 2. -O3 -------------------------------------------------------
 * The decode engines are small loops over a switch. -O3 unrolls and
 * inlines them where -O2 will not. It costs flash, and ONLY the decode
 * translation unit is affected - the pragma is scoped, so the rest of
 * the firmware keeps the optimisation level it was validated at.
 *
 * ---- 3. branch hints ----------------------------------------------
 * Every engine is overwhelmingly "no edge this sample, return". The
 * M7's branch predictor learns that, but only after it has been
 * trained, and a capture that alternates between buses retrains it
 * constantly. Telling the compiler lets it lay the fall-through out
 * straight and push the refusals off the hot line.
 *
 * NONE of these changes a single decoded value. The 464-check battery
 * must pass identically with every combination, which is the only
 * reason it is safe to offer them. */
/* ------------------------------------------------------------------
 * R606 - DTCM, and the one rule that decides what may live there.
 *
 * The H743 has three fast memories and they are NOT interchangeable:
 *
 *   ITCM  64 KB  @ 0x00000000   code, 1-cycle fetch, no cache needed
 *   DTCM 128 KB  @ 0x20000000   data, 1-cycle access, zero contention
 *   AXI  512 KB  @ 0x24000000   RAM_D1 - everything else lives here
 *
 * DTCM is the fastest data memory on the part. It is tightly coupled to
 * the core, so it never contends with a DMA burst, never misses a
 * cache, and needs no clean/invalidate dance.
 *
 * ===== AND THAT IS EXACTLY WHY IT IS DANGEROUS =====
 *
 * DMA1 and DMA2 CANNOT SEE DTCM. They sit on the AHB matrix in domain
 * D2; the TCMs hang off the Cortex-M7 itself. A buffer a DMA fills
 * must NOT be placed here - the transfer does not fault, it simply
 * reads or writes nothing useful, and you get a silent stream of
 * zeroes or stale data. That failure looks exactly like a dead sensor.
 *
 * So, concretely, for THIS design:
 *
 *   MUST NOT go in DTCM          why
 *   ---------------------------  --------------------------------
 *   the ADC circular buffers     DMA1 Streams 1/4/5 fill them
 *   the LA logic record pool     DMA2 fills it from TIM4
 *   the DAC pattern tables       DMA1 Stream 2 drains them
 *
 *   SHOULD go in DTCM            why
 *   ---------------------------  --------------------------------
 *   ENF_DecodeCtx (512 B)        CPU-only, touched EVERY sample
 *   FFT scratch / twiddles       CPU-only, random access
 *   the main stack               usually already there by default
 *
 * The one exception worth knowing, and it ties to the MDMA note in
 * docs/MDMA_BANDWIDTH_R606.md: the MDMA *can* reach the TCMs, through
 * the Cortex-M7's AHBS slave port. If you ever want a DMA-fed buffer
 * in DTCM, the master DMA is the only one that can fill it.
 *
 * THE SECTION NAME IS ".dtcmram", NOT ".dtcm". The stock CubeIDE H7
 * script people actually paste uses *(.dtcmram*), so the macro matches
 * that. Get this wrong and nothing fails: the orphan section lands in
 * RAM_D1 next to .bss and you simply never reach DTCM. Check with
 * tools/lint_linker_script.py, which compares this exact string against
 * the globs in your .ld.
 *
 * firmware/enf/enf_dtcm.ld supplies the section. Unlike .itcm this one
 * is NOLOAD-safe for scratch (nothing to copy), but a buffer that
 * needs an initial value still needs the same AT> FLASH treatment -
 * so this macro is for SCRATCH ONLY and says so. */
#if defined(__GNUC__) || defined(__clang__)
#  define ENF_SECTION_DTCM  __attribute__((section(".dtcmram"), aligned(8)))
#else
#  define ENF_SECTION_DTCM  /* no placement language: stays in .bss */
#endif

/* R718: RAM_D3 (64 KiB @ 0x38000000) and upper RAM_D2 (144 KiB @ 0x30024000).
 *   - .ram_d3: CPU-only / cold command scan buffers (48 KiB) moved out of RAM_D1.
 *   - .ram_d2_la: DMA2-written LA record pool (96 KiB) placed ABOVE the reserved
 *     0x30000000..0x30023FFF region (ETH descriptors, 0x30006000 lwIP heap,
 *     0x3000C000..0x30023FFF ENF_ADC_RING_PTR1..3). Never shares .dma_buffer.
 * R719: RAM_D1 (512 KiB @ 0x24000000, zero-wait-state 240 MHz AXI SRAM):
 *   - .dma_buffer_d1: 3-wire/multi-wire pattern DMA2 pool (64 KiB pat_buf),
 *     eliminating FMC SDRAM row-miss starvation on DMA2_Stream2 (CS) at >=1 MS/s SPI.
 *   All fall back safely into RAM_D1 .bss if their .ld section is absent. */
#if defined(__GNUC__) || defined(__clang__)
#  define ENF_SECTION_RAM_D3     __attribute__((section(".ram_d3"), aligned(32)))
#  define ENF_SECTION_RAM_D2_LA  __attribute__((section(".ram_d2_la"), aligned(32)))
#  define ENF_SECTION_RAM_D1     __attribute__((section(".dma_buffer_d1"), aligned(32)))
#else
#  define ENF_SECTION_RAM_D3
#  define ENF_SECTION_RAM_D2_LA
#  define ENF_SECTION_RAM_D1
#endif

#define ENF_RAM_D1_BASE           0x24000000u
#define ENF_RAM_D1_BYTES          (512u * 1024u) /* 0x24000000..0x2407FFFF: 512 KiB AXI SRAM */
#define ENF_RAM_D2_BASE           0x30000000u
#define ENF_RAM_D2_RESERVED_BYTES (144u * 1024u) /* 0x30000000..0x30023FFF: ETH + lwIP + ADC rings */
#define ENF_RAM_D2_LA_BASE        0x30024000u
#define ENF_RAM_D2_LA_BYTES       (144u * 1024u) /* 0x30024000..0x30047FFF: 144 KiB free D2 window */

#ifndef ENF_DECODE_IN_ITCM
#  define ENF_DECODE_IN_ITCM 0
#endif
#ifndef ENF_DECODE_O3
#  define ENF_DECODE_O3 0
#endif
#ifndef ENF_DECODE_HINTS
#  define ENF_DECODE_HINTS 1      /* free, and cannot misplace code */
#endif

#if ENF_DECODE_IN_ITCM && (defined(__GNUC__) || defined(__clang__))
#  define ENF_DECODE_HOT __attribute__((section(".itcm")))
#else
#  define ENF_DECODE_HOT
#endif

#if ENF_DECODE_HINTS && (defined(__GNUC__) || defined(__clang__))
#  define ENF_LIKELY(x)   __builtin_expect(!!(x), 1)
#  define ENF_UNLIKELY(x) __builtin_expect(!!(x), 0)
#else
#  define ENF_LIKELY(x)   (x)
#  define ENF_UNLIKELY(x) (x)
#endif

/* C99 has no _Static_assert and this tree builds -std=c99 -Werror, so the
 * compile-time check is the typedef trick — used where a ledger number and a
 * buffer's real size must never drift apart. */
#define ENF_STATIC_ASSERT(cond, name) typedef char enf_sa_##name[(cond) ? 1 : -1]

/* Is this address inside the chip's SDRAM window? The port reports the
 * answer at boot; the app never guesses it. (`p` may be any pointer.) */
#define ENF_IN_SDRAM(p) \
    (((uintptr_t)(p) >= (uintptr_t)ENF_SDRAM_BASE) && \
     ((uintptr_t)(p) - (uintptr_t)ENF_SDRAM_BASE < (uintptr_t)ENF_SDRAM_BYTES))

#define ENF_IN_RAM_D1(p) \
    (((uintptr_t)(p) >= (uintptr_t)ENF_RAM_D1_BASE) && \
     ((uintptr_t)(p) - (uintptr_t)ENF_RAM_D1_BASE < (uintptr_t)ENF_RAM_D1_BYTES))

#define ENF_IN_RAM_D2_RESERVED(p) \
    (((uintptr_t)(p) >= (uintptr_t)ENF_RAM_D2_BASE) && \
     ((uintptr_t)(p) - (uintptr_t)ENF_RAM_D2_BASE < (uintptr_t)ENF_RAM_D2_RESERVED_BYTES))

#define ENF_IN_RAM_D2_LA(p) \
    (((uintptr_t)(p) >= (uintptr_t)ENF_RAM_D2_LA_BASE) && \
     ((uintptr_t)(p) - (uintptr_t)ENF_RAM_D2_LA_BASE < (uintptr_t)ENF_RAM_D2_LA_BYTES))

#define ENF_STATS_PERIOD_US  100000u     /* STATS chunk cadence */

/* ---- the port: ENF passes handles; the library stays portable ---------- */

/* forward declaration: ENF_Port's fft_poll hook (R280) receives the
 * device before its full definition below */
/* ---- R160: the logic capture config (SET_LOGIC; sticky) ---------------- */

typedef struct enf_device ENF_Device;   /* forward: the laws below take it */

#define ENF_LOGIC_MAX_DEPTH     262144u  /* 256 K samples x 2 B = 512 KB; the
                                          * port's own buffer decides below
                                          * this ceiling — a bigger record is
                                          * a streaming job, not one block */
#define ENF_LOGIC_MIN_RATE      1000u     /* 1 kS/s (wire floor) */
#define ENF_LOGIC_STD_MIN_RATE  10000u    /* 10 kS/s: standard STM32H7 bench dial floor */
#define ENF_LOGIC_MAX_RATE      40000000u /* 40 MS/s normal (TIM4 / 6); /7 remains retired */
#define ENF_LOGIC_MAXPERF_RATE  48000000u /* TIM4 / 5 request ceiling; sustained DMA/link throughput unverified */
#define ENF_LOGIC_TIM_CLK_HZ    240000000u /* 240 MHz APB1 TIM4 kernel clock on STM32H743 */
#define ENF_LOGIC_BLOCK_HEADER  17u       /* seq(2) flags(1) first(4) samples(4)
                                           * rate(4) pairs(2) */
#define ENF_LOGIC_FLAG_RLE      0x01u
#define ENF_LOGIC_BLOCK_MAX_PAIRS 240u    /* 17 + 240*4 = 977 B < the 1024
                                           * payload — the block's own ceiling */
#define ENF_LOGIC_STREAM_MAX_PAIRS 340u   /* R186: 12+3+7+17 + 340*4 = 1399 B <= 1440 MTU */
/* R705b (LA acquisition audit m-6): ONE name for the STREAM_READ ceiling.
 *
 * Three different numbers used to govern one path: this reply was capped
 * at a bare 236 written twice in enf_ctl.c, the block's own ceiling is
 * 240, the ENFS stream packet budget is 340, and the host clamped its
 * request to 238.
 * None of them disagreed in a way that could corrupt a block -- the
 * firmware clamps whatever it is asked for -- but four numbers for one
 * limit is how an off-by-two eventually ships.
 *
 * The STREAM_READ reply is NOT a bare block: it carries a 4-byte dropped-
 * sample count first, and the framing adds 3 more bytes around the body.
 * So the budget is ENF_CACHE_BUF - 3 (frame) - 4 (dropped) and the block
 * must fit in what is left. The value stays 236 -- this round renames,
 * it does not re-tune a wire -- and ENF_STATIC_ASSERT below proves it
 * fits with room to spare, so the next person to change it finds out at
 * COMPILE time rather than by overrunning a response buffer. */
#define ENF_LOGIC_STREAM_READ_MAX_PAIRS 236u
/* R614: THE POLL IS BOUNDED BY TIME, NOT BY A BLOCK COUNT.
 *
 * The push loop used to emit at most 4 datagrams per ENF_Poll. That
 * is not a workload limit, it is a GRANULARITY limit -- the board
 * still has to ship every datagram the signal generates, so a small
 * per-poll count does not reduce the work, it only demands a higher
 * poll rate to get through it. At ~750k edges/s and 340 pairs per
 * datagram the stream needs ~2206 datagrams/s, so a budget of 4
 * silently required 551 polls/s, sustained, at EVERY sample rate.
 *
 * Nothing guaranteed that rate. There is no RTOS and no timer here:
 * ENF_Poll is called from the Cube while(1) loop, so the poll rate is
 * EMERGENT, and the pump's work per poll grows with the backlog.
 * A service rate that falls as load rises is a saturation spiral, and
 * it is why the failure was a cliff at ~5 MS/s rather than a slope.
 *
 * A count cannot express the real constraint, which is "do not hold
 * the loop so long that lwIP starves". Time can. The loop now drains
 * as many datagrams as fit in one slice and then yields, so the
 * throughput ceiling rises with the hardware instead of being pinned
 * to a constant chosen when the rates were lower.
 *
 * 2 ms is ~1/8 of the 16 ms a 60 Hz host expects and fits the
 * 13.05 ms raw-ring slack at 5 MS/s. At 48 MS/s the guarded ring
 * laps in ~1.36 ms: this budget is NOT a lossless-Live guarantee.
 * Inspect dropped/seams and poll latency on the board. */
#define ENF_LOGIC_POLL_SLICE_US   2000u
#define ENF_LOGIC_POLL_MAX_BLOCKS 64u
#define ENF_LOGIC_BLOCK_SCAN_MAX  8192u   /* R179: scan up to 8192 raw DMA words
                                           * per LOGIC_BLOCK request (u16 offset
                                           * fits <= 65535); ENF_LogicCompact still
                                           * cuts cleanly at <= 240 RLE pairs so
                                           * typical PWM bursts cross the wire in
                                           * 2-3 datagrams instead of 42-103. */
/* R161 / R174.12: the TWO capture groups on the real STM32H743IIT6 board
 * (.ioc ground truth):
 *   * Port H (7 inputs -> D0..D6): PH8, PH9, PH11, PH12, PH13, PH14, PH15.
 *     PH10 is TIM5_CH1 PWM output and is NEVER reconfigured or packed into LA!
 *   * Port D (6 inputs -> D7..D12): PD2..PD7 (PD0, PD1, PD8..10, PD14..15 are
 *     FMC SDRAM and are untouched).
 * Total real hardware lanes = 7 + 6 = 13 (D0..D12). One pacing timer (TIM4)
 * drives two independent DMAMUX1 requests (TIM4_UP -> Stream4, TIM4_CH1 ->
 * Stream5); inter-port DMA arbitration skew is stated on the UI rail. */
#define ENF_LOGIC_GROUP_H       0x01u     /* Port H (7 pins): PH8..9, PH11..15 -> D0..D6 */
#define ENF_LOGIC_GROUP_D       0x02u     /* Port D (6 pins): PD2..PD7         -> D7..D12 */
#define ENF_LOGIC_GROUP_BOTH    0x03u
#define ENF_LOGIC_GROUP_H_LANES 7u
#define ENF_LOGIC_GROUP_D_LANES 6u
#define ENF_LOGIC_GROUP_LANES   13u       /* 7 + 6: portable two-group protocol width */
/* R183: STM32H743 v1 board LA hardware profile — pure 7-pin single-port
 * Port H (PH8, PH9, PH11..PH15; PH10 = TIM5_CH1 excluded; Port D retired from
 * LA so capture runs 1-byte atomic GPIOH->IDR[15:8] DMA with zero skew).
 * Future FPGA boards report wider counts via GET_INFO tags 0x45/0x46/0x47. */
#define ENF_BOARD_LA_LANES      7u
#define ENF_BOARD_LA_GROUPS     ENF_LOGIC_GROUP_H

/* R604 - THE PACKED BLOCK (his idea 2: «همون ترفندی که برای ADC زدیم»).
 *
 * The RLE form costs FOUR BYTES PER EDGE no matter how many lanes are
 * alive, so a fast three-lane SPI bus pays the same per edge as a
 * thirteen-lane one.  The packed form costs popcount(lane_mask) BITS PER
 * SAMPLE and nothing per edge.  They cross at edges = samples*bits/32 -
 * one edge every ~10.7 samples on three lanes - so neither rule wins on
 * its own and the device must MEASURE BOTH AND SEND THE SMALLER.
 *
 *   [seq u16][flags u8][first u32][samples u32][rate u32]
 *   [pairs u16 = 0][lane_mask u16][bits u8] then ceil(samples*bits/8)
 *
 * `pairs` stays in the header at zero so a pre-R604 host that only knows
 * the RLE shape reads a well-formed EMPTY block instead of garbage, and
 * the unknown flag bit makes it refuse by name. */
#define ENF_LOGIC_PACKED_HEADER 20u
#define ENF_LOGIC_FLAG_RLE      0x01u
#define ENF_LOGIC_FLAG_PACKED   0x02u

typedef struct {
    uint32_t rate_hz;
    uint32_t depth;
    uint16_t trigger_mask;
    uint16_t trigger_value;
    uint16_t pre_samples;
    uint16_t groups;        /* R161: which ports are captured (0x01/0x02/0x03) */
    uint8_t  maxperf;       /* R174.12: 1 when competing HW engines are quiesced */
    uint16_t lane_mask;     /* R189: active RLE lane bitmask (0xFFFF = all lanes) */
    uint32_t pull_cfg;      /* 2 bits/lane D0..D15: 0=floating, 1=pull-up, 2=pull-down */
} ENF_LogicConfig;

uint32_t ENF_LogicMaxDepth(void);
uint8_t  ENF_LogicCheckRate(uint32_t rate_hz);
uint8_t  ENF_LogicCheckRateMode(uint32_t rate_hz, uint8_t maxperf);
uint32_t ENF_LogicSolveTimerRate(uint32_t tim_clk_hz, uint32_t requested_hz,
                                 uint32_t *out_psc, uint32_t *out_arr);
void     ENF_LogicDefaults(ENF_LogicConfig *cfg);
/* Apply the port's optional physical group profile to a fresh device. */
void     ENF_LogicInitDeviceDefaults(ENF_Device *dev);
/* Direct config accepts same-MAXPERF-mode updates only. A mode transition
 * must go through SET_LOGIC or LOGIC_MAXPERF in the control dispatcher to
 * request the shared stop sequence; otherwise returns ENF_ST_ORDER. A port
 * callback/ACK is not proof of physical quiescence. */
uint8_t  ENF_LogicCommand(ENF_Device *dev, const uint8_t *payload, uint16_t len);
uint16_t ENF_LogicEcho(const ENF_LogicConfig *cfg, uint8_t *out, uint16_t cap);
uint8_t  ENF_LogicArm(ENF_Device *dev);
uint8_t  ENF_LogicStreamArm(ENF_Device *dev);
uint8_t  ENF_LogicStop(ENF_Device *dev);
void     ENF_LogicStreamPoll(ENF_Device *dev, uint8_t flush);
/* For nonempty input, a pair-capacity or u16-offset cut requires out_count:
 * it reports the exact consumed prefix. Resume at that sample in a new block.
 * If a cut is needed and out_count is NULL, returns 0 (discard partial arrays).
 * A long constant span may still be represented by a single offset-zero pair. */
/* R604 - lane compaction: squeeze the ACTIVE lanes down to contiguous low
 * bits, in lane order (lane 2 of mask 0b1010100 becomes bit 1).  A lane
 * outside the mask reads ZERO on the way back - the same law
 * ENF_LogicPackWord already uses for an un-captured group. */
uint16_t ENF_LogicCompactLanes(uint16_t word, uint16_t lane_mask);
uint16_t ENF_LogicExpandLanes(uint16_t compact, uint16_t lane_mask);
uint8_t  ENF_LogicLaneBits(uint16_t lane_mask);

/* R604 - the packed payload: LSB-first, `bits` bits per sample, zero
 * padded to the next byte.  The SAMPLE COUNT travels in the header, so
 * the pad is never ambiguous.  Returns the bytes written, 0 on refusal. */
uint32_t ENF_LogicPackedBytes(uint32_t count, uint8_t bits);
uint32_t ENF_LogicPackSamples(const uint16_t *words, uint32_t count,
                              uint16_t lane_mask,
                              uint8_t *out, uint32_t cap);
uint32_t ENF_LogicUnpackSamples(const uint8_t *blob, uint32_t blob_len,
                                uint32_t count, uint16_t lane_mask,
                                uint16_t *out, uint32_t cap);

/* R604 - the chooser. Measures the two encodings of the SAME block and
 * reports which one is smaller, with both sizes, so the caller can send
 * the cheaper wire and the host can be told which it got. Returns the
 * flag (ENF_LOGIC_FLAG_RLE or ENF_LOGIC_FLAG_PACKED). */
uint8_t  ENF_LogicChooseEncoding(uint32_t samples, uint32_t pairs,
                                 uint16_t lane_mask,
                                 uint32_t *out_rle_bytes,
                                 uint32_t *out_packed_bytes);

/* R604 - build the packed block payload (the twin of ENF_LogicBlock). */
uint16_t ENF_LogicPackedBlock(uint16_t seq, uint32_t first, uint32_t samples,
                              uint32_t rate, uint16_t lane_mask,
                              const uint16_t *words,
                              uint8_t *out, uint16_t cap);

/* Zero-scratch RLE-to-packed encoder for streaming poll path. */
uint16_t ENF_LogicPackedBlockFromRle(uint16_t seq, uint32_t first, uint32_t samples,
                                     uint32_t rate, uint16_t lane_mask,
                                     const uint16_t *idx, const uint16_t *wrd,
                                     uint16_t pairs,
                                     uint8_t *out, uint16_t cap);

/* ===================================================================== *
 * R604 - HARDWARE DECODE (his idea 1)
 * ---------------------------------------------------------------------
 * «به جای اینکه کل دیتای خام اون خط‌ها رو مدام بفرستیم و پهنای باند
 *  اترنت رو مشغول کنیم، دیکود روی خود سخت افزار انجام میدیم و صرفاً
 *  بایت های دیتای اصلی رو میفرستیم»
 *
 * WHY THIS IS THE BIG ONE.  Packing the lanes shrinks a sample; decoding
 * on the board removes the samples.  A 1 Mbit/s SPI bus watched at
 * 10 MS/s costs 3.75 MB/s of packed lanes and 250 kB/s of decoded bytes:
 * thirty times less, and forty such buses fit the link.
 *
 * WHY THE FRAME HAD TO SHRINK TOO.  A 16-byte annotation per decoded
 * byte would cost 2 MB/s on that bus - barely better than packing.  So a
 * frame has two forms and the device picks per frame:
 *
 *   FULL    16 B  [start u64][dur u16][slot u8][kind u8][value u16][flags u16]
 *   COMPACT  2 B  [delta u8][value u8]
 *
 * COMPACT is legal ONLY while the whole truth fits in it: the gap since
 * the previous frame is <= 255 samples, the value is <= 255, the slot
 * and kind are unchanged and no flag is raised.  The instant any of that
 * stops being true the device sends FULL.  The device never invents a
 * cadence it did not observe - that is the rule that makes the saving
 * safe to believe.
 *
 * The host twin lives in OcsFFT.Core and the arithmetic of both is
 * tools/mirrors/mirror_r604_digital_bandwidth.py.
 * ===================================================================== */
#define ENF_DEC_SLOTS            4u     /* decoders that can run at once */
#define ENF_DEC_FRAME_FULL      16u
#define ENF_DEC_FRAME_COMPACT    2u
#define ENF_DEC_DELTA_MAX      255u
#define ENF_DEC_REPLY_HEADER     8u   /* R606: dropped u32 + count u16 + payload u16 */

#define ENF_DEC_PROTO_NONE       0u
#define ENF_DEC_PROTO_SPI        1u
#define ENF_DEC_PROTO_UART       2u
/* R605 - the rest of the fleet. Ten engines, ids 1..10, advertised as a
 * bit per id in the caps word so the host never has to guess what this
 * flash can do. SMBus rides I2C; Modbus, LIN and DMX ride UART; CAN and
 * CAN-FD stay on the host and the app says so. */
#define ENF_DEC_PROTO_I2C        3u
#define ENF_DEC_PROTO_PARALLEL   4u
#define ENF_DEC_PROTO_PS2        5u
#define ENF_DEC_PROTO_MANCHESTER 6u
#define ENF_DEC_PROTO_ONEWIRE    7u
#define ENF_DEC_PROTO_I2S        8u
#define ENF_DEC_PROTO_JTAG       9u
#define ENF_DEC_PROTO_NEC        10u
#define ENF_DEC_PROTO_MAX        10u
/* R659: ENF_DEC_CAPS_VERSION lived here, stranded at 1 by R630 when
 * the live number moved to 2 (the slot record grew). Nothing ever
 * read it, but it sat beside ENF_DEC_CAPS_PROTOS wearing the name a
 * maintainer would reach for when touching the caps response -- and
 * the caps response is where the wire version is published. Sending
 * 1 makes the host's own guard (caps.Version != DecodeWireVersion)
 * refuse the board and quietly route EVERY protocol back to software
 * decode, which is the exact failure the offload rows exist to stop.
 * The one true number is ENF_DEC_WIRE_VERSION, above. */
/* bits 1..10 set, bit 0 (NONE) never set */
#define ENF_DEC_CAPS_PROTOS  0x07FEu

#define ENF_DEC_KIND_DATA        0u
#define ENF_DEC_KIND_MOSI        1u
#define ENF_DEC_KIND_MISO        2u
#define ENF_DEC_KIND_ADDR        3u   /* I2C address byte */
#define ENF_DEC_KIND_START       4u   /* I2C START */
#define ENF_DEC_KIND_STOP        5u   /* I2C STOP */
#define ENF_DEC_KIND_LEFT        6u   /* I2S */
#define ENF_DEC_KIND_RIGHT       7u
#define ENF_DEC_KIND_TDI         8u   /* JTAG */
#define ENF_DEC_KIND_TDO         9u
#define ENF_DEC_KIND_RESET      10u   /* 1-Wire */
#define ENF_DEC_KIND_PRESENCE   11u

#define ENF_DEC_FLAG_FRAMING  0x0001u   /* UART: the stop bit was not high */
#define ENF_DEC_FLAG_CS_BREAK 0x0002u   /* SPI: CS rose mid-word */
#define ENF_DEC_FLAG_OVERRUN  0x0004u   /* the frame queue lost frames */
#define ENF_DEC_FLAG_NACK     0x0008u   /* I2C: the ACK slot was high */
#define ENF_DEC_FLAG_PARITY   0x0010u   /* PS/2: odd parity failed */
#define ENF_DEC_FLAG_LONG     0x0020u   /* R605 D7: the duration SATURATED */
#define ENF_DEC_FLAG_SYNC     0x0040u   /* the clock was recovered, not read */
#define ENF_DEC_FLAG_RECON    0x0080u   /* the clock was DRAWN by the host */

/* R605 D6 - the bit cell as 16.16 fixed point. An integer count of
 * samples per bit is not a rounding nit: at 1 MS/s and 115200 baud the
 * true cell is 8.68 samples, the field holds 8, and by the stop bit the
 * sampling instant has walked 0.74 of a CELL. Bit 7 is then read three
 * quarters of a cell early and returns bit 6 whenever they differ. */
#define ENF_DEC_Q16            65536u
#define ENF_DEC_CELL_MIN_Q16  196608u   /* three samples a bit, exactly */

/* R656 - the UART vote span, the SAME law the PC has used since R105:
 * floor(samples_per_bit / 4) samples either side of the bit centre,
 * majority wins. Expressed on the 16.16 cell so the board and the PC
 * compute it from one number.
 *
 * The cap is a budget decision, not a signal one: a 2 MS/s capture of a
 * 9600-baud line has a 208-sample cell and would vote over 105 samples a
 * bit, which buys nothing a 32-sample window has not already bought and
 * costs the slot its run fast path. Where the cap bites, the two engines
 * no longer sample identically and ENF_DecodeVoteParity says so. */
#define ENF_DEC_VOTE_MAX          32u
#define ENF_DEC_VOTE_SPAN(cell)   ((uint8_t)(((cell) / 4u / ENF_DEC_Q16) > ENF_DEC_VOTE_MAX \
                                   ? ENF_DEC_VOTE_MAX \
                                   : ((cell) / 4u / ENF_DEC_Q16)))

/* R605 D8 - a configuration the board cannot run must be refused before
 * it starts, not discovered as dropped samples. One work unit is one
 * lane read plus the branch that follows it; the core affords
 * ENF_DEC_CORE_HZ / ENF_DEC_CYCLES_PER_WU of them a second. */
#define ENF_DEC_CORE_HZ     480000000u
#define ENF_DEC_CYCLES_PER_WU       6u

/* R656 (B13) - the budget, MEASURED instead of asserted.
 *
 * R605 charged a slot "lanes + 1 + timed" and nothing ever checked it.
 * tools/offload_parity benchmarks the real engine (min of 9 runs x 400
 * reps x 50,000 samples, frames held at zero so the number is the
 * per-sample scanning cost the formula claims to model):
 *
 *     protocol        formula   measured (SPI = 1.00)
 *     spi (clk+mosi)   1.00       1.00
 *     spi +miso +cs    1.67       1.09
 *     uart             1.00       0.94
 *     i2c              1.00       0.89
 *     parallel / 4     2.00       1.03
 *     parallel / 8     3.33       0.88      <- over-charged by 277%
 *     ps2              1.00       1.03
 *     i2s              1.33       0.90
 *     jtag             1.33       0.89
 *     manchester       1.00       0.85
 *     onewire          1.00       0.80
 *     nec              1.00       0.72
 *
 * The formula spans 3.3x; the engine spans 1.5x. The reason is in
 * lane_of(): every lane of a sample arrives in ONE 16-bit word, so a
 * lane is a shift and a mask on a register already in hand, not a read.
 * Charging per wire modelled hardware that does not exist, and the cost
 * was a REFUSAL - an 8-lane parallel capture was turned away as three
 * times too expensive by a board that runs it with room to spare.
 *
 * So the charge is flat, calibrated on the most expensive configuration
 * measured (spi+miso+cs at 1.09) and rounded up: nothing is
 * under-charged, and the worst over-charge falls from 277% to 85% (NEC,
 * the cheapest engine and never the one that saturates a budget).
 *
 * The absolute scale is unchanged and still checks out: 4 work units at
 * 6 cycles is 24 cycles a sample, and the desktop run lands at ~5.4 ns,
 * which on a ~3 GHz part is ~16 - the same order, leaning pessimistic,
 * which is the only safe direction for a refusal to lean. */
#define ENF_DEC_WU_PER_SLOT         4u
/* The UART vote window is the one piece of genuinely extra per-sample
 * work this engine does; measured at +0..14% of a slot, charged as one
 * unit rather than hidden. */
#define ENF_DEC_WU_VOTE             1u

/* A decoder slot as the host configures it. Lane numbers are LA lane
 * indices (D0..D6 on this board), never pin numbers. */
typedef struct {
    uint8_t  proto;          /* ENF_DEC_PROTO_* */
    uint8_t  slot;
    uint8_t  clk_lane;       /* SPI */
    uint8_t  data_lane;      /* SPI MOSI / UART RX */
    uint8_t  miso_lane;      /* SPI, 0xFF when unused */
    uint8_t  cs_lane;        /* SPI, 0xFF when unused */
    uint8_t  cpol;           /* SPI clock idle level */
    uint8_t  cpha;           /* SPI sampling edge */
    uint8_t  bits;           /* word width, 1..16 */
    uint8_t  msb_first;
    uint8_t  cs_active_high;
    uint32_t samples_per_bit;/* UART: the bit cell, in whole samples */
    /* R605: the same cell in 16.16. Non-zero wins; zero means "take
     * samples_per_bit", so every R604 configuration still means what it
     * meant. ENF_DecodeCellQ16 builds it exactly from rate and baud. */
    uint32_t cell_q16;
    uint8_t  base_lane;      /* PARALLEL: the lowest data lane */
    uint8_t  lanes;          /* PARALLEL: how many data lanes */
    uint8_t  ws_lane;        /* I2S word select */
    uint8_t  tms_lane;       /* JTAG */
    uint8_t  tdo_lane;       /* JTAG */
    /* MANCHESTER: 1 = IEEE 802.3, 0 = G.E. Thomas.
     * R661: IEEE 802.3 is 0 = HIGH-to-LOW at mid-bit, 1 = LOW-to-HIGH.
     * Thomas (1949) is the reverse. Both ends of this product had the
     * two names swapped until R661 adjudicated the archived vector's
     * complaint against the standard. */
    uint8_t  ieee;
    uint8_t  active_low;     /* NEC IR: the carrier burst pulls the line low */
    uint8_t  rising;         /* PARALLEL: latch on the rising strobe */
    /* R660: I2S frame format. 0 = left-justified (the MSB is valid on
     * the FIRST SCK rise after the WS change); 1 = Philips I2S, where
     * WS changes one clock BEFORE the MSB, so the first rise is a
     * delay slot and the MSB lands on the SECOND. The board shipped
     * left-justified only and the PC's I2sDecoder defaults to Philips,
     * so every word of a standard I2S stream came back shifted one bit
     * depending on where it was decoded. */
    uint8_t  i2s_philips;
    uint32_t reset_q16;      /* 1-WIRE: the reset threshold, in samples */
    /* R660 (B26) - THE IDLE TIMEOUT, in 16.16 samples. 0 = never.
     *
     * Every engine here is edge-driven, so a bus that stops mid-frame
     * leaves the slot holding half a word FOREVER: the three bits of a
     * truncated byte sit in the shift register until, minutes later,
     * the next burst arrives and the engine cheerfully completes the
     * word from bits that belong to a different transaction. The
     * frame is not just late - it is WRONG, and it is wrong in the way
     * that is hardest to see, because it looks like a normal byte.
     *
     * A real bus says so: I2C/SMBus has a 35 ms timeout, LIN has a
     * frame slot, UART has a break. This is that rule, expressed once
     * for the fleet: when a slot has been mid-frame and nothing has
     * moved for this long, the partial word is ABANDONED and counted,
     * never completed and never published. */
    uint32_t idle_q16;
} ENF_DecodeConfig;

typedef struct {
    uint64_t start;
    uint16_t duration;
    uint8_t  slot;
    uint8_t  kind;
    uint16_t value;
    uint16_t flags;
} ENF_DecodeFrame;

/* The running state of one slot. Zeroed by ENF_DecodeReset. */
typedef struct {
    ENF_DecodeConfig cfg;
    uint8_t  active;
    uint8_t  prev_clk;
    uint8_t  prev_data;
    uint8_t  prev_cs;
    uint8_t  have_prev;
    uint8_t  in_word;
    uint8_t  bit_count;
    uint8_t  i2s_skip;       /* R660: Philips one-clock delay slot pending */
    uint8_t  i2s_armed;      /* R660: a WS transition has been observed */
    uint16_t shift_mosi;
    uint16_t shift_miso;
    uint64_t word_start;
    /* UART */
    uint8_t  rx_state;       /* 0 idle, 1 in frame */
    uint32_t rx_at;          /* samples since the start bit */
    /* R606: rx_next went when R605 moved the walk to 16.16 (rx_next_q16).
     * C does not warn about a struct field nothing writes, so it sat here
     * looking like state while being permanently zero. The C# twin's
     * RxNext was the same field and DID warn (CS0649); both are gone. */
    uint8_t  rx_bits;
    uint16_t rx_value;
    uint64_t rx_start;
    uint32_t cell_q16;       /* R605: the RESOLVED bit cell, 16.16 */
    /* R656 bug fix (F-04): the walk is cumulative and unbounded within a
     * frame, so it must be 64-bit. At 48 MS/s / 4800 baud the cell is
     * 655,360,000 q16 units; after ten bits the walk passes 6.5e9 and a
     * uint32 wrapped mid-byte, producing corrupt bytes with no error
     * flag. 64-bit carries the common 48M/4800 and 10M/1200 cases. */
    uint64_t rx_at_q16;      /* R605: the exact walk, in 16.16 samples */
    uint64_t rx_next_q16;
    /* R656 - the UART vote. The PC has majority-voted every UART bit
     * since R105 (floor(spb/4) samples either side of the centre); the
     * board read ONE sample. Measured on the same waveform through
     * tools/offload_parity: flipping each of 330 samples in turn, the
     * two engines returned DIFFERENT bytes at 60 of them - 57 where only
     * the board was wrong - and the product had no way to say so. The
     * span is resolved once, at configure, and is zero when the cell is
     * too narrow to afford a vote (which is then DECLARED, not hidden).
     *
     * A streaming engine cannot look backwards, so the window is not
     * built from history: the accumulation OPENS vote_span samples before
     * the centre and the bit is decided when it CLOSES. Same window as
     * the PC's, no buffer. */
    uint8_t  vote_span;      /* samples either side of a bit centre */
    uint32_t rx_frame_end;   /* R656: samples from the start edge to the
                              * frame's nominal end - the stretch the PC
                              * skips, so the board must not re-arm in it */
    uint8_t  vote_open;      /* inside a vote window right now */
    uint8_t  vote_ones;      /* high samples counted in this window */
    uint8_t  vote_total;     /* samples counted in this window */
    uint64_t rx_stop_at;     /* the stop bit's CENTRE, for the duration */
    /* R605 - the shared state of the eight new engines. They are
     * mutually exclusive per slot, so one set of fields serves all of
     * them and the slot stays small enough for four of them in SRAM. */
    uint8_t  p_a;            /* previous level of the first lane  */
    uint8_t  p_b;            /* ...of the second                  */
    uint8_t  p_c;            /* ...of the third                   */
    uint8_t  started;        /* I2C: inside a transaction         */
    uint8_t  first_byte;     /* I2C: the next byte is the address */
    uint8_t  locked;         /* MANCHESTER: the mid-bit lock      */
    uint8_t  header;         /* NEC: the AGC lead-in was just seen*/
    uint8_t  after_reset;    /* 1-WIRE: the presence window       */
    uint64_t reset_at;       /* F-19: when the reset pulse's rising edge was */
    uint64_t high_run;       /* F-19: samples the bus has sat HIGH since   */
    uint8_t  chan;           /* I2S: the channel being shifted    */
    uint8_t  pend_flags;     /* PS/2: the parity verdict          */
    uint16_t shift_b;        /* the second direction (TDO)        */
    uint64_t edge_at;        /* the last transition, absolute     */
    uint16_t last_word;      /* R660: for the edge census         */
    uint8_t  seen_word;      /* R660: last_word is meaningful     */
    uint64_t idle_from;      /* R660: when this slot last moved   */
    uint16_t lane_mask;      /* F-17: the lane mask from configure */
    uint64_t mid_at;         /* MANCHESTER: the last MID-BIT only */
    /* R662 (B-3) - I2C: THE CLOCK TELLS YOU WHAT A CONDITION IS.
     * START/STOP is "SDA moved while the clock was PAUSED". The engine
     * used to read that as "SDA moved while SCL happened to be high",
     * which is also true of every data bit that settles one sample
     * after the clock rises - and at a marginal sample rate that is
     * most of them. The clock's own high phase supplies the scale:
     * a data change lands at the START of a high phase, a condition
     * lands half a phase in. Measured, not assumed. */
    uint16_t scl_run;        /* consecutive SCL-high samples so far   */
    uint16_t scl_hi_len;     /* the last COMPLETED high phase length  */
    uint8_t  bit_pend;       /* a bit is settling in this high phase  */
    uint8_t  bit_val;        /* its level as last seen (the settled)  */
} ENF_DecodeSlot;

/* ---- R660 (B-8, B25): WHAT THE HARDWARE DECODER ACTUALLY DID -------
 * The board reported frames and a dropped-sample census and nothing
 * else, so "the bus is quiet" and "my slot is misconfigured and has
 * been throwing away every byte" produced the same reading: zero
 * frames. These are per-slot and monotonic, they cost one increment on
 * a path that already branches, and they are the only way the host can
 * tell a silent bus from a broken decode. */
typedef struct {
    uint32_t frames;         /* published, whatever the kind */
    uint32_t errors;         /* carried FRAMING | PARITY | NACK | OVERRUN */
    uint32_t timeouts;       /* partial words abandoned by idle_q16 */
    uint32_t edges;          /* transitions the slot's engine acted on */
} ENF_DecodeSlotStats;

typedef struct {
    ENF_DecodeSlot slots[ENF_DEC_SLOTS];
    ENF_DecodeSlotStats stats[ENF_DEC_SLOTS];
    uint64_t index;          /* the absolute sample index fed so far */
    /* R662 (B-3): how many samples the CURRENT step stands for. One for
     * ENF_DecodeFeed, the run length for ENF_DecodeFeedRun. An engine
     * that measures TIME (I2C's clock-pause margin) has to advance by
     * the run, not by one, or the fast path and the slow path disagree
     * - which is exactly what the R605 run-equivalence test caught the
     * moment the I2C margin was added. */
    uint32_t step_run;
    uint64_t last_emit;      /* the start of the previous frame */
    uint8_t  last_slot;
    uint8_t  last_kind;
    uint8_t  have_last;
    uint32_t frames;
    uint32_t dropped;         /* cumulative - the census number */
    uint8_t  overrun_pending; /* a discontinuity the next frame must announce */
} ENF_DecodeCtx;

void     ENF_DecodeReset(ENF_DecodeCtx *ctx);
void     ENF_DecodeNotifyGap(ENF_DecodeCtx *ctx, uint32_t dropped_samples);
uint8_t  ENF_DecodeConfigure(ENF_DecodeCtx *ctx, const ENF_DecodeConfig *cfg);
/* Feed ONE sample word. Emits at most one frame per slot into `out`;
 * returns how many frames were written. */
uint8_t  ENF_DecodeFeed(ENF_DecodeCtx *ctx, uint16_t word,
                        ENF_DecodeFrame *out, uint8_t cap);
/* Encode a frame onto the wire, choosing COMPACT when it can tell the
 * whole truth. Returns the bytes written (2 or 16), 0 on refusal. */
uint8_t  ENF_DecodeEncodeFrame(ENF_DecodeCtx *ctx, const ENF_DecodeFrame *f,
                               uint8_t *out, uint8_t cap);
/* The bytes/second a decoded bus costs, for the host's honest readout. */
uint32_t ENF_DecodeWireCost(uint32_t frames_per_sec, uint8_t compactable);

/* ---- R605 -------------------------------------------------------------
 * Feed ONE word that held for `run` consecutive samples. This is the
 * shape the LA's RLE stage already produces, and it is the whole
 * performance story of the round: an edge-driven engine does its work
 * once and then steps the clock, instead of doing it `run` times.
 *
 * THE CONTRACT, and the only reason this is safe: the frames this
 * writes are byte-for-byte the frames `run` calls to ENF_DecodeFeed
 * would write - same values, same absolute indices, same flags. A run
 * of 0 emits nothing and does not move the clock. */
uint8_t  ENF_DecodeFeedRun(ENF_DecodeCtx *ctx, uint16_t word, uint32_t run,
                           ENF_DecodeFrame *out, uint8_t cap);
/* ---- R660 (B-8, B25) --------------------------------------------------
 * The per-slot census. Returns ENF_ST_PARAM for a slot that is not
 * armed, so an empty reading can never be mistaken for a quiet bus. */
uint8_t  ENF_DecodeGetStats(const ENF_DecodeCtx *ctx, uint8_t slot,
                            ENF_DecodeSlotStats *out);
/* Clear one slot's counters without disturbing its decode state. */
uint8_t  ENF_DecodeClearStats(ENF_DecodeCtx *ctx, uint8_t slot);

/* ---- R660 (B-8, B25): WHICH PROTOCOL IS THIS? -------------------------
 * Scores a captured window against the protocols the board can decode
 * and returns the best candidate, or ENF_DEC_PROTO_NONE when nothing
 * fits well enough to be worth saying. This answers the question the
 * operator actually has - "what am I looking at?" - which until now
 * could only be answered by guessing a protocol, arming it, and seeing
 * whether the output looked like anything.
 *
 * It is deliberately a SUGGESTION: it fills in the lanes and the cell
 * it believes, and `confidence` says how strongly (0..100). A caller
 * must still arm the slot. Nothing in the decode path depends on it,
 * so a wrong guess costs a wasted arm and never a wrong byte. */
typedef struct {
    uint8_t  proto;
    uint8_t  clk_lane;
    uint8_t  data_lane;
    uint8_t  confidence;     /* 0..100 */
    uint32_t cell_q16;       /* the bit cell it believes, 0 when n/a */
} ENF_DecodeGuess;

/* `words` is a window of raw lane words, `count` how many. Returns the
 * number of candidates written to `out` (best first), at most `cap`. */
uint8_t  ENF_DecodeDetect(const uint16_t *words, uint32_t count,
                          uint16_t lane_mask, ENF_DecodeGuess *out,
                          uint8_t cap);

/* The exact bit cell in 16.16 samples, rounded to nearest. */
uint32_t ENF_DecodeCellQ16(uint32_t rate_hz, uint32_t baud);
/* What one armed slot costs per sample, in work units (D8). */
uint8_t  ENF_DecodeWorkUnits(const ENF_DecodeConfig *cfg);
/* The work units the core affords per sample at this capture rate,
 * scaled by ENF_DEC_Q16 so the caller never needs floating point. */
uint32_t ENF_DecodeBudgetQ16(uint32_t rate_hz);
/* ENF_ST_OK when everything armed in `ctx` can really run at `rate_hz`;
 * ENF_ST_ORDER when it cannot. The host is told BEFORE the capture
 * starts, instead of being handed a stream with holes in it. */
uint8_t  ENF_DecodeCheckBudget(const ENF_DecodeCtx *ctx, uint32_t rate_hz,
                               uint32_t mean_run, uint32_t *out_need_q16);
/* The caps word this flash advertises: bit N set means protocol N runs
 * on the board. Bit 0 is never set. */
uint16_t ENF_DecodeCaps(void);

/* R656 - the vote span this slot resolved, so the host can state the
 * board's sampling law instead of assuming it. 0 = single sample. */
uint8_t  ENF_DecodeVoteSpan(const ENF_DecodeCtx *ctx, uint8_t slot);

/* R656 - does this slot sample the SAME WAY the PC decoder does? The
 * honest answer is per-slot and per-rate, not a product-wide boast:
 * returns 1 when the board's vote window equals the PC's, 0 when the
 * cap or a narrow cell leaves them different. The UI prints the reason
 * rather than claiming an equality it does not have. */
uint8_t  ENF_DecodeVoteParity(const ENF_DecodeCtx *ctx, uint8_t slot);

/* ------------------------------------------------------------------
 * R606 - the decode READ envelope (CmdDecodeRead = 0x26).
 *
 * ENF_DecodeEncodeFrame writes 16 bytes or 2, and NOTHING in those
 * bytes says which it wrote. That was invisible for as long as nobody
 * read the stream back; it stops being invisible the moment the host
 * has to parse a reply. The frame encoder is unchanged - 435 checks
 * and the C# twin rest on its exact bytes - so the framing goes in the
 * REPLY, where it belongs, and costs ONE BIT a frame:
 *
 *   off 0  dropped      u32 LE   frames decoded and thrown away
 *   off 4  count        u16 LE   frames in this reply
 *   off 6  payload      u16 LE   bytes after the bitmap
 *   off 8  bitmap       ceil(count/8) B, bit i set = frame i is FULL
 *   off 8+bm            the frames, byte for byte as the encoder wrote
 *
 * Bit SET means FULL on purpose: frame 0 can never be compact, so bit 0
 * is always 1 and a zeroed buffer is rejected instead of being read as
 * a valid all-compact reply.
 *
 * Returns the number of frames actually placed, which may be fewer than
 * `count` when `cap` runs out - the host then asks again. *out_used
 * receives the bytes written. The ctx is left describing exactly the
 * frames that WERE placed, so the next reply's deltas stay correct. */
uint16_t ENF_DecodeBuildReply(ENF_DecodeCtx *ctx, const ENF_DecodeFrame *frames,
                              uint16_t count, uint32_t dropped,
                              uint8_t *out, uint16_t cap, uint16_t *out_used);

uint32_t ENF_LogicCompact(const uint16_t *words, uint32_t count,
                          uint16_t *out_index, uint16_t *out_word,
                          uint32_t cap_pairs, uint32_t *out_count,
                          uint32_t *compacted);
uint32_t ENF_LogicCompactMasked(const uint16_t *words, uint32_t count,
                                uint16_t lane_mask,
                                uint16_t *out_index, uint16_t *out_word,
                                uint32_t cap_pairs, uint32_t *out_count,
                                uint32_t *compacted);
uint16_t ENF_LogicBlock(uint16_t seq, uint8_t flags, uint32_t first, uint32_t samples,
                        uint32_t rate, const uint16_t *index, const uint16_t *word,
                        uint16_t pairs, uint8_t *out, uint16_t cap);
/* R656 - the same search, with the question stated. entry = 0 finds the
 * first sample where the pattern IS true (what the board has always
 * done); entry = 1 finds the first sample where the bus ENTERS it (what
 * the PC's BusPatternTrigger has always done). One law, two questions,
 * and the caller has to say which one it is asking. */
int      ENF_LogicFindPattern(const uint16_t *words, uint32_t count, uint16_t mask,
                              uint16_t value, uint8_t entry, uint32_t pre,
                              uint32_t *start);

int      ENF_LogicFindTrigger(const uint16_t *words, uint32_t count, uint16_t mask,
                              uint16_t value, uint32_t pre, uint32_t *start);
/* R161: the group laws — ONE home for the lane count and the packing, so
 * the port, the host and the mirror cannot disagree about which bit is
 * which pin. */
uint8_t  ENF_LogicGroupValid(uint16_t groups);
uint8_t  ENF_LogicGroupLanes(uint16_t groups);
uint16_t ENF_LogicPackWord(uint16_t port_h, uint16_t port_d, uint16_t groups);
/* R716 (v2-1 5.3, Fix D): the Port-H BYTE-mode packing law, inline.
 *
 * Byte mode DMAs GPIOH->IDR[15:8] as one byte, so the 16-bit IDR word this
 * board ever sees is `b << 8`. Specialising ENF_LogicPackWord for that shape
 * lets the copy loop fold the pack into a register shuffle and read the ring
 * four samples per bus access instead of one.
 *
 * It is here, beside ENF_LogicPackWord, because it is the SAME law and the
 * two must never drift: with port_h = b << 8 and GROUP_H set,
 *     h_low  = (port_h >> 8) & 0x03        = b & 0x03
 *     h_high = ((port_h >> 11) & 0x1F) << 2 = ((b >> 3) & 0x1F) << 2
 * The port battery proves the identity for all 256 bytes rather than
 * asserting it in prose. */
static inline uint16_t ENF_LogicPackH8(uint8_t b)
{
    return (uint16_t)(((uint16_t)b & 0x0003u)
                    | (uint16_t)((((uint16_t)b >> 3) & 0x001Fu) << 2));
}
/* R163: the depth this build can actually hold for a group mask. Asks the
 * port's own capacity hook; falls back to the portable ceiling when the port
 * has none. The host reads the SAME number back in the SET_LOGIC echo — the
 * board's budget is never guessed on the PC side (his linker overflow: two
 * 128 KB buffers in .bss blew RAM_D1 by 129,376 bytes). */
uint32_t ENF_LogicDepthMax(const ENF_Device *dev, uint16_t groups);

/* R617 -- THE ONE NUMBER THAT SAYS WHETHER THE BOARD WAS STARVED.
 * ENF_Poll runs from the Cube while(1); its rate is emergent, so a stall
 * anywhere in that loop stops the logic drain. The raw ring tolerates
 * (depth - 256) / rate seconds of no drain before it must discard the
 * whole ambiguous span -- 32.6 ms at 2 MS/s, 13.1 ms at 5 MS/s and
 * 6.5 ms at 10 MS/s for a 65536-sample ring. Measuring the worst gap
 * turns "the decode is bad" into a number next to that budget. */
uint32_t ENF_LogicPollGapMaxUs(const ENF_Device *dev);
void     ENF_LogicPollGapReset(ENF_Device *dev);

/* Optional, versioned START failure evidence. Values are source-defined,
 * not guesses from ERR_PARAM. engine = 1..3 or 0 when no engine was
 * selected; hal_status = 0..3 when a HAL call returned, otherwise 0xFF;
 * actual_res/expected_res = 0xFFFFFFFF when no RES readback occurred. */
#define ENF_ADC_START_RATE             1u
#define ENF_ADC_START_RESOLUTION       2u
#define ENF_ADC_START_RATE_WINDOW      3u
#define ENF_ADC_START_SAMPLE_TIME      4u
#define ENF_ADC_START_DMA_INIT         5u
#define ENF_ADC_START_ADC_INIT         6u
#define ENF_ADC_START_RES_READBACK     7u
#define ENF_ADC_START_CHANNEL          8u
#define ENF_ADC_START_CALIBRATION      9u
#define ENF_ADC_START_TIMER_INIT      10u
#define ENF_ADC_START_TIMER_CONFIG    11u
#define ENF_ADC_START_ADC_DMA         12u
#define ENF_ADC_START_TIMER_START     13u
#define ENF_ADC_START_SHARED_START    14u

typedef struct ENF_AdcStartFault {
    uint8_t stage, engine, resolution, hal_status;
    uint32_t revision, actual_res, expected_res;
} ENF_AdcStartFault;

/* ---- A-FW-09 (R661): EVERY START REFUSAL EXPLAINS ITSELF -------------
 * The stages above describe the ONE refusal that reaches silicon: the
 * port's engine_start said no. START has ten other ways to refuse, and
 * until R661 every one of them returned a bare status byte. Five of
 * them return ERR_PARAM, so a host that got ERR_PARAM could not tell a
 * bad packed-RAW resolution from an oversized K from an empty channel
 * mask - it had to guess, and the row said so: "the host explains SOME
 * refusals".
 *
 * These are the other ten, reported in the SAME additive body with
 * version 2. They occupy 0x80.. so that even a reader which ignores the
 * version byte cannot confuse a library substage with an ADC stage.
 * hal_status is 0xFF throughout: no HAL call was made, because none of
 * these refusals ever reached the hardware. */
#define ENF_START_SUB_BAD_LEN         0x81u  /* payload is neither 0 nor 4 */
#define ENF_START_SUB_PACKED_MAGIC    0x82u  /* the 'PK' magic is wrong */
#define ENF_START_SUB_NO_CONFIG       0x83u  /* the config-first law */
#define ENF_START_SUB_BUSY_FREEZE     0x84u  /* an engine fault is latched */
#define ENF_START_SUB_BUSY_QUIESCE    0x85u  /* outputs are quiesced */
#define ENF_START_SUB_BUSY_MAXPERF    0x86u  /* Max-Performance mode holds it */
#define ENF_START_SUB_ALREADY         0x87u  /* already streaming */
#define ENF_START_SUB_PORT_PAIRING    0x88u  /* wide callbacks half-supplied */
#define ENF_START_SUB_PACKED_FORMAT   0x89u  /* packed RAW vs transfer/res */
#define ENF_START_SUB_PACKED_UNAVAIL  0x8Au  /* the port cannot pack */
#define ENF_START_SUB_K_TOO_BIG       0x8Bu  /* one window exceeds the budget */
#define ENF_START_SUB_EMPTY_MASK      0x8Cu  /* no channel selected */
#define ENF_START_SUB_LINK_BUDGET     0x8Du  /* B3: the aggregate exceeds the link */

/* ---- B3 (R661): THE AGGREGATE FORMULA, MEASURED ----------------------
 * The package shipped an ESTIMATE: "100BASE-TX sustains ~80 Mbit/s of
 * design budget, so RAW 16-bit fits ~5 MS/s" (R242). That number was
 * never confirmed against what this firmware actually puts on the wire,
 * and the row said so: an estimate is not a measured capacity.
 *
 * It is measured now. Every datagram costs a 28-byte ENFS header
 * (12-byte base + 8-byte timestamp + 8-byte sample index) plus three
 * bytes of chunk header PER ACTIVE CHANNEL, and carries whole samples
 * only, so the real ENFS cost of a session is
 *
 *     bytes = D * (28 + 3*C) + grid * C * window_bytes / window_grid
 *
 * where D is the datagram count implied by how many grid samples fit in
 * one datagram. ENF_StreamWireBytes() computes exactly that, and
 * r661_b3_aggregate_bench() asserts it against the bytes the packer
 * really emits for every transfer mode and channel count - not within a
 * tolerance, byte for byte.
 *
 * The overhead is NOT negligible and it is NOT constant: it grows with
 * the channel count, because each extra channel adds its own chunk
 * header to every datagram. At 3 channels of RAW it is 2.1%, which is
 * the difference between fitting a rate and dropping it. */
#define ENF_LINK_BUDGET_BPS   10000000u   /* 80 Mbit/s of 100BASE-TX, /8 */
#define ENF_ACQ_MODE0_CAP_HZ  24000000u   /* config ladder ceiling (240M/10); START checks real ADC/link */

uint32_t ENF_StreamGridPerDatagram(uint8_t nch, uint8_t transfer, uint16_t k);
uint64_t ENF_StreamWireBytes(uint8_t nch, uint8_t transfer, uint16_t k,
                             uint64_t grid);
uint64_t ENF_StreamAggregateBps(uint8_t nch, uint8_t transfer, uint16_t k,
                                uint32_t rate_hz);
uint32_t ENF_StreamGridPerDatagramEx(uint8_t nch, uint8_t transfer, uint16_t k,
                                     uint8_t resolution);
uint64_t ENF_StreamWireBytesEx(uint8_t nch, uint8_t transfer, uint16_t k,
                               uint8_t resolution, uint64_t grid);
uint64_t ENF_StreamAggregateBpsEx(uint8_t nch, uint8_t transfer, uint16_t k,
                                  uint8_t resolution, uint32_t rate_hz);
uint64_t ENF_StreamPackedAggregateBps(uint8_t nch, uint8_t bits,
                                      uint32_t rate_hz);

typedef struct ENF_Port {
    void *ctx;
    /* Send one ENFS packet on the selected stream path (device -> host).
     * UDP sends it as one datagram; TCP adds the length prefix in the port.
     * Returns 0 when accepted by the adapter, nonzero on failure (counted
     * as drops). */
    int  (*stream_send)(void *ctx, const uint8_t *dgram, uint16_t len);
    /* Optional: redirect the UDP destination (SET_NET). NULL = fixed. */
    void (*set_dest)(void *ctx, uint32_t ip_be, uint16_t port);
    /* Read up to cap received UART bytes (the command plane, PC -> device
     * only; there is NO transmit on this plane). Returns bytes read. */
    uint16_t (*uart_rx)(void *ctx, uint8_t *buf, uint16_t cap);
    /* Monotonic microseconds since boot. */
    uint64_t (*now_us)(void *ctx);
    /* ---- P1f (R250): the ADC engines — optional; engine_status == NULL
     * means the P0 pattern source drives the session. The engine OWNS
     * production: engine_status returns the absolute GRID samples written
     * since the session START (the DMA write cursor W = min over the
     * engines — the slowest paces; one grid unit = one sample per active
     * channel) and through *lost the grid samples the pack cursor never
     * consumed before the fastest ring lapped (each counted exactly once).
     * engine_start may reject (the rate window — the 16-bit ARR floor
     * below ~3.7 kHz and the kernel ceiling above 2 MS/s are real
     * silicon, not wishes) and START then answers ERR_PARAM. The session
     * mask may be any subset of 0x07 (bits 0/1/2 = CH1/CH2/CH3, one ADC
     * per channel); engine_sample(ch, n) feeds the SAME sample_fn hook
     * the packer already pulls — no protocol byte changes (HARDWARE_EPOCH:
     * "the ADC lands in P1 behind the same sample_fn port"). */
    /* R264: the resolution rides engine_start — the ENF board's ADCs are
     * commanded at 8/10/12/14/16 bits (the H7's native set; anything else
     * is refused with -1 and START answers ERR_PARAM). The engines convert
     * at the native resolution and the sample hook normalizes the code
     * into the 16-bit container, so the wire's volts law never changes. */
    /* R278: the sampling time rides engine_start too - tenths of an
     * ADC-clock cycle, one of the H7 ladder's eight rungs (AN2834 Table
     * 2). The engine arms the ADC's real SMPR field with it and may
     * reject the (rate, sampling, resolution) COMBINATION: a paced rate
     * above kernel/(smp + N/2 + 0.5) would ask for a conversion while
     * the previous one still runs (AN5354's conversion law) - the
     * ceiling is real silicon, and START answers ERR_PARAM. */
    int      (*engine_start)(void *ctx, uint32_t rate_hz, uint8_t resolution,
                             uint16_t sample_time_x10);  /* 0 ok, -1 no */
    void     (*engine_stop)(void *ctx);
    uint32_t (*engine_status)(void *ctx, uint32_t read_pos, uint32_t *lost);
    int16_t  (*engine_sample)(uint8_t ch, uint32_t n, uint8_t resolution);
    /* R280: the on-board FFT engine's poll hook — OPTIONAL (NULL = no
     * hardware FFT; the config command still answers, the analyzer's
     * checkbox reports the honest state). The STM32 port wires it to
     * ENF_FftEngineTick (enf_fft_engine.c, the FFTA glue); ENF_Poll calls
     * it inside the streaming block. The engine reads dev->fft + the
     * device's own sample_fn — no extra port surface. */
    void     (*fft_poll)(void *ctx, ENF_Device *dev);
    /* R282m: the AWG engine — the port programs its timer + DMA + the DAC
     * channel from the COMPLETED table (the codes, the length and the
     * host's clock integers). OPTIONAL (NULL = no engine on this build;
     * SET_DAC then answers ST_PARAM honestly instead of pretending).
     * Returns 0 ok, -1 refused (the port's own spec/conflict guards). */
    int      (*dac_apply)(void *ctx, uint8_t channel, const uint16_t *codes,
                          uint16_t points, uint16_t psc, uint16_t arr);
    int      (*dac_stop)(void *ctx, uint8_t channel);
    /* R118: restart every RUNNING AWG channel from sample 0 at one
     * instant (the shared phase origin). OPTIONAL (NULL = the SYNC
     * frame answers ST_PARAM honestly). Returns the bitmask of the
     * channels restarted (>= 0; 0 = nothing was playing) or -1 on a
     * hardware refusal. Appended LAST: every positional ENF_Port
     * initializer in the tree stays valid (the rest reads NULL). */
    int      (*dac_sync_all)(void *ctx);
    /* R148: the PWM output engine — the port programs its timer (PSC/
     * ARR/CCR + BDTR on advanced timers) and starts the ONE descriptor
     * output (the main pin via PWM_Start, an N pin via PWMN_Start — the
     * port's board table knows which). OPTIONAL (NULL = no engine on
     * this build; SET_PWM answers ST_PARAM honestly). 0 ok, -1 refused.
     * Appended LAST (the R118 law): every positional ENF_Port
     * initializer in the tree stays valid. */
    int      (*pwm_apply)(void *ctx, uint8_t output, uint16_t psc,
                          uint32_t arr, uint32_t ccr, uint8_t dtg,
                          uint8_t invert);
    int      (*pwm_stop)(void *ctx, uint8_t output);
    /* R151: the pattern engine — the port programs its timer + update-
     * DMA from the COMPLETED CCR table (points >= 1; points == 1 may
     * degenerate to a static apply). pwm_pattern_stop halts a pattern
     * and parks the output by the pwm_stop law. OPTIONAL (NULL = no
     * pattern engine on this build; SET_PWM_PATTERN answers ST_PARAM
     * honestly). 0 ok, -1 refused. Appended LAST (the R118 law). */
    int      (*pwm_pattern_apply)(void *ctx, uint8_t output,
                          const uint32_t *table, uint16_t points,
                          uint16_t psc, uint32_t arr, uint8_t dtg,
                          uint8_t invert);
    int      (*pwm_pattern_stop)(void *ctx, uint8_t output);
    /* R160: the LOGIC CAPTURE engine. Optional (NULL = no logic engine on
     * this build; SET_LOGIC/ARM answer ST_UNSUPPORTED honestly and the PC
     * keeps its synthetic sources, saying so). The port starts a timer at
     * rate_hz whose update DMA moves GPIOx->IDR into a depth-sample buffer;
     * logic_read() hands back [from, from+cap). 0 ok, -1 refused (its own
     * silicon limits). Appended LAST (the R118 law): every positional
     * ENF_Port initializer in the tree stays valid. */
    int      (*logic_start)(void *ctx, uint32_t rate_hz, uint32_t depth,
                            uint16_t trigger_mask, uint16_t trigger_value,
                            uint16_t pre_samples, uint16_t groups);
    void     (*logic_stop)(void *ctx);
    uint16_t (*logic_read)(void *ctx, uint32_t from, uint16_t *out, uint16_t cap);
    /* R163: how many samples THIS port can hold for a group mask (0 = the
     * portable ceiling applies). Optional; appended LAST (the R118 law). */
    uint32_t (*logic_capacity)(void *ctx, uint16_t groups);
    /* R174.12: optional hardware Max-Performance quiesce hook (stops board-level
     * background DMA engines such as boot DAC test tones when enable != 0). */
    void     (*logic_maxperf)(void *ctx, uint8_t enable);
    /* R184: optional silicon VREFINT (1.212 V @ 0x1FF1E860) rail measurement
     * hook returning VDDA in microvolts (0 = unavailable/unmeasured). Appended
     * LAST (the R118 law) so every positional ENF_Port initializer stays valid. */
    uint32_t (*vref_measure_uv)(void *ctx);
    /* R185: optional ADC timer pacing selector (shared_tim6 != 0 -> synchronous
     * TIM6_TRGO across ADC1+ADC2+ADC3, freeing TIM8 & TIM3; 0 -> independent
     * TIM6/TIM8/TIM3 per ADC). Appended LAST (the R118 law). */
    void     (*engine_set_pacing)(void *ctx, uint8_t shared_tim6);
    /* R185: optional continuous circular-DMA Logic Analyzer Live streaming
     * hooks (DMA_CIRCULAR without stopping TIM4 between reads). Appended LAST. */
    int      (*logic_stream_start)(void *ctx, uint32_t rate_hz, uint32_t depth,
                                   uint16_t groups);
    uint16_t (*logic_stream_read)(void *ctx, uint16_t *out, uint16_t cap,
                                  uint32_t *dropped_out);
    void     (*logic_stream_consume)(void *ctx, uint16_t count);
    /* R186: optional Double-Buffer DMA -> SDRAM RLE staging queue hooks for
     * autonomous ENF stream push (ENF_EV_LOGIC_STREAM = 0x06). UDP remains
     * the default; TCP carries the same packet with record framing.
     * peek_rle drains completed DMA banks into the SDRAM RLE ring and peeks
     * up to max_pairs without consuming; commit_rle advances the queue tail
     * only after stream_send accepts the packet. Appended LAST (the R118 law). */
    uint16_t (*logic_stream_peek_rle)(void *ctx, uint16_t *out_index,
                                      uint16_t *out_word, uint16_t max_pairs,
                                      uint32_t *out_samples,
                                      uint32_t *out_dropped);
    void     (*logic_stream_commit_rle)(void *ctx, uint32_t samples);
    /* R189: active LA lane bitmask applied before firmware RLE run comparison
     * so toggling/noisy disabled channels never fracture RLE runs on SDRAM/wire.
     * Appended LAST (the R118 law). */
    void     (*logic_set_lane_mask)(void *ctx, uint16_t lane_mask);
    /* R189: hardware finite-repeat (DMA_NORMAL 1x/Nx or 0=DMA_CIRCULAR) +
     * optional held-start multi-timer sync for 2-wire/3-wire protocol encoders.
     * Appended LAST (the R118 law). */
    int      (*pwm_pattern_apply_ex)(void *ctx, uint8_t output,
                                     const uint32_t *table, uint16_t points,
                                     uint16_t psc, uint32_t arr, uint8_t dtg,
                                     uint8_t invert, uint16_t repeat_count,
                                     uint8_t hold_start);
    uint8_t  (*pwm_pattern_sync_start)(void *ctx, uint8_t output_mask);
    uint8_t  (*pwm_pattern_is_running)(void *ctx, uint8_t output);
    /* Optional physical LA profile. NULL keeps the portable legacy protocol
     * behaviour. If provided, unsupported groups/trigger/lane bits are
     * rejected at SET_LOGIC before a hardware ARM. */
    uint16_t (*logic_supported_groups)(void *ctx);
    uint16_t (*logic_supported_lanes)(void *ctx);
    /* Optional evidence after engine_start returned nonzero; 1 = a valid
     * fault, 0 = unavailable. Old/other ports leave this NULL. */
    int (*engine_start_fault)(void *ctx, ENF_AdcStartFault *out);
    /* Optional long-session engine interface, appended for source-compatible
     * positional initializers. The same owner/thread that calls ENF_Poll
     * alone updates and reads the 64-bit cursor: it is NOT IRQ-atomic on a
     * 32-bit MCU. Status returns the common produced grid and the oldest
     * overwritten grid count against read_pos, both since this START.
     * A legacy u32 status remains supported, but cannot prove long-session
     * loss accounting across wrap. A sample64 hook is optional; otherwise
     * sample_fn receives the low 32 bits (valid for the STM32's power-of-two
     * rings and the P0 pattern, not for arbitrary modulo ring sizes). */
    /* ---- A-FW-02 (R661): THE RING CONTRACT ---------------------------
     * The row asked for a contract and a bench for the ring and for
     * multiple laps. This is the contract; the bench is
     * r661_ring_lap_bench() in tests/test_host.c, which drives forty
     * laps of an 8192-unit ring with the producer deliberately
     * outrunning the drain.
     *
     * THE ARRANGEMENT. The ADC writes into a double-buffered (DBM) DMA
     * region; each transfer-complete interrupt retires one half. The
     * port, not this library, owns that silicon: the library never sees
     * a half, a lap, or an IRQ. It sees one number.
     *
     * WHAT engine_status64 MUST MEAN. W is the ABSOLUTE count of grid
     * samples written since this session's START - one grid unit is one
     * sample per active channel - and it is MONOTONE. It is not a ring
     * offset and it is not reduced modulo the depth: the whole point of
     * the wide callback is that a lap is a number that keeps going up,
     * so "advanced by 100" can never be confused with "advanced by
     * 2^32 + 100". With three engines running, W is the MINIMUM over
     * them, because the slowest channel paces the common grid; a faster
     * channel that has lapped further is reported on a later poll, not
     * guessed at now.
     *
     * WHAT *lost MUST MEAN. The grid samples the pack cursor will never
     * see because the DMA overwrote them before the main loop drained
     * them. It is reported EXACTLY ONCE, at the poll that discovers it,
     * and it is cleared by the act of reporting. A port that keeps
     * returning the same loss double-counts; a port that forgets it
     * under-counts. Both show up as a broken accounting identity.
     *
     * THE IDENTITY THE LIBRARY GUARANTEES IN RETURN.
     *
     *     pack_pos == sent + dropped        at every poll, exactly
     *
     * Everything the pack cursor has passed was either sent or
     * overwritten; there is no third outcome and no rounding. Samples
     * between pack_pos and produced are PENDING, which is a healthy
     * backlog and not a loss. A refused datagram commits nothing: the
     * cursor stays put and the span is retried, so backpressure never
     * becomes silent loss (R659).
     *
     * WHY THE LEGACY 32-BIT PATH CANNOT PROVE THIS. engine_status
     * returns a u32 that the library must unwrap by assuming any
     * forward movement smaller than half the domain is real. That
     * assumption is unfalsifiable from inside: a genuine 2^31 + k
     * advance and a wrapped k advance are the same bits. The legacy
     * path is therefore kept working but is NOT the subject of the lap
     * bench, and ports that can count wide must. */
    uint64_t (*engine_status64)(void *ctx, uint64_t read_pos, uint64_t *lost);
    int16_t  (*engine_sample64)(uint8_t ch, uint64_t n, uint8_t resolution);
    /* Optional STOP/MAXPERF hook. Stop pacing and DMA, then publish the
     * observed common prefix and already-observed overwrite against read_pos.
     * 0 = the observed snapshot may be read via the normal sample hook;
     * nonzero = hardware quiescence/data are UNKNOWN. On failure the portable
     * session refuses STOP/START/MAXPERF until device reinitialization; it
     * must not read the alleged frozen buffer or return successful finals.
     * A successful snapshot does not account for conversions after NDTR or
     * for an entire unseen DMA lap. Only paired with engine_status64. */
    int      (*engine_freeze64)(void *ctx, uint64_t read_pos,
                                uint64_t *observed_w, uint64_t *lost);
    /* R688 (LA audit C-4): how many LA samples are still sitting in the RLE
     * staging queue, unsent, right now -- the sum of the queued run lengths
     * plus any pending gap, in SAMPLES, not queue entries.
     *
     * ENF_LogicStop tears the queue down. Whatever is in it at that moment
     * was captured, encoded, and then abandoned because the link would not
     * take it in time. It was never "dropped" on the board, so no gap marker
     * was ever emitted for it, so the host's loss figure read ZERO while the
     * capture was missing its tail (measured: 47 256 samples at 3 MS/s over a
     * 100 Mbit link, reported as 0 loss). This hook is what lets the stop
     * path turn that silence into one honest loss-only datagram.
     *
     * Optional: NULL means the port cannot say, and the stop path reports
     * nothing rather than guessing. Appended LAST (the R118 law). */
    uint32_t (*logic_stream_queued)(void *ctx);

    /* R694 (LA audit M-3): halt the capture but leave the ring readable,
     * so the stop path can collect the samples the streaming hold-back
     * was still hiding.
     *
     * Above 2 MS/s the port keeps the newest 16 samples out of every read
     * because the DMA FIFO may not have flushed them to memory yet. That
     * is correct while a writer exists. Nothing ever undid it, so every
     * capture above 2 MS/s ended 16 samples short -- deterministically,
     * and reported as a perfect capture, because those samples were never
     * dropped, merely never collected.
     *
     * A port implementing this must stop the DMA, make the final write
     * position readable, and release its hold-back, WITHOUT tearing the
     * ring down -- logic_stop still does that afterwards.
     *
     * Optional: NULL means the port cannot quiesce, and the stop path
     * behaves exactly as it did before. Appended LAST (the R118 law). */
    void     (*logic_quiesce)(void *ctx);
    /* Channel-selective ADC arming mask (bits 0..2 = CH1..CH3).
     * Optional: when non-NULL, ENF_Ctl sets the active channel mask
     * immediately before engine_start so unchecked channels and CH3 (off
     * by default) are never calibrated, armed, or DMA-polled. Appended
     * LAST (the R118 law). */
    void     (*engine_set_channels)(void *ctx, uint8_t channel_mask);
    /* Optional block fast-path for RAW 8-bit and 16-bit streaming: packs
     * `count` contiguous samples starting at grid index `n_from` for
     * channel `ch` directly into `dst` (i8 for 8-bit, LE i16 for 16-bit).
     * Avoids per-sample indirect calls on high-rate memory transfers.
     * Appended LAST (the R118 law). */
    void     (*engine_sample_raw_block)(uint8_t ch, uint64_t n_from,
                                        uint32_t count, uint8_t resolution,
                                        uint8_t *dst);
    /* Optional DAC output buffer control: 0 = OFF/bypass (MODE=010),
     * 1 = ON/buffered (MODE=000), 2 = Auto (ON <= 1 MS/s, OFF > 1 MS/s).
     * Appended LAST (the R118 law). */
    void     (*dac_set_buffer)(void *ctx, uint8_t channel, uint8_t buffer_mode);
    /* Opt-in only on ports which fan one TIM1_UP event to distinct CCR DMA
     * streams and arm an entire held group atomically. Appended LAST. */
    uint8_t pwm_pattern_shared_tim1;
    /* Optional GET_INFO silicon revision (HAL_GetREVID on STM32). Ports
     * without this hook omit the tag: never advertise an assumed clock. */
    uint32_t (*adc_revision)(void *ctx);
    /* Optional usable ADC grid slots per active channel. Enables an
     * opt-in RAW run to freeze BEFORE finite staging is overwritten when
     * sustained sink throughput is lower than the physical source. */
    uint32_t (*engine_retention_samples)(void *ctx);
    /* Optional boot-time ADC staging placement/probe: flags bit0=SDRAM, bit1=probe run, bit2=probe passed, bit3=.sdram linker symbol present. */
    void     (*engine_stage_diagnostics)(void *ctx, uint8_t *flags,
                                         uint32_t *address, uint32_t *capacity_samples);
    /* Optional terminal hardware evidence. OVR values are poll-observed
     * sticky-flag latches, NOT an exact lost-conversion count. DMA values are
     * HAL error bitmasks. Arrays are CH1..CH3 and DAC1..DAC2 respectively. */
    void     (*engine_hardware_diagnostics)(void *ctx,
                    uint32_t adc_ovr_latches[3], uint32_t adc_dma_error[3],
                    uint32_t dac_underrun_recoveries[2], uint32_t dac_rearm_failures[2]);
    /* R682: initialize hardware-backed profiler metadata AFTER ENF_Init's
     * memset. The callback may set dev->prof_cyc_per_us and seed dev->prof
     * (for example, the DWT empty-bracket calibration). Optional; the
     * hardware clock must already be initialized before ENF_Init. */
    void     (*profiler_init)(void *ctx, ENF_Device *dev);
    /* Optional free-running u32 cycle counter in the same units used by
     * profiler_init. ENF_Poll brackets its whole invocation with this
     * hook to expose total main-loop service cost as ENF_PROF_ENF_POLL. */
    uint32_t (*profiler_cycle_count)(void *ctx);
    /* Optional GPIO input pull-bias hook (2 bits/lane: 0=floating, 1=UP, 2=DOWN).
     * Appended LAST (the R118 law) so positional ENF_Port initializers stay valid. */
    int      (*logic_set_pull)(void *ctx, uint16_t groups, uint32_t pull_cfg);
    /* Optional lightweight DMA-to-RLE ring pump called between long ADC/FFT batches
     * so concurrent analog+digital mode keeps the 96 KiB RAM_D2_LA ring drained.
     * It remains in its original positional slot; new transport hooks follow it. */
    void     (*logic_pump)(void *ctx);
    /* R817: selectable device->host data path. UDP is always available and
     * remains the zero/default mode. stream_transport_supported returns
     * nonzero when a requested mode is ready. The library invokes
     * set_stream_transport ONLY AFTER
     * the SET_STREAM_TRANSPORT response has been accepted on the old path.
     * Both fields are appended so existing positional port initializers
     * retain their meaning. */
    int      (*stream_transport_supported)(void *ctx, uint8_t transport);
    void     (*set_stream_transport)(void *ctx, uint8_t transport);
    /* R817 status telemetry: reset the port's TCP send-buffer high-water
     * observations at each successful START. The snapshot hook returns the
     * ENF_STATUS_DIAG_TXBUF_* validity bits and the byte values observed at
     * GET_STATUS; reset_window clears only the interval peak AFTER returning
     * it. UDP/ports without a send buffer return 0. Appended LAST. */
    void     (*stream_tx_session_start)(void *ctx);
    uint8_t  (*stream_tx_diagnostics)(void *ctx, uint32_t *capacity_bytes,
                    uint32_t *free_bytes, uint32_t *run_used_high_water_bytes,
                    uint32_t *window_used_high_water_bytes,
                    uint8_t reset_window);
    /* R282-round2 (bottleneck #1): the two lwIP knobs that SET the TCP
     * ceiling -- [TCP_SND_BUF][TCP_WND] in bytes. OPTIONAL (NULL = no TCP on
     * this build; GET_INFO then omits the tag instead of inventing a number).
     * Reported independently of the SELECTED transport, because GET_INFO is
     * asked before a transport is chosen and a capability is not a state.
     * Appended LAST (the R118 law): every positional initializer stays valid. */
    void     (*tcp_window_bytes)(void *ctx, uint32_t *snd_buf_bytes,
                                 uint32_t *wnd_bytes);
    /* ---- R284: GRID SKIP INSTEAD OF SELF-STOP -------------------------
     * His order: the acquisition must not stop itself. The port is the only
     * layer that knows WHERE in the retention ring the oldest surviving
     * sample is, so it is the only layer that can say which span is about to
     * be overwritten. When this hook exists, the session decimates that span
     * and KEEPS RUNNING; only the law that protects the data may stop a Run.
     *
     * grid_skip_floor(ctx) returns the LOWEST grid position the port can
     * still read back (`>=` its own oldest surviving sample, in absolute grid
     * units), and writes the current backlog (`produced - read_pos`, in
     * samples) to *backlog if that pointer is non-NULL. `read_pos` is the
     * session cursor the caller is holding. A return of 0 means "I cannot
     * describe it" — the caller then falls back to the freeze law, which is
     * the only path that may still end a Run.
     *
     * grid_skip_commit(ctx, from, to) is called ONLY after the session has
     * already advanced its cursor, and only to make the hardware agree that
     * [from, to) is gone (drop any pending staged jobs for it). It must not
     * fail: the cursor has moved, so the port's job is to catch up with a
     * decision the session has already made and counted.
     *
     * Both are appended LAST (the R118 law): every positional initializer
     * that predates this round stays valid, and a port without them keeps
     * the old freeze-then-stop behaviour byte for byte. */
    uint64_t (*grid_skip_floor)(void *ctx, uint64_t read_pos, uint32_t *backlog);
    void     (*grid_skip_commit)(void *ctx, uint64_t from, uint64_t to);
} ENF_Port;
#define ENF_HAS_GRID_SKIP 1
#define ENF_HAS_ENGINE_FREEZE64 1

/* R184: exact rounded 64-bit integer VDDA calculation from ST factory
 * VREFINT_CAL (measured at 3.300000 V, 30 C) and live 16-bit VREFINT_DATA.
 * Returns 0u when either input is 0 or result falls outside [1.60 V .. 3.80 V]. */
static inline uint32_t ENF_CalcVrefUv(uint16_t vrefint_cal, uint16_t vrefint_raw)
{
    uint64_t num;
    uint32_t uv;
    if (vrefint_cal == 0u || vrefint_raw == 0u) {
        return 0u;
    }
    num = (uint64_t)ENF_VREFINT_CAL_UV * (uint64_t)vrefint_cal
        + ((uint64_t)vrefint_raw / 2ull);
    uv = (uint32_t)(num / (uint64_t)vrefint_raw);
    if (uv < 1600000u || uv > 3800000u) {
        return 0u;
    }
    return uv;
}

/* ---- the effective acquisition config (echoed canonically) ------------ */

typedef struct {
    uint8_t  channels;       /* bits 0..2 = sampling units */
    uint8_t  resolution;     /* 8/10/12/14/16 */
    uint32_t rate;           /* RESOLVED actual (timer-ladder truth) */
    uint8_t  mode;           /* 0 free-run, 1 single, 2 hw-interleaved, 3 tri-phased */
    uint8_t  transfer;       /* ENF_TM_* */
    uint16_t k;              /* aggregation window (modes 1..5) */
    uint32_t record;         /* 0 = stream-only (P3 opens record) */
    uint32_t pre_trig;       /* P3 */
    uint32_t post_trig;      /* P3 */
    int16_t  trig_level;     /* P3 */
    uint8_t  trig_slope;     /* 0 rising, 1 falling, 2 both */
    uint32_t vref_uv;
    int32_t  gain_num, gain_den;
    uint16_t sample_time_x10; /* R278: ADC sampling time, tenths of a
                               * cycle; 85 = 8.5 cycles = the hardcoded
                               * P1 default, so old hosts and old flashes
                               * agree bit-for-bit at the default */
    uint8_t  adc_pacing;      /* R185: 0 = Shared TIM6_TRGO (default), 1 = Independent TIM6/TIM8/TIM3 */
} ENF_Config;

/* ---- R280: the on-board FFT (his FFTA library) --------------------------
 * The host's FFT config travels to the board (SET_FFT_CONFIG), the board
 * computes the SAME analysis on the SAME stream through FFTA (his measured
 * ~1 us at N=4096 with the DTCM+cache placement - the C# double engine's
 * own fast path ends at 4096, the board keeps going), and the metrics come
 * back as the ENF_EV_FFT_RESULTS event for the parity panel. OPT-IN only
 * (his rule: the software's checkbox decides) and never persisted. */
typedef struct {
    uint8_t  enable;      /* 0 off, 1 on */
    uint8_t  window;      /* FFTA_WindowType: 0 RECT, 1 HANN, 2 HAMMING,
                           * 3 BLACKMAN(3-term), 4 FLATTOP, 5 KAISER,
                           * 6 GAUSSIAN - the C# BlackmanHarris(4-term) has
                           * NO FFTA counterpart; the app refuses it before
                           * the wire (the documented divergence) */
    uint16_t size;        /* pow2, 256..65536 */
    uint8_t  remove_dc;   /* 0/1 */
    uint8_t  channel;     /* 0..2 - the acquisition mask's bit index */
} ENF_FftConfig;

typedef struct {
    uint32_t seq;         /* analysis counter (device-side) */
    float    f0_hz;       /* fundamental frequency */
    float    amp_v;       /* fundamental amplitude, volts peak (FFTA PEAK) */
    float    rms_v;       /* full-signal RMS, volts */
    float    snr_db;
    float    thd_pct;
    float    sinad_db;
    float    enob;
    float    sfdr_db;
    float    floor_db;    /* FFTA's own (mean-based) floor estimate */
    uint16_t peak_bin;
    uint8_t  window;      /* the config echo (which window computed) */
    uint8_t  size_log2;
    uint8_t  flags;       /* bit0 = remove-dc applied */
} ENF_FftResults;

/* ---- device state (single instance; static allocation, no malloc) ------ */

#define ENF_CTL_RX_BUF   2048   /* parser buffer (max frame 1034 + a feed) */

/* R243j — the per-poll send budget (samples per ENF_Poll, aligned to K):
 * the send path can block ~wire-time per datagram; an unbounded catch-up
 * batch starves the command plane (the 512-byte UART ring overflows in
 * ~5 ms at 1 Mbaud — STOP shredded, session runaway). The excess of the
 * deficit is generated-and-dropped, honestly counted. MUST equal
 * POLL_BATCH_MAX in tools/mirrors/mirror_hw_proto.py (static check #94). */
#define ENF_POLL_BATCH_MAX 2048

/* A-FW-04 (R661): the largest elapsed time one poll of the PACED source
 * may admit. A main loop that really went this long without polling has
 * already lost the session; a "gap" larger than this is a clock fault,
 * not production, and is counted as one rather than being turned into
 * billions of dropped samples. One second is ~4300x the 232 us the
 * busiest measured poll takes and ~1/4300th of the 32-bit microsecond
 * wrap, so it separates the two without touching anything real. */
#define ENF_P0_STEP_MAX_US 1000000u

/* R243k - the datagram emit threshold (chunk payload bytes, per datagram):
 * a data datagram is only sent when it carries at least this much payload
 * (or on flush/STOP). At low rates with a fast main loop, tiny datagrams
 * drown a slow link in per-frame ethernet overhead (observed on the R243
 * bench: 200 kS/s delivered at 22% because ~13k tiny frames/s saturated a
 * 10 Mbps link with preamble+header+IFG). The un-sent tail is HELD
 * (in-flight, not dropped) and flushed on STOP so the finals stay exact.
 * MUST equal DG_EMIT_MIN in tools/mirrors/mirror_hw_proto.py (check #94). */
#define ENF_DG_EMIT_MIN 700
#define ENF_CACHE_BUF    1024   /* R179: fits 3 + 977 B full 240-pair LOGIC_BLOCK */
#define ENF_ECHO_BUF     96     /* canonical config echo (67 B) */
#define ENF_RESP_BUF     1024   /* R179: fits 17 + 240*4 = 977 B LOGIC_BLOCK payload */
#define ENF_FW_LEN       24

/* R705b (m-6): the STREAM_READ ceiling must fit the reply it rides in.
 * 4 bytes of dropped-sample count, then the block; the frame adds 3. If
 * anyone raises ENF_LOGIC_STREAM_READ_MAX_PAIRS past what the buffers
 * hold, this fails to COMPILE instead of overrunning at run time. */
ENF_STATIC_ASSERT(4u + ENF_LOGIC_BLOCK_HEADER
                  + (ENF_LOGIC_STREAM_READ_MAX_PAIRS * 4u) <= ENF_RESP_BUF,
                  logic_stream_read_pairs_fit_resp);
ENF_STATIC_ASSERT(3u + 4u + ENF_LOGIC_BLOCK_HEADER
                  + (ENF_LOGIC_STREAM_READ_MAX_PAIRS * 4u) <= ENF_CACHE_BUF,
                  logic_stream_read_pairs_fit_frame);
/* ...and it must not ask for more pairs than the idx/wrd arrays hold,
 * which are sized ENF_LOGIC_BLOCK_MAX_PAIRS at the call site. */
ENF_STATIC_ASSERT(ENF_LOGIC_STREAM_READ_MAX_PAIRS <= ENF_LOGIC_BLOCK_MAX_PAIRS,
                  logic_stream_read_pairs_fit_arrays);

typedef struct {
    uint8_t  buf[ENF_CTL_RX_BUF];
    uint16_t len;
    uint16_t garbage;                 /* non-frame bytes dropped (saturating) */
    uint16_t bad_ver, bad_len, bad_crc;
} ENF_CTLParser;

/* ---- R282m: the DAC waveform state (SET_DAC) --------------------------- */
#define ENF_DAC_CHANNELS   2
#define ENF_DAC_MAX_POINTS 4096u   /* the wire's table ceiling (the C# planner's cap) */

typedef struct {
    uint8_t  configured;   /* a config frame armed the receiver */
    uint8_t  running;      /* the port applied the table */
    uint8_t  buffer_mode;  /* 0=OFF (MODE=010), 1=ON (MODE=000), 2=Auto */
    uint16_t points;       /* N, the table length */
    uint16_t psc, arr;     /* the host's clock plan */
    uint32_t target_mhz;   /* mHz, informational (the integers rule) */
    uint16_t received;     /* codes stored so far (the progress truth) */
    uint16_t table[ENF_DAC_MAX_POINTS];
} ENF_DacChannel;

typedef struct {
    ENF_DacChannel ch[ENF_DAC_CHANNELS];
    uint8_t last_channel;  /* the channel the last command addressed */
    uint8_t sync_mask;     /* R118: channels the last SYNC restarted (0 = none yet / none played) */
} ENF_DacState;

/* ---- R148: the PWM output state (SET_PWM) ------------------------------
 * The BOARD table is the port's single source of truth (the same bytes
 * GET_INFO ships as tag 0x42): the portable core validates a SET_PWM
 * frame against it (index, the timer's ARR width) and the port drives
 * the silicon from it. A different board = a different table in its
 * port file; this header only fixes the SHAPE and this build's count. */
typedef struct {
    uint8_t timer;         /* the STM32 timer number (1, 5, 12, 16, 17) */
    uint8_t channel;       /* 1..4 (the compare channel, N or not) */
    uint8_t pin_code;      /* (port << 4) | pin, A = 0 */
    uint8_t flags;         /* ENF_PWM_FLAG_* */
} ENF_PwmBoardEntry;

#define ENF_PWM_OUTPUT_COUNT 8   /* this build (EWB-STM32H743-NANO-FULL V6) */
extern const ENF_PwmBoardEntry ENF_PWM_BOARD[ENF_PWM_OUTPUT_COUNT];

typedef struct {
    uint8_t  configured;   /* a RUN frame stored valid integers */
    uint8_t  running;      /* the port is driving this output */
    uint16_t psc;          /* the timer clock plan (shared per timer: */
    uint32_t arr;          /* a sibling's RUN rewrites these — the echo */
    uint32_t ccr;          /* then reports the timer's real plan) */
    uint8_t  dtg;          /* BDTR dead-time byte */
    uint8_t  invert;       /* active-level flip */
} ENF_PwmOutput;

typedef struct {
    uint8_t  configured;   /* a pattern RUN frame stored a valid plan */
    uint8_t  running;      /* the port's DMA is playing this table */
    uint8_t  hardware_owned; /* applied/possibly armed, incl. held or failed apply;
                              * independent of a subsequently staged plan */
    uint16_t points;       /* the plan's table length (1..ENF_PAT_MAX_POINTS) */
    uint16_t received;     /* words of THIS output's upload so far */
    uint16_t psc;
    uint32_t arr;
    uint8_t  dtg;
    uint8_t  invert;
    uint16_t repeat_count; /* R189: 0 = infinite circular loop, >=1 = finite burst */
    uint8_t  hold_start;   /* R189: 1 = arm halted awaiting ENF_CMD_PWM_SYNC_START */
    uint32_t sum;          /* FNV-1a over the uploaded words (echo truth) */
} ENF_PwmPattern;

typedef struct {
    ENF_PwmOutput out[ENF_PWM_OUTPUT_COUNT];
    uint8_t last_output;   /* the output the last command addressed */
    /* R151: pattern state + the ONE staging table (uploads are
     * sequential ctl-plane commands; the port copies the completed
     * table into its own DMA buffers — the DAC idiom). The staging
     * table belongs to pat_staging_output; configuring another
     * output restarts any other's half-finished upload (received=0;
     * a RUNNING table is unaffected — it lives in the port). */
    ENF_PwmPattern pat[ENF_PWM_OUTPUT_COUNT];
    uint32_t pat_table[ENF_PAT_MAX_POINTS];
    uint8_t pat_staging_output;
    uint8_t last_pat_output;
} ENF_PwmState;

typedef struct enf_device {
    /* the port (handles in, calls out) */
    const ENF_Port *port;

    /* identity */
    char fw_version[ENF_FW_LEN];

    /* effective config (sticky until re-set) */
    ENF_Config cfg;
    uint8_t    has_config;

    /* R280: the on-board FFT config (SET_FFT_CONFIG; sticky like cfg) and
     * the analysis counter the results events carry */
    ENF_FftConfig fft;
    uint32_t      fft_seq;
    /* R282m: the AWG state (SET_DAC; sticky like cfg — the table stays
     * after a stop, a new config re-arms the receiver) */
    ENF_DacState   dac;
    /* R148: the PWM outputs (SET_PWM; sticky like dac — a stopped
     * output keeps its integers, a RUN frame replaces them atomically) */
    ENF_PwmState   pwm;
    /* R160: the logic capture (SET_LOGIC; sticky like the rest) */
    ENF_LogicConfig logic;
    uint8_t    logic_armed;
    /* R628: on-board decode state. `decode_armed` is set by 0x25 and is
     * what makes 0x26 legal; `decode_dropped` accumulates frames the
     * engine produced that no reply had room for, so the host is told
     * it lost some rather than silently receiving fewer. */
    ENF_DecodeCtx decode;
    uint8_t    decode_armed;
    /* R670 (R-09): the rate the budget was ADMITTED at. The admission is
     * a statement about a rate -- `need <= budget(rate_hz)` -- and the
     * rate is sticky, host-settable state that 0x21 SET_LOGIC may change
     * at any time after 0x25 said yes. Storing the rate the yes was
     * granted at is what lets 0x26 notice that it is holding an answer
     * to a question nobody asked any more. 0 means "never admitted". */
    uint32_t   decode_armed_rate_hz;
    uint32_t   decode_dropped;
    uint32_t   decode_gap_samples;
    int8_t     logic_refusal;      /* R171.2: the port's raw code of the last refusal */
    uint8_t    logic_triggered;
    uint32_t   logic_written;
    uint32_t   logic_first;
    uint16_t   logic_block_seq;
    uint8_t    logic_push_mode;    /* R186: 1 = autonomous ENF EvLogicStream push */
    uint16_t   logic_push_seq;     /* R186: monotonic push sequence on EvLogicStream */
    uint64_t   logic_last_push_us; /* R186: last stream push timestamp (8 ms idle coalesce) */
    uint64_t   logic_poll_last_us;    /* R617: previous ENF_LogicStreamPoll entry */
    uint32_t   logic_poll_gap_max_us; /* R617: worst gap between polls this stream */

    /* session */
    uint8_t    streaming;
    /* Sticky when an optional freeze reports an unknown hardware state.
     * An explicit STOP may clear it only after a fresh port freeze succeeds
     * AND its observed cursor is monotone; otherwise restart stays blocked. */
    uint8_t    engine_freeze_fault;
    /* A DAC or PWM-pattern stop/apply failed or a required stop was missing.
     * Physical ownership is unknown, including outside MAXPERF entry. This
     * latch blocks competing starts and mode transitions; clearing only
     * ENF_Device does not stop hardware, so it is never cleared by
     * assignment.
     *
     * R670 (A-FW-07): it IS cleared by PROOF. The latch means "this
     * firmware does not know what the outputs are doing" -- an epistemic
     * state, not a damaged one. Nine sites set it; until now not one
     * site in the firmware cleared it, so the only exit was a power
     * cycle, and the only code that ever lowered it was a test poking
     * the struct. That made an unknown permanent, which is a strictly
     * worse answer than re-establishing the knowledge: every escape
     * path (ADC START, LA arm, MAXPERF entry, a PWM enable) stayed
     * blocked for the rest of the session even after every output had
     * been successfully stopped.
     *
     * ENF_OutputQuiesceRecover() re-establishes it the only way that is
     * honest: it COMMANDS a stop on every output it can reach, and
     * lowers the latch only if every one of those stops reports
     * success. A port that cannot stop an output, or has no stop entry
     * point at all, leaves the latch exactly where it was. */
    uint8_t    output_quiesce_fault;
    /* Set only by an explicitly negotiated START, cleared after STOP. */
    uint8_t    packed_raw;
    uint8_t    replay_enabled;      /* opt-in RAW cache, negotiated before START */
    uint8_t    adc_capacity_stopped; /* LEGACY bit: only a freeze that FAILED its
                                      * grid contract sets this; see R284 below. */
    /* ---- R284: THE RUN NEVER ENDS ITSELF -------------------------------
     * His order: «اکوزیشن نباید خودکار استاپ کند … حالا به جز اون قانون‌هاش
     * اینکه اتوماتیک استاپ نشه» — the acquisition must not stop itself, and
     * the only exception is the law that protects the DATA.
     *
     * The old law froze the ADC at 3/4 of the retention ring and published an
     * EOS, i.e. it ended the Run to avoid lapping. It was honest, and it was
     * the wrong trade: the measurable cost on his bench was a 42-second Run at
     * 2.50 MS/s over a 0.75% link shortfall, with ZERO samples lost anywhere
     * (dropped=0, dmaOverruns=0, adcOvr=0). The ring never had to be read at
     * a rate the link could not sustain; the grid only had to be STATED
     * honestly when the link fell behind.
     *
     * So the freeze becomes the LAST resort, used only when the port cannot
     * describe a skipped span. When it can (see grid_skip hooks in ENF_Port),
     * the session advances `pack_pos` over the oldest samples the ring is
     * about to overwrite and keeps running:
     *
     *   - the skip is counted in the same integer that the host already
     *     watches (`dropped`), and a per-session `grid_skipped` counter names
     *     the part of it that was a CONTINUITY gap rather than a lap;
     *   - `lost` from the port is charged to `grid_skipped`, never hidden;
     *   - an ENF_EV_GRID_SKIP event carries [skipped_samples][highest_stage_
     *     samples] so the host sees the gap while it happens, not at STOP;
     *   - the ADC keeps the same paced clock (t0, rate, phase), so the grid
     *     after the gap is still absolute and the host's sample index — the
     *     one axis everything else is drawn against — does not jump.
     *
     * This is strictly weaker than what the bench measured: samples that were
     * being delivered are still delivered, and the samples that a lap would
     * have destroyed anyway are now decimated AND STATED instead of silently
     * replaced or turned into an early stop. */
    uint64_t   grid_skipped;        /* samples advanced over (continuity gaps) */
    uint64_t   grid_skip_events;    /* number of skip decisions this session */
    uint32_t   grid_skip_high_water;/* worst stage backlog seen at a skip */
    uint32_t   grid_skip_last;      /* last single skip, in samples */
    uint64_t   grid_skip_last_us;   /* rate limit for the NOTICE, not the law */
    uint8_t    sid;                 /* 0 = none; >=1 after START */
    uint32_t   ses_dseq, ctl_dseq;
    /* Session-local grid counters and cursor are main-loop owned. Legacy
     * STATS/STOP/EOS carry their low 32 bits; their wire layouts do not
     * become 64-bit just because these internal values are widened. */
    uint64_t   produced, sent, dropped, dma_overruns;
    uint64_t   pack_pos;               /* R243k: packing cursor (held tail) */
    uint64_t   fft_last_cursor;         /* per-device, reset for every START */
    uint64_t   t0_us, last_stats_us;
    /* GET_STATUS v1 timed telemetry. Refusal counts are per-session and
     * saturating; the interval counter/anchor are reset only by an explicit
     * read-and-reset request. The last refusal timestamp plus snapshot time
     * make the event's position within the interval inspectable. */
    uint64_t   tx_refused_count, tx_refused_window_count;
    uint64_t   tx_refused_last_us, status_window_start_us;
    /* B2: session-scoped ADC poll-gap & stage-backlog telemetry. */
    uint64_t   adc_poll_last_us;
    uint32_t   adc_poll_gap_max_us;
    uint32_t   adc_stage_high_water;
    uint32_t   adc_stage_window_high_water;
    uint8_t    overflow_evented;
    uint8_t    eos_pending;

    /* ---- A-FW-04 (R661): THE EXACT PACED CURSOR ----------------------
     * The P0 (pattern-source) path used to compute, on every poll,
     *     produced = elapsed_since_t0 * rate / 1e6
     * and ASSIGN it. That is an estimate re-derived from the clock, and
     * assigning it has three consequences the row asked us to stop
     * guessing about:
     *
     *   - WRAP. Ports widen a 32-bit microsecond timer. When the widening
     *     slips, `elapsed` leaps by ~2^32 us and the estimate becomes a
     *     cursor tens of billions of samples ahead. The old code happily
     *     assigned it, charged the whole leap to `dropped`, and reported
     *     a session that had produced more samples than the universe had
     *     time for. Nothing distinguished that from real overrun.
     *   - STOP. The cursor was a pure function of the clock, so what a
     *     stopped-and-restarted session meant depended on t0 bookkeeping
     *     elsewhere rather than on anything this counter owned.
     *   - EXACTNESS. Re-deriving from t0 throws away the sub-sample
     *     remainder on every poll; it is exact only because it never
     *     accumulates. An accumulator must carry that remainder or it
     *     drifts.
     *
     * So the cursor is now an ACCUMULATOR advanced by the per-poll
     * elapsed delta, with the remainder carried exactly, a hard ceiling
     * on a single step, and counters that make a clock fault visible
     * instead of silently becoming data loss. */
    uint64_t   p0_last_us;        /* the clock reading of the previous poll */
    uint64_t   p0_carry_us;       /* sub-sample remainder, carried exactly */
    uint32_t   p0_clock_jumps;    /* forward steps refused as impossible */
    uint32_t   p0_clock_backsteps;/* backward steps, contributing zero */

    /* the sample source. Default: enf_p0_sample (bring-up pattern, P0).
     * P1 swaps in the ADC engine through this same hook. */
    int16_t  (*sample_fn)(uint8_t ch, uint32_t n, uint8_t resolution);

    /* command plane */
    ENF_CTLParser parser;

    /* response cache: same (CMD,SEQ) re-sends, never re-executes.
     * R244a: the cache lives for ONE session epoch — a START or STOP that
     * actually executes CLEARS it (the boundary command's own response is
     * cached after the clear, so its retries stay idempotent). */
    uint8_t  cache_valid;
    uint8_t  cache_cmd, cache_seq;
    uint16_t cache_len;
    uint8_t  cache_buf[ENF_CACHE_BUF];

    /* SET_NET's UDP destination (default per HW_PROTOCOLS §2). TCP uses
     * the board's listening endpoint and an accepted host connection. */
    uint32_t dest_ip;               /* big-endian (network order) */
    uint16_t dest_port;

    /* R817: current transport is UDP after ENF_Init (zero-initialized).
     * A selector command stages a target until its response is accepted. */
    uint8_t stream_transport;
    uint8_t pending_stream_transport;
    uint8_t stream_transport_pending;

    /* goodput window (GET_STATUS tag 0x33) */
    uint64_t gp_start_us;
    uint32_t gp_bytes;

    /* execution counters (host-side test probes; u32 each, 256 entries) */
    uint32_t exec_count[256];

    /* R682 (B28/B30): the cycle table the board fills in for itself.
     * cyc_per_us is what the PORT computed from the RCC registers — the
     * device carries it so GET_PROFILE can ship the host the very same
     * divisor instead of letting the host guess one. 0 = the port never
     * published one (a pure-software build), and the host must then
     * refuse to convert cycles to time rather than invent a clock. */
    ENF_Prof prof;
    uint32_t prof_cyc_per_us;

    /* scratch buffers */
    uint8_t  echo[ENF_ECHO_BUF];
    uint16_t echo_len;
    uint8_t  resp_body[ENF_RESP_BUF];
    uint16_t resp_body_len;
    uint8_t  dg[ENF_MTU_PAYLOAD];   /* datagram under construction */
    uint16_t dg_len;
    /* Snapshot once before encoding. Sized for the worst-case 16-bit escape,
     * so even a non-quantized input can be emitted bit-exact without a
     * second read from a live DMA ring or an unbounded stack allocation. */
    int16_t  adc_packed_scratch[ENF_MTU_PAYLOAD / 2];
} ENF_Device;

/* ---- public API -------------------------------------------------------- */

/* ---- R280: the on-board FFT channel (enf_fft.c) ------------------------ */
/* R280a (the post-commit review fixup): the FFT arena's ceiling is
 * SINGLE-SOURCED here - the wire law (SET_FFT_CONFIG's size refusal)
 * and the engine's static buffers are ONE bound. Before this the
 * command accepted 32768 (pow2, >= 256, fits the u16 TLV) and echoed
 * OK while the engine's poll silently returned 0 - a committed config
 * that can never run, the very silent-drop class this round kills.
 * Build-time override stays possible, and a smaller arena now
 * automatically tightens the command's refusal too.
 *
 * R281a (HIS MEMORY MAP, the measured law): his RAM_D1 map closed the
 * budget - the R280 build's 460.42 KB = his app's own 204.40 KB + the
 * LOG2=14 arena's 256.02 KB (to 0.1 KB). The R281 fast path added the
 * CMSIS 2N scratch (128 KB at 14): 204.4 + 256.0 + 128.0 = 588.4 KB >
 * 512 - the 14 default would NOT link on the only real board. The
 * default is 13 (8192) now: arena 128.0 + scratch 64.0 + his app 204.4
 * = 396.4 KB (77%, ~116 KB free). A LOG2=14 override remains for
 * builds whose other .bss stays under ~128 KB. */
/* R718: N=4096 ceiling by default so the entire FFT arena + CMSIS 2N scratch +
 * state (~96.1 KiB) fits inside 128 KiB DTCMRAM, freeing 192.1 KiB of RAM_D1
 * for the Logic Analyzer RLE queues. Override with -DENF_FFT_MAX_LOG2=13u
 * (and -DENF_FFT_ARENA_NO_DTCM) only when DTCM is not used. */
#ifndef ENF_FFT_MAX_LOG2
#define ENF_FFT_MAX_LOG2 12u          /* 4096-point DTCM ceiling (R718) */
#endif
#define ENF_FFT_MAX_N   (1u << ENF_FFT_MAX_LOG2)

/* How many window types the FFTA catalogue holds - the SET_FFT_CONFIG
 * window bound. This is a mirror of FFTA_WINDOW__COUNT kept here so the
 * protocol TU (enf_fft.c) needs no FFTA include: several probe and
 * mirror builds compile it without the library on the include path.
 * enf_fft_engine.c, which DOES include ffta_types.h, carries a
 * compile-time assert that the mirror still matches - so the pair
 * cannot drift silently. Was effectively 7 until the v3 parity round
 * took the catalogue to 44 (Blackman-Harris, the Nuttall and HFT
 * flat-top families, Tukey, Planck-taper, ...). */
#define ENF_FFT_WINDOW_COUNT 44u
/* Apply the SET_FFT_CONFIG TLV payload (unknown tags skipped - the
 * forward-compatible law). Returns ENF_ST_OK or ENF_ST_PARAM/BAD_LEN. */
uint8_t ENF_DacCommand(ENF_Device *dev, const uint8_t *payload, uint16_t len);
uint8_t ENF_DacDataCommand(ENF_Device *dev, const uint8_t *payload, uint16_t len);
uint16_t ENF_DacEcho(const ENF_DacState *dac, uint8_t channel,
                     uint8_t *out, uint16_t cap);
/* R148: the SET_PWM command core + its echo (enf_pwm.c — the portable
 * half; the port's pwm_apply/pwm_stop own the registers). */
uint8_t ENF_PwmCommand(ENF_Device *dev, const uint8_t *payload, uint16_t len);
uint16_t ENF_PwmEcho(const ENF_PwmState *pwm, uint8_t output,
                     uint8_t *out, uint16_t cap);
/* R151: the pattern command cores + their echo (enf_pwm.c). */
uint8_t ENF_PwmPatternCommand(ENF_Device *dev, const uint8_t *payload, uint16_t len);
uint8_t ENF_PwmPatternDataCommand(ENF_Device *dev, const uint8_t *payload, uint16_t len);
uint16_t ENF_PwmPatternEcho(const ENF_PwmState *pwm, uint8_t output,
                     uint8_t *out, uint16_t cap);
uint8_t ENF_PwmSyncStartCommand(ENF_Device *dev, const uint8_t *payload,
                                uint16_t len, uint8_t *started_mask_out);
void    ENF_PwmPoll(ENF_Device *dev);

uint8_t ENF_FftConfigApply(ENF_FftConfig *cfg, const uint8_t *payload,
                           uint16_t len);
/* The canonical echo TLV span (no checksum prefix). Returns its length. */
uint16_t ENF_FftConfigEcho(const ENF_FftConfig *cfg, uint8_t *out,
                           uint16_t cap);
/* CRC-16 over the echo span (the config-echo parity law). */
uint16_t ENF_FftConfigChecksum(const ENF_FftConfig *cfg);
/* Pack the results into the 47-byte ENF_EV_FFT_RESULTS payload. */
int ENF_FftResultsPacket(const ENF_FftResults *r, uint8_t *out, uint16_t cap);
/* The compute engine: reads the LAST cfg.size grid samples of cfg.channel
 * through the same wide/legacy source selection as the packer (random
 * access by absolute grid index, no extra ring), converts them to volts (the border
 * law: (raw+32768)/65535*VREF), runs FFTA, and emits the results event.
 * Call from the port's poll. Returns 1 when an analysis was emitted. */
int ENF_FftEngineTick(ENF_Device *dev);
/* The emitter (enf_stream.c): the results event ENFS packet on the wire. */
int ENF_EmitFftResults(ENF_Device *dev, const ENF_FftResults *r);
/* Optional bounded ENFS packet replay, valid only for this session SID.
 * Resends on the selected stream path: 0 = sent, 1 = no longer retained,
 * -1 = TX backpressure. */
void ENF_ReplayPrepare(void);
void ENF_ReplayReset(void);
int ENF_ReplayFetch(ENF_Device *dev, uint8_t sid, uint32_t dseq);

/* Wire the device to its port. fw_version e.g. "enf-hw 0.1.0-p0". */
void ENF_Init(ENF_Device *dev, const ENF_Port *port, const char *fw_version);

/* Call from the main loop (never IRQ context): drains the command plane,
 * then services the session (pattern source + STATS cadence). */
void ENF_Poll(ENF_Device *dev);

/* B2: session-scoped ADC poll-gap (us) and unread backlog high-water mark (samples). */
uint32_t ENF_AdcPollGapMaxUs(const ENF_Device *dev);
uint32_t ENF_AdcStageHighWater(const ENF_Device *dev);

/* Feed command bytes directly (host tests; the device path is via the
 * port's uart_rx inside ENF_Poll). */
void ENF_CtlFeed(ENF_Device *dev, const uint8_t *data, uint16_t len);

/* Deterministic P0 pattern sample (the ADC engine replaces it in P1). */
int16_t ENF_P0Sample(uint8_t ch, uint32_t n, uint8_t resolution);

#ifdef __cplusplus
}
#endif

#endif /* ENF_H */
