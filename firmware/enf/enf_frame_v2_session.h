#ifndef ENF_FRAME_V2_SESSION_H
#define ENF_FRAME_V2_SESSION_H
#include "enf_frame_v2_negotiation.h"
#include "enf_frame_v2_tx.h"

/* A single-client EN2N -> ENF2 protocol state machine; NOT a listener, ADC
 * controller, or lwIP adapter. All calls must be made on the transport event
 * loop, callbacks non-reentrant. Object and response storage stay at a fixed
 * address until transport quiescence. The owner MUST validate the request
 * against real board capabilities and source-proven G BEFORE Accept; no rate,
 * G, clock alignment, source buffer ownership or physical loss is invented.
 * Accept does not START the ADC. No EOS or STOP witness is defined here. */
typedef enum { ENF_V2_SESSION_REQUEST=0, ENF_V2_SESSION_ACCEPT=1,
    ENF_V2_SESSION_RESPONSE=2, ENF_V2_SESSION_STREAM=3,
    ENF_V2_SESSION_FAULT=4, ENF_V2_SESSION_CLOSED=5 } ENF_FrameV2SessionState;
typedef struct {
    ENF_FrameV2SessionState state;
    uint8_t request_bytes[ENF_V2_REQUEST_SIZE], response[ENF_V2_RESPONSE_SIZE];
    uint32_t request_count, response_submitted, response_acked;
    ENF_FrameV2Request request;
    ENF_FrameV2Tx tx;
    ENF_FrameV2ReleaseFn release;
    void *release_ctx;
    uint8_t tx_initialized;
} ENF_FrameV2Session;
/* Initialize fresh storage only. Never reinitialize an active object; cancel
 * with a proven quiesced transport first or borrowed buffers can be lost. */
void ENF_FrameV2SessionInit(ENF_FrameV2Session *session, ENF_FrameV2ReleaseFn release, void *ctx);
/* Consumes only handshake bytes; trailing or later inbound commands are rejected.
 * Invalid requests fault closed. Returns consumed length or -1 on failure. */
int ENF_FrameV2SessionReceive(ENF_FrameV2Session *session, const uint8_t *data, size_t length);
/* Owner calls only after confirming capabilities and reserving a session. */
ENF_FrameV2TxResult ENF_FrameV2SessionAccept(ENF_FrameV2Session *session, uint64_t stream_id,
    uint64_t first_sequence, uint64_t first_sample, uint64_t rate_epoch);
/* Data accepted only once the complete response has been queued. All borrowed
 * plane storage stays valid until ACK or quiesced cancel; queue-full is explicit. */
ENF_FrameV2TxResult ENF_FrameV2SessionEnqueue(ENF_FrameV2Session *session,
    const ENF_FrameV2Header *header,const uint8_t *const planes[32],void *owner);
ENF_FrameV2TxResult ENF_FrameV2SessionPump(ENF_FrameV2Session *session,ENF_FrameV2WriteFn write,void *ctx,uint32_t max_calls);
/* ACKs cover the ordered byte stream including response and frame headers. */
ENF_FrameV2TxResult ENF_FrameV2SessionAcknowledge(ENF_FrameV2Session *session,uint64_t bytes);
/* Caller proves the whole transport, including DMA, no longer references any
 * submitted memory before passing 1. This API does not prove that condition. */
ENF_FrameV2TxResult ENF_FrameV2SessionCancel(ENF_FrameV2Session *session,uint8_t transport_quiesced);
#endif
