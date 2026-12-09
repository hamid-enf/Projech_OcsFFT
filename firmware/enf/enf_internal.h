/*
 * enf_internal.h — shared internals of the ENF library (not for users).
 * Portable C99: no HAL, no lwIP, no libc beyond <stdint.h>/<string.h>.
 */

#ifndef ENF_INTERNAL_H
#define ENF_INTERNAL_H

#include "enf.h"
#include <string.h>

#ifdef __cplusplus
extern "C" {
#endif

/* Reason the most recent streaming session ended.
 * Diagnostic only: no control path reads this value. */
typedef enum {
    ENF_STOP_REASON_NONE          = 0,  /* never started, or still running */
    ENF_STOP_REASON_HOST_REQUEST  = 1,  /* normal STOP, EOS sent          */
    ENF_STOP_REASON_CAPACITY      = 2,  /* retention capacity reached     */
    ENF_STOP_REASON_FREEZE_FAULT  = 3,  /* freeze failed, NO EOS was sent */
    ENF_STOP_REASON_TX_REFUSED    = 4,  /* tail drain refused (DRN)       */
    ENF_STOP_REASON_LINK_LOST     = 5   /* transport went away            */
} enf_stop_reason_t;

extern volatile uint8_t  g_enf_last_stop_reason;
extern volatile uint32_t g_enf_stop_reason_counts[6];

/* Non-static wrapper (static helpers stay file-local) so the capacity
 * path in enf_device.c can record its reason. */
void enf_note_stop_reason_public(uint8_t reason);

/* ---- enf_crc.c --------------------------------------------------------- */

uint16_t ENF_Crc16(const uint8_t *p, size_t n);
/* R281: the bitwise reference law (the table and any silicon override
 * must answer bit-exactly with it — the port's boot self-check uses it). */
uint16_t ENF_Crc16Reference(const uint8_t *p, size_t n);

/* ---- TLV helpers (enf_config.c) ---------------------------------------- */

/* Append [tag][len][value]; returns bytes written (0 if it does not fit). */
uint16_t ENF_Tlv(uint8_t *out, uint16_t cap, uint8_t tag,
                 const uint8_t *val, uint8_t len);

/* Walk payload as TLVs; returns 0 on structural error, else #parsed.
 * Parsed entries land in tags[]/vals[]/lens[] (cap entries). */
typedef struct {
    uint8_t  tag;
    const uint8_t *val;
    uint8_t  len;
} ENF_TlvEntry;

int ENF_TlvParse(const uint8_t *payload, uint16_t len,
                 ENF_TlvEntry *out, int cap);

/* ---- enf_config.c ------------------------------------------------------ */

void ENF_ConfigDefaults(ENF_Config *cfg);

/* Apply a SET_ACQ_CONFIG payload atomically. Returns an ENF_ST_* status;
 * on anything but ENF_ST_OK the config is untouched. */
uint8_t ENF_ConfigApply(ENF_Config *cfg, const uint8_t *payload, uint16_t len);

/* The canonical echo: 14 TLVs, tags ascending (HW_PROTOCOLS §1.3).
 * Returns the byte length (67 for v1). */
uint16_t ENF_ConfigEcho(const ENF_Config *cfg, uint8_t *out, uint16_t cap);

/* CRC-16 of the canonical echo. */
uint16_t ENF_ConfigChecksum(const ENF_Config *cfg);

/* The timer-ladder truth: nearest divisor of 240 MHz, backed off under the
 * mode cap (R243 rulings: 3.6M -> 3 582 090; 7.2M -> 7 058 824). */
uint32_t ENF_ResolveRate(uint32_t requested, uint32_t cap);

/* ---- enf_pack.c -------------------------------------------------------- */

/* One window of K signed samples -> wire bytes. Returns byte length. */
uint16_t ENF_PackWindow(uint8_t mode, uint16_t k, const int16_t *vals,
                        uint8_t resolution, uint8_t *out, uint16_t cap);

/* Wire bytes per window for a mode/K/resolution. */
uint16_t ENF_WindowWireBytes(uint8_t mode, uint16_t k, uint8_t resolution);

/* Bounded RAW ADC codec. The experimental format-7 stream uses it only
 * when its session-only packed_raw flag is armed by a negotiated START.
 * Input/output must not overlap. Accepts only
 * normalized RAW samples whose low (16-bits) bits are zero. Valid widths:
 * 8/10/12/14/16. Offset-binary N-bit codes, little-endian bit order, zero
 * pad in the last byte. Each chunk needs its real count separately. Output
 * parameters and bytes stay unchanged on errors; NULL data buffers are only
 * valid for empty input. Legacy signed I8/I16 streaming is unaffected. */
int ENF_RawAdcPackSize(unsigned bits, size_t count, size_t *bytes);
int ENF_RawAdcPack(unsigned bits, const int16_t *samples, size_t count,
                   uint8_t *out, size_t capacity, size_t *written);

/* ---- enf_stream.c ------------------------------------------------------ */

/* Header + chunk emitters (build into dev->dg, send via the port).
 * Each returns 0 on success. */
int ENF_EmitCtlResponse(ENF_Device *dev, const uint8_t *chunk, uint16_t len);
int ENF_EmitStats(ENF_Device *dev);
int ENF_EmitEndOfSession(ENF_Device *dev);
int ENF_EmitOverflowEvent(ENF_Device *dev);
/* R284: the continuity-gap notice. Sent from the poll that took the skip
 * decision; refusal is harmless (the totals are already committed). */
int ENF_EmitGridSkipEvent(ENF_Device *dev, uint32_t this_skip);
int ENF_EmitLogicStream(ENF_Device *dev, uint16_t push_seq,
                        uint32_t dropped_samples,
                        const uint8_t *blk, uint16_t blk_len);

/* Pack n_count samples from n_from (whole windows, per-channel chunks,
 * tstamp of the first sample, <= ENF_MTU_PAYLOAD per datagram) and send.
 * Updates produced/sent/dropped + session DSEQ. Mirrors the twin's
 * build_data_dgrams + poll accounting. */
void ENF_StreamDataBatch(ENF_Device *dev, uint64_t n_from, uint64_t n_count,
                         uint8_t flush);

/* R282-round2 (bottleneck #3): drop the held retry image. A refused send
 * leaves the grid cursor unmoved, so the next poll asks for the same
 * datagram; the stream layer holds the encoded bytes instead of re-encoding
 * them. START calls this so a new session can never inherit an old image. */
void ENF_StreamHoldReset(void);

/* The wide optional engine hook keeps non-power-of-two port rings correct.
 * The legacy hook receives the low 32 bits; STM32 rings divide 2^32. */
static inline int16_t ENF_DeviceSample(const ENF_Device *dev, uint8_t ch,
                                       uint64_t n, uint8_t resolution)
{
    if (dev->port->engine_status64 != NULL && dev->port->engine_sample64 != NULL)
        return dev->port->engine_sample64(ch, n, resolution);
    return dev->sample_fn(ch, (uint32_t)n, resolution);
}

/* Format code for the session's transfer mode (FLAGS bits 1..3). */
uint8_t ENF_FmtCode(const ENF_Config *cfg);

/* ---- enf_logic.c ------------------------------------------------------- */

/* Validate completely before CTL changes any hardware; commit only after a
 * requested MAXPERF transition succeeded. Internal, same-owner operations. */
uint8_t ENF_LogicPrepare(ENF_Device *dev, const uint8_t *payload, uint16_t len,
                         ENF_LogicConfig *prepared);
void ENF_LogicCommit(ENF_Device *dev, const ENF_LogicConfig *prepared);
/* R670 (A-FW-07): proof-based exit from the output-quiesce latch. */
uint8_t ENF_OutputQuiesceRecover(ENF_Device *dev);
/* R670 (A-FW-10, B07): how many blocking diagnostics a live capture has
 * held back. Counted so that silence can be read as "busy", not "dead". */
uint32_t ENF_PortDiagSuppressed(void);

/* ---- enf_prof.c (R682 B28/B30): the board's own cycle table.
 * The types, the site ids and the record size are the WIRE contract and
 * live in enf.h beside ENF_CMD_GET_PROFILE; only the entry points are
 * internal. */
void     ENF_ProfReset(ENF_Prof *p);
void     ENF_ProfAdd(ENF_Prof *p, uint8_t site, uint32_t cycles);
/* R282-round2 (bottleneck #4): the ADC status poll's skipped-pass mirror.
 * Metered by the port, folded into site 13 only when the table is read,
 * so skipped work stays visible without being priced as real work -- and
 * without a 57th profile site, which the fixed 56-row GET_PROFILE
 * response cannot carry. */
extern uint32_t adc_status_idle_count;
extern uint32_t adc_status_idle_cycles;
/* Poll-thread diagnostic; once per job after 1 ms without a callback. */
void     ENF_ProfMdmaPending(ENF_Prof *p, uint8_t *reported, int channel,
                             uint32_t start, uint32_t now, uint32_t cycles_per_us);
uint32_t ENF_ProfMeanCycles(const ENF_Prof *p, uint8_t site);
uint16_t ENF_ProfEncode(const ENF_Prof *p, uint8_t *out, uint16_t cap,
                        uint8_t *sites_written);

/* ---- enf_ctl.c --------------------------------------------------------- */

/* The buffer-scan parser (same algorithm as the twin's CTLParser). */
void ENF_CtlParse(ENF_CTLParser *p, const uint8_t *data, uint16_t len,
                  void (*on_frame)(ENF_Device *, uint8_t cmd, uint8_t seq,
                                   const uint8_t *payload, uint16_t len),
                  ENF_Device *ctx);

/* Dispatch one frame: response cache, execution, response emission,
 * post-response ordering (END_OF_SESSION after the STOP response). */
void ENF_CtlDispatch(ENF_Device *dev, uint8_t cmd, uint8_t seq,
                     const uint8_t *payload, uint16_t len);

#ifdef __cplusplus
}
#endif

#endif /* ENF_INTERNAL_H */
