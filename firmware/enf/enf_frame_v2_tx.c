#include "enf_frame_v2_tx.h"
#include <string.h>

ENF_FrameV2TxResult ENF_FrameV2TxInit(ENF_FrameV2Tx *tx, ENF_FrameV2ReleaseFn release, void *ctx,
    uint64_t stream_id, uint64_t first_sequence, uint64_t first_sample, uint32_t channel_mask, uint8_t bytes_per_sample)
{
    if(tx==NULL || release==NULL || stream_id==0u || channel_mask==0u ||
       (bytes_per_sample!=1u && bytes_per_sample!=2u)) return ENF_V2_TX_INVALID;
    memset(tx,0,sizeof(*tx)); tx->release=release; tx->release_ctx=ctx;
    tx->stream_id=stream_id; tx->next_sequence=first_sequence; tx->next_sample=first_sample;
    tx->channel_mask=channel_mask; tx->bytes_per_sample=bytes_per_sample; tx->initialized=1u;
    return ENF_V2_TX_OK;
}
ENF_FrameV2TxResult ENF_FrameV2TxInitNegotiated(ENF_FrameV2Tx *tx, ENF_FrameV2ReleaseFn release, void *ctx,
    uint64_t stream_id, uint64_t first_sequence, uint64_t first_sample, uint32_t channel_mask, uint8_t bytes_per_sample,
    uint64_t rate_num, uint64_t rate_den, uint64_t rate_epoch)
{
    ENF_FrameV2TxResult result;
    if(rate_num==0u || rate_den==0u) return ENF_V2_TX_INVALID;
    result=ENF_FrameV2TxInit(tx,release,ctx,stream_id,first_sequence,first_sample,channel_mask,bytes_per_sample);
    if(result!=ENF_V2_TX_OK) return result;
    tx->has_rate=1u; tx->first_must_match_rate=1u; tx->rate_num=rate_num; tx->rate_den=rate_den; tx->rate_epoch=rate_epoch;
    return ENF_V2_TX_OK;
}
ENF_FrameV2TxResult ENF_FrameV2TxEnqueue(ENF_FrameV2Tx *tx, const ENF_FrameV2Header *h,
    const uint8_t *const planes[32], size_t max_frame_bytes, void *owner)
{
    ENF_FrameV2Spans spans; ENF_FrameV2TxSlot *slot; uint8_t index; unsigned i; uint64_t total=ENF_V2_HEADER_SIZE;
    if (tx==NULL || h==NULL || !tx->initialized || tx->release==NULL) return ENF_V2_TX_INVALID;
    if (tx->faulted) return ENF_V2_TX_FAULT;
    if (tx->count==ENF_V2_TX_SLOTS) return ENF_V2_TX_FULL;
    if (tx->next_sequence==UINT64_MAX || h->stream_id!=tx->stream_id || h->channel_mask!=tx->channel_mask ||
        h->bytes_per_sample!=tx->bytes_per_sample || h->sequence!=tx->next_sequence || h->first_sample!=tx->next_sample)
        return ENF_V2_TX_INVALID;
    if (tx->has_rate) {
        if(tx->first_must_match_rate && (h->rate_epoch!=tx->rate_epoch || h->rate_num!=tx->rate_num || h->rate_den!=tx->rate_den)) return ENF_V2_TX_INVALID;
        if(h->rate_epoch==tx->rate_epoch) {
            if(h->rate_num!=tx->rate_num || h->rate_den!=tx->rate_den) return ENF_V2_TX_INVALID;
        } else if(tx->rate_epoch==UINT64_MAX || h->rate_epoch!=tx->rate_epoch+1u ||
                  (h->rate_num==tx->rate_num && h->rate_den==tx->rate_den)) return ENF_V2_TX_INVALID;
    }
    if (!ENF_FrameV2BuildSpans(&spans,h,planes,max_frame_bytes)) return ENF_V2_TX_INVALID;
    for(i=0;i<spans.plane_count;i++) total+=spans.planes[i].length;
    index=(uint8_t)((tx->head+tx->count)%ENF_V2_TX_SLOTS); slot=&tx->slots[index];
    slot->spans=spans; slot->submitted=slot->acknowledged=0u; slot->total=total; slot->owner=owner;
    tx->count++; tx->next_sequence++; tx->next_sample=h->first_sample+h->count;
    tx->has_rate=1u; tx->first_must_match_rate=0u; tx->rate_num=h->rate_num; tx->rate_den=h->rate_den; tx->rate_epoch=h->rate_epoch;
    return ENF_V2_TX_OK;
}

