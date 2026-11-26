#include "enf_frame_v2_negotiation.h"
#include "enf_frame_v2.h"
#include <string.h>
#include <limits.h>

static uint32_t rd32(const uint8_t *p)
{ return (uint32_t)p[0] | (uint32_t)p[1]<<8 | (uint32_t)p[2]<<16 | (uint32_t)p[3]<<24; }
static uint64_t rd64(const uint8_t *p) { return (uint64_t)rd32(p) | (uint64_t)rd32(p+4)<<32; }
static void wr32(uint8_t *p, uint32_t v) { unsigned i; for(i=0;i<4;i++) p[i]=(uint8_t)(v>>(8u*i)); }
static void wr64(uint8_t *p, uint64_t v) { wr32(p,(uint32_t)v); wr32(p+4,(uint32_t)(v>>32)); }
static int valid(const ENF_FrameV2Request *r)
{
    uint32_t mask, count=0;
    if(r==NULL || r->channel_mask==0u || (r->bytes_per_sample!=1u && r->bytes_per_sample!=2u) ||
       r->rate_num==0u || r->rate_den==0u || r->max_frame_bytes>INT32_MAX) return 0;
    for(mask=r->channel_mask;mask!=0u;mask&=mask-1u) count++;
    return r->max_frame_bytes>=ENF_V2_HEADER_SIZE+count*r->bytes_per_sample;
}
int ENF_FrameV2ReadRequest(const uint8_t *p, size_t len, ENF_FrameV2Request *out)
{
    ENF_FrameV2Request r;
    if(p==NULL || out==NULL || len!=ENF_V2_REQUEST_SIZE || memcmp(p,"EN2N",4)!=0 ||
       p[4]!=2u || p[5]!=1u || p[6]!=ENF_V2_REQUEST_SIZE || rd64(p+32)!=0u) return 0;
    r.bytes_per_sample=p[7]; r.channel_mask=rd32(p+8); r.max_frame_bytes=rd32(p+12);
    r.rate_num=rd64(p+16); r.rate_den=rd64(p+24);
    if(!valid(&r)) return 0;
    *out=r; return 1;
}
int ENF_FrameV2WriteResponse(uint8_t *p, size_t len, const ENF_FrameV2Request *r,
    uint64_t stream, uint64_t sequence, uint64_t first, uint64_t epoch)
{
    uint8_t tmp[ENF_V2_RESPONSE_SIZE];
    if(p==NULL || len!=sizeof(tmp) || stream==0u || !valid(r)) return 0;
    memset(tmp,0,sizeof(tmp)); memcpy(tmp,"EN2N",4); tmp[4]=2u; tmp[5]=2u; tmp[6]=sizeof(tmp); tmp[7]=r->bytes_per_sample;
    wr32(tmp+8,r->channel_mask); wr32(tmp+12,r->max_frame_bytes); wr64(tmp+16,r->rate_num); wr64(tmp+24,r->rate_den);
    wr64(tmp+32,stream); wr64(tmp+40,sequence); wr64(tmp+48,first); wr64(tmp+56,epoch);
    memcpy(p,tmp,sizeof(tmp)); return 1;
}
