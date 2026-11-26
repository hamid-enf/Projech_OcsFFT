#include "enf_frame_v2.h"
#include <string.h>

static void write32(uint8_t *p, uint32_t x)
{
    p[0]=(uint8_t)x; p[1]=(uint8_t)(x>>8); p[2]=(uint8_t)(x>>16); p[3]=(uint8_t)(x>>24);
}
static void write64(uint8_t *p, uint64_t x)
{
    write32(p, (uint32_t)x); write32(p+4, (uint32_t)(x>>32));
}
static unsigned count_channels(uint32_t x)
{
    unsigned n=0;
    while (x != 0u) { x &= x-1u; n++; }
    return n;
}
int ENF_FrameV2WriteHeader(uint8_t *out, size_t out_size,
                           const ENF_FrameV2Header *h, size_t max_frame_bytes)
{
    uint64_t length;
    if (out == NULL || h == NULL || out_size < ENF_V2_HEADER_SIZE || max_frame_bytes < ENF_V2_HEADER_SIZE
        || (h->flags != 0u && h->flags != ENF_V2_GAP)
        || (h->bytes_per_sample != 1u && h->bytes_per_sample != 2u)
        || h->stream_id == 0u || h->count == 0u || h->channel_mask == 0u
        || h->rate_num == 0u || h->rate_den == 0u
        || h->first_sample > UINT64_MAX - h->count) return 0;
    length = h->flags == ENF_V2_GAP ? 0u
        : (uint64_t)h->count * count_channels(h->channel_mask) * h->bytes_per_sample;
    /* C# reader uses int buffer lengths; keep a single interoperable limit. */
    if (length > (uint64_t)INT32_MAX - ENF_V2_HEADER_SIZE
        || length > (uint64_t)(max_frame_bytes - ENF_V2_HEADER_SIZE)) return 0;
    out[0]='E'; out[1]='N'; out[2]='F'; out[3]='2'; out[4]=2;
    out[5]=h->flags; out[6]=h->bytes_per_sample; out[7]=ENF_V2_HEADER_SIZE;
    write64(out+8,h->stream_id); write64(out+16,h->sequence); write64(out+24,h->first_sample);
    write32(out+32,h->count); write32(out+36,h->channel_mask);
    write64(out+40,h->rate_num); write64(out+48,h->rate_den); write64(out+56,h->rate_epoch);
    write32(out+64,(uint32_t)length); write32(out+68,0u);
    return 1;
}

int ENF_FrameV2BuildSpans(ENF_FrameV2Spans *out, const ENF_FrameV2Header *h,
                          const uint8_t *const planes_by_channel[32], size_t max_frame_bytes)
{
    ENF_FrameV2Spans value;
    unsigned ch, n=0;
    uint64_t plane_bytes;
    if (out == NULL || h == NULL) return 0;
    memset(&value,0,sizeof(value));
    if (!ENF_FrameV2WriteHeader(value.header,sizeof(value.header),h,max_frame_bytes)) return 0;
    plane_bytes=(uint64_t)h->count*h->bytes_per_sample;
    if (h->flags == 0u) {
        if (planes_by_channel == NULL || plane_bytes > UINT32_MAX) return 0;
        for(ch=0;ch<32u;ch++) if ((h->channel_mask & (1u<<ch)) != 0u) {
            if (planes_by_channel[ch] == NULL) return 0;
            value.planes[n].bytes=planes_by_channel[ch];
            value.planes[n].length=(uint32_t)plane_bytes;
            n++;
        }
    }
    value.plane_count=(uint8_t)n;
    *out=value;
    return 1;
}