ENF_FrameV2TxResult ENF_FrameV2TxPump(ENF_FrameV2Tx *tx, ENF_FrameV2WriteFn write, void *ctx, uint32_t max_calls)
{
    uint8_t k;
    if (tx==NULL || !tx->initialized || write==NULL || max_calls==0u) return ENF_V2_TX_INVALID;
    if (tx->faulted) return ENF_V2_TX_FAULT;
    for(k=0;k<tx->count;k++) {
        ENF_FrameV2TxSlot *s=&tx->slots[(tx->head+k)%ENF_V2_TX_SLOTS];
        while(s->submitted<s->total) {
            uint64_t off=s->submitted; const uint8_t *pointer=NULL; uint32_t length=0u, accepted=0u; unsigned i;
            if(max_calls==0u) return ENF_V2_TX_OK;
            if(off<ENF_V2_HEADER_SIZE) { pointer=s->spans.header+(size_t)off; length=ENF_V2_HEADER_SIZE-(uint32_t)off; }
            else {
                off-=ENF_V2_HEADER_SIZE;
                for(i=0;i<s->spans.plane_count;i++) {
                    if(off<s->spans.planes[i].length) {
                        pointer=s->spans.planes[i].bytes+(size_t)off;
                        length=s->spans.planes[i].length-(uint32_t)off; break;
                    }
                    off-=s->spans.planes[i].length;
                }
            }
            if(pointer==NULL || length==0u) { tx->faulted=1u; return ENF_V2_TX_FAULT; }
            max_calls--;
            if(write(ctx,pointer,length,&accepted)!=0 || accepted>length || tx->outstanding>UINT64_MAX-accepted) {
                tx->faulted=1u; return ENF_V2_TX_FAULT;
            }
            if(accepted==0u) return ENF_V2_TX_BLOCKED;
            s->submitted+=accepted; tx->outstanding+=accepted;
        }
    }
    return ENF_V2_TX_OK;
}

ENF_FrameV2TxResult ENF_FrameV2TxAcknowledge(ENF_FrameV2Tx *tx, uint64_t bytes)
{
    if(tx==NULL || !tx->initialized || bytes>tx->outstanding) return ENF_V2_TX_INVALID;
    tx->outstanding-=bytes;
    while(bytes!=0u) {
        ENF_FrameV2TxSlot *s=&tx->slots[tx->head];
        uint64_t available=s->submitted-s->acknowledged, take=bytes<available ? bytes : available;
        if(take==0u) { tx->faulted=1u; return ENF_V2_TX_FAULT; }
        s->acknowledged+=take; bytes-=take;
        if(s->acknowledged==s->total) {
            void *owner=s->owner;
            tx->head=(uint8_t)((tx->head+1u)%ENF_V2_TX_SLOTS); tx->count--;
            tx->release(tx->release_ctx,owner,ENF_V2_TX_DONE_ACKED);
        }
    }
    return ENF_V2_TX_OK;
}
ENF_FrameV2TxResult ENF_FrameV2TxCancel(ENF_FrameV2Tx *tx, uint8_t transport_quiesced)
{
    if(tx==NULL || !tx->initialized || transport_quiesced!=1u) return ENF_V2_TX_INVALID;
    while(tx->count!=0u) {
        ENF_FrameV2TxSlot *s=&tx->slots[tx->head]; void *owner=s->owner;
        tx->head=(uint8_t)((tx->head+1u)%ENF_V2_TX_SLOTS); tx->count--;
        tx->release(tx->release_ctx,owner,ENF_V2_TX_DONE_CANCELLED);
    }
    tx->outstanding=0u; tx->faulted=1u; /* a cancelled session cannot silently resume */
    return ENF_V2_TX_OK;
}
