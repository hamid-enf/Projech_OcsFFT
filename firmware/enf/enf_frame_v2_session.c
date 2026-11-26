#include "enf_frame_v2_session.h"
#include <string.h>

void ENF_FrameV2SessionInit(ENF_FrameV2Session *s, ENF_FrameV2ReleaseFn release,void *ctx)
{
    if(s==NULL)return;
    memset(s,0,sizeof(*s));s->release=release;s->release_ctx=ctx;
    if(release==NULL)s->state=ENF_V2_SESSION_FAULT;
}
int ENF_FrameV2SessionReceive(ENF_FrameV2Session *s,const uint8_t *data,size_t length)
{
    if(s==NULL || s->state!=ENF_V2_SESSION_REQUEST || (data==NULL && length!=0u))return -1;
    if(length>ENF_V2_REQUEST_SIZE-s->request_count) {s->state=ENF_V2_SESSION_FAULT;return -1;}
    if(length)memcpy(s->request_bytes+s->request_count,data,length);
    s->request_count+=(uint32_t)length;
    if(s->request_count==ENF_V2_REQUEST_SIZE) {
        if(!ENF_FrameV2ReadRequest(s->request_bytes,ENF_V2_REQUEST_SIZE,&s->request)) {s->state=ENF_V2_SESSION_FAULT;return -1;}
        s->state=ENF_V2_SESSION_ACCEPT;
    }
    return (int)length;
}
ENF_FrameV2TxResult ENF_FrameV2SessionAccept(ENF_FrameV2Session *s,uint64_t id,uint64_t seq,uint64_t first,uint64_t epoch)
{
    if(s==NULL || s->state!=ENF_V2_SESSION_ACCEPT)return ENF_V2_TX_INVALID;
    if(!ENF_FrameV2WriteResponse(s->response,sizeof(s->response),&s->request,id,seq,first,epoch))return ENF_V2_TX_INVALID;
    if(ENF_FrameV2TxInitNegotiated(&s->tx,s->release,s->release_ctx,id,seq,first,s->request.channel_mask,
        s->request.bytes_per_sample,s->request.rate_num,s->request.rate_den,epoch)!=ENF_V2_TX_OK)return ENF_V2_TX_INVALID;
    s->tx_initialized=1u;s->state=ENF_V2_SESSION_RESPONSE;return ENF_V2_TX_OK;
}
ENF_FrameV2TxResult ENF_FrameV2SessionEnqueue(ENF_FrameV2Session *s,const ENF_FrameV2Header *h,const uint8_t *const planes[32],void *owner)
{
    if(s==NULL || s->state!=ENF_V2_SESSION_STREAM)return ENF_V2_TX_INVALID;
    return ENF_FrameV2TxEnqueue(&s->tx,h,planes,s->request.max_frame_bytes,owner);
}
ENF_FrameV2TxResult ENF_FrameV2SessionPump(ENF_FrameV2Session *s,ENF_FrameV2WriteFn write,void *ctx,uint32_t calls)
{
    if(s==NULL || write==NULL || calls==0u || (s->state!=ENF_V2_SESSION_RESPONSE && s->state!=ENF_V2_SESSION_STREAM))return ENF_V2_TX_INVALID;
    while(s->response_submitted<ENF_V2_RESPONSE_SIZE && calls>0u) {
        uint32_t accepted=0u,remaining=ENF_V2_RESPONSE_SIZE-s->response_submitted;
        calls--;
        if(write(ctx,s->response+s->response_submitted,remaining,&accepted)!=0 || accepted>remaining) {s->state=ENF_V2_SESSION_FAULT;return ENF_V2_TX_FAULT;}
        if(accepted==0u)return ENF_V2_TX_BLOCKED;
        s->response_submitted+=accepted;
    }
    if(s->response_submitted<ENF_V2_RESPONSE_SIZE)return ENF_V2_TX_OK;
    s->state=ENF_V2_SESSION_STREAM;
    if(calls>0u) {
        ENF_FrameV2TxResult r=ENF_FrameV2TxPump(&s->tx,write,ctx,calls);
        if(r==ENF_V2_TX_FAULT)s->state=ENF_V2_SESSION_FAULT;
        return r;
    }
    return ENF_V2_TX_OK;
}
ENF_FrameV2TxResult ENF_FrameV2SessionAcknowledge(ENF_FrameV2Session *s,uint64_t bytes)
{
    uint64_t pending,take;
    if(s==NULL || !s->tx_initialized || (s->state!=ENF_V2_SESSION_RESPONSE && s->state!=ENF_V2_SESSION_STREAM))return ENF_V2_TX_INVALID;
    pending=(uint64_t)s->response_submitted-s->response_acked;
    if(bytes>pending && bytes-pending>s->tx.outstanding)return ENF_V2_TX_INVALID;
    take=bytes<pending?bytes:pending;s->response_acked+=(uint32_t)take;bytes-=take;
    if(bytes!=0u) {
        ENF_FrameV2TxResult r=ENF_FrameV2TxAcknowledge(&s->tx,bytes);
        if(r!=ENF_V2_TX_OK)s->state=ENF_V2_SESSION_FAULT;
        return r;
    }
    return ENF_V2_TX_OK;
}
ENF_FrameV2TxResult ENF_FrameV2SessionCancel(ENF_FrameV2Session *s,uint8_t quiesced)
{
    if(s==NULL || quiesced!=1u || s->state==ENF_V2_SESSION_CLOSED)return ENF_V2_TX_INVALID;
    if(s->tx_initialized && ENF_FrameV2TxCancel(&s->tx,1u)!=ENF_V2_TX_OK)return ENF_V2_TX_INVALID;
    s->state=ENF_V2_SESSION_CLOSED;return ENF_V2_TX_OK;
}
