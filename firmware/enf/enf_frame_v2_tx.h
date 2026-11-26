#ifndef ENF_FRAME_V2_TX_H
#define ENF_FRAME_V2_TX_H
#include "enf_frame_v2.h"

/* Single-thread/event-loop ownership. Callbacks must not re-enter any Tx API;
 * in particular acknowledgements must be delivered after Pump returns. A
 * transport adapter must keep every supplied pointer unchanged until it
 * confirms acknowledgement or declares itself quiescent and cancels. The Tx
 * object itself must stay at a fixed address while buffers are outstanding.
 * This is not yet wired to lwIP or a board. */
#define ENF_V2_TX_SLOTS 8u
#define ENF_V2_TX_DONE_ACKED 0u
#define ENF_V2_TX_DONE_CANCELLED 1u

typedef int (*ENF_FrameV2WriteFn)(void *ctx, const uint8_t *bytes,
                                  uint32_t length, uint32_t *accepted);
typedef void (*ENF_FrameV2ReleaseFn)(void *ctx, void *owner, uint8_t reason);
typedef struct {
    ENF_FrameV2Spans spans;
    uint64_t submitted, acknowledged, total;
    void *owner;
} ENF_FrameV2TxSlot;
typedef struct {
    ENF_FrameV2TxSlot slots[ENF_V2_TX_SLOTS];
    uint8_t head, count, faulted, initialized, has_rate, bytes_per_sample, first_must_match_rate;
    uint32_t channel_mask;
    uint64_t outstanding, stream_id, next_sequence, next_sample, rate_num, rate_den, rate_epoch;
    ENF_FrameV2ReleaseFn release;
    void *release_ctx;
} ENF_FrameV2Tx;

typedef enum {
    ENF_V2_TX_OK=0, ENF_V2_TX_FULL=1, ENF_V2_TX_INVALID=2,
    ENF_V2_TX_FAULT=3, ENF_V2_TX_BLOCKED=4
} ENF_FrameV2TxResult;

/* Initialize only a fresh or fully quiesced object; never reset an active
 * queue, since the network may still hold its pointers. */
ENF_FrameV2TxResult ENF_FrameV2TxInit(ENF_FrameV2Tx *tx, ENF_FrameV2ReleaseFn release, void *ctx,
    uint64_t stream_id, uint64_t first_sequence, uint64_t first_sample, uint32_t channel_mask, uint8_t bytes_per_sample);
/* For EN2N peers, bind the initial rate and epoch too. */
ENF_FrameV2TxResult ENF_FrameV2TxInitNegotiated(ENF_FrameV2Tx *tx, ENF_FrameV2ReleaseFn release, void *ctx,
    uint64_t stream_id, uint64_t first_sequence, uint64_t first_sample, uint32_t channel_mask, uint8_t bytes_per_sample,
    uint64_t rate_num, uint64_t rate_den, uint64_t rate_epoch);
/* No sample copy. Requires contiguous sequence and G (use explicit gap frames
 * for known source loss). On FULL/INVALID the caller still owns all buffers. */
ENF_FrameV2TxResult ENF_FrameV2TxEnqueue(ENF_FrameV2Tx *tx, const ENF_FrameV2Header *header,
    const uint8_t *const planes_by_channel[32], size_t max_frame_bytes, void *owner);
/* Queue up to max_calls chunks, in order. 0 accepted = backpressure, never
 * means success for a whole frame. Nonzero callback status faults the sender. */
ENF_FrameV2TxResult ENF_FrameV2TxPump(ENF_FrameV2Tx *tx, ENF_FrameV2WriteFn write,
    void *ctx, uint32_t max_calls);
/* Byte acknowledgements must cover only successfully submitted bytes. Callback
 * releases a frame only when all of its bytes are acknowledged. A TCP ACK is
 * not proof of application processing or physical acquisition completeness. */
ENF_FrameV2TxResult ENF_FrameV2TxAcknowledge(ENF_FrameV2Tx *tx, uint64_t bytes);
/* Only call with transport_quiesced=1 after the network stack provably no
 * longer retains any pointer. Releases the remaining owners as CANCELLED. */
ENF_FrameV2TxResult ENF_FrameV2TxCancel(ENF_FrameV2Tx *tx, uint8_t transport_quiesced);
#endif
