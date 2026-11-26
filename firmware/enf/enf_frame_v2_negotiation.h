#ifndef ENF_FRAME_V2_NEGOTIATION_H
#define ENF_FRAME_V2_NEGOTIATION_H
#include <stdint.h>
#include <stddef.h>

/* Experimental fixed-size EN2N handshake. This parser is NOT connected to
 * lwIP or the existing ADC engine. The caller must negotiate against actual
 * acquisition capabilities BEFORE START and supply source-proven positions. */
#define ENF_V2_REQUEST_SIZE 40u
#define ENF_V2_RESPONSE_SIZE 72u
typedef struct {
    uint32_t channel_mask, max_frame_bytes;
    uint8_t bytes_per_sample;
    uint64_t rate_num, rate_den;
} ENF_FrameV2Request;
int ENF_FrameV2ReadRequest(const uint8_t *bytes, size_t len, ENF_FrameV2Request *request);
int ENF_FrameV2WriteResponse(uint8_t *bytes, size_t len, const ENF_FrameV2Request *request,
    uint64_t stream_id, uint64_t sequence, uint64_t first_sample, uint64_t rate_epoch);
#endif
