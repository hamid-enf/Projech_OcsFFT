#ifndef ENF_FRAME_V2_H
#define ENF_FRAME_V2_H

#include <stdint.h>
#include <stddef.h>

/* Experimental ENF2 raw-planar framing; NOT negotiated or sent by the
 * existing board transport. No timestamps or guessed hardware counters.
 * Caller owns the payload and must supply a proven source grid position.
 * See docs/FRAME_V2_CONTRACT.md. */
#define ENF_V2_HEADER_SIZE 72u
#define ENF_V2_GAP 1u

typedef struct {
    uint64_t stream_id, sequence, first_sample;
    uint64_t rate_num, rate_den, rate_epoch;
    uint32_t count, channel_mask;
    uint8_t flags, bytes_per_sample;
} ENF_FrameV2Header;

/* Returns 1 on success and writes exactly 72 header bytes. Does not touch
 * output on failure. max_frame_bytes bounds the complete frame. Payload is
 * caller-supplied, one plane per set mask bit, in ascending bit order. */
int ENF_FrameV2WriteHeader(uint8_t *out, size_t out_size,
                           const ENF_FrameV2Header *header,
                           size_t max_frame_bytes);

/* Borrowed scatter/gather description, no sample copying. The 72-byte header
 * lives in the result; plane pointers and their storage must remain stable
 * until the transport has completed (not merely queued) the send. The current
 * firmware does not yet have an ENF2 transport or completion ownership. */
typedef struct { const uint8_t *bytes; uint32_t length; } ENF_FrameV2Span;
typedef struct {
    uint8_t header[ENF_V2_HEADER_SIZE];
    ENF_FrameV2Span planes[32];
    uint8_t plane_count;
} ENF_FrameV2Spans;

/* planes_by_channel[bit] supplies already encoded signed little-endian raw
 * samples. An exact gap has no payload/plane pointers. Returns zero on any
 * invalid input; output is unchanged on failure. */
int ENF_FrameV2BuildSpans(ENF_FrameV2Spans *out, const ENF_FrameV2Header *header,
                          const uint8_t *const planes_by_channel[32], size_t max_frame_bytes);
#endif
