#ifndef ENF_FRAME_V2_LWIP_H
#define ENF_FRAME_V2_LWIP_H
#include "enf_frame_v2_session.h"
#include "lwip/tcp.h"

/* Optional single-client raw-lwIP TCP adapter. Does not open a listener, start
 * ADCs or select DMA channels. All calls/callbacks run on lwIP's one core
 * thread (or under its core lock); no callback may re-enter this adapter.
 * The caller owns the fixed-address adapter until Finalize succeeds.
 *
 * tcp_write deliberately omits TCP_WRITE_FLAG_COPY. A TCP ACK does NOT prove
 * Ethernet DMA has released a reference. An ACKed owner is held until the
 * board-supplied can_release callback proves ALL DMA references for that frame's
 * header AND owner planes have completed. If this cannot be established, never
 * return true. On abort,
 * Finalize must additionally be called with a board-proven global transport AND
 * DMA quiescence; otherwise no owner is cancelled/released. This is an explicit
 * ownership interface, NOT proof that a given Ethernet driver implements it. */
typedef struct {
    /* Validate request against actual source capabilities; reserve immutable
     * session config and supply source-proven initial G/stream/epoch. Must not
     * start producing until the owner observes STREAM and can enqueue safely. */
    int (*accept)(void *ctx,const ENF_FrameV2Request *request,
        uint64_t *stream_id,uint64_t *sequence,uint64_t *first_sample,uint64_t *epoch);
    /* header points to the 72-byte borrowed header for this exact frame.
     * Return true only when no in-flight DMA references this header or any
     * plane of owner. TCP ACK alone is insufficient. */
    int (*can_release)(void *ctx,void *owner,const uint8_t *header);
    void (*release)(void *ctx,void *owner,uint8_t reason);
    void (*closed)(void *ctx,int reason);
} ENF_FrameV2LwipHooks;
typedef struct {void *owner;const uint8_t *header;uint8_t reason;} ENF_FrameV2LwipDeferred;
typedef struct {
    ENF_FrameV2Session session;
    struct tcp_pcb *pcb;
    ENF_FrameV2LwipHooks hooks;
    void *ctx;
    ENF_FrameV2LwipDeferred deferred[ENF_V2_TX_SLOTS];
    uint8_t head,count,dead,finalized,internal_fault;
} ENF_FrameV2Lwip;
/* Attach to an established PCB on lwIP thread, not a listening PCB. Only one
 * reader/writer owns the PCB thereafter. Session starts at REQUEST. */
int ENF_FrameV2LwipAttach(ENF_FrameV2Lwip *adapter,struct tcp_pcb *pcb,const ENF_FrameV2LwipHooks *hooks,void *ctx);
/* Owner may enqueue only in STREAM state. FULL includes ACKed owners still
 * retained by DMA; FULL/BLOCKED are explicit and never advance G. */
ENF_FrameV2TxResult ENF_FrameV2LwipEnqueue(ENF_FrameV2Lwip *adapter,const ENF_FrameV2Header *frame,const uint8_t *const planes[32],void *owner);
/* Try to submit queued bytes and retire ACKed owners whose DMA refs are gone. */
ENF_FrameV2TxResult ENF_FrameV2LwipPoll(ENF_FrameV2Lwip *adapter,uint32_t max_calls);
/* Abort the PCB and mark dead; ownership is deliberately NOT released yet. */
void ENF_FrameV2LwipAbort(ENF_FrameV2Lwip *adapter,int reason);
/* Only after abort/peer error and independently established global quiescence.
 * On success releases all deferred and queued owners and permits destruction. */
int ENF_FrameV2LwipFinalize(ENF_FrameV2Lwip *adapter,uint8_t transport_and_dma_quiesced);
#endif
