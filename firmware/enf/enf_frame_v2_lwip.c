#include "enf_frame_v2_lwip.h"
#include "lwip/pbuf.h"
#include <string.h>

/* All references below are in lwIP's core thread. The transport callback may
 * borrow both the fixed session header and SDRAM planes; no per-sample copy. */
static int send_span(void *ctx,const uint8_t *bytes,uint32_t length,uint32_t *accepted)
{
    ENF_FrameV2Lwip *a=(ENF_FrameV2Lwip*)ctx;u16_t space,take;err_t e;
    *accepted=0u;
    if(a->dead || a->pcb==NULL)return -1;
    space=tcp_sndbuf(a->pcb);
    take=(u16_t)(length<(uint32_t)space ? length : (uint32_t)space);
    if(take==0u)return 0;
    e=tcp_write(a->pcb,bytes,take,0u); /* zero-copy; owner stays borrowed */
    if(e==ERR_MEM)return 0;
    if(e!=ERR_OK)return -1;
    *accepted=take;return 0;
}
static void tx_release(void *ctx,void *owner,uint8_t reason)
{
    ENF_FrameV2Lwip *a=(ENF_FrameV2Lwip*)ctx;
    if(reason==ENF_V2_TX_DONE_CANCELLED) {a->hooks.release(a->ctx,owner,reason);return;}
    if(a->count>=ENF_V2_TX_SLOTS) {a->internal_fault=1u;return;} /* guarded before enqueue */
    a->deferred[(a->head+a->count)%ENF_V2_TX_SLOTS].owner=owner;
    /* Tx has advanced head before invoking this callback. Its just-ACKed
     * slot's embedded header remains borrowed by Ethernet DMA too. FIFO
     * deferred retention plus the combined count cap prevents slot reuse. */
    a->deferred[(a->head+a->count)%ENF_V2_TX_SLOTS].header=
        a->session.tx.slots[(a->session.tx.head+ENF_V2_TX_SLOTS-1u)%ENF_V2_TX_SLOTS].spans.header;
    a->deferred[(a->head+a->count)%ENF_V2_TX_SLOTS].reason=reason;a->count++;
}
static void reap(ENF_FrameV2Lwip *a)
{
    while(a->count!=0u) {
        ENF_FrameV2LwipDeferred *d=&a->deferred[a->head];void *owner=d->owner;uint8_t reason=d->reason;
        if(!a->hooks.can_release(a->ctx,owner,d->header))break;
        a->head=(uint8_t)((a->head+1u)%ENF_V2_TX_SLOTS);a->count--;
        a->hooks.release(a->ctx,owner,reason);
    }
}
static void mark_dead(ENF_FrameV2Lwip *a,int reason)
{
    if(a->dead)return;
    a->dead=1u;a->pcb=NULL;
    if(a->hooks.closed)a->hooks.closed(a->ctx,reason);
}
void ENF_FrameV2LwipAbort(ENF_FrameV2Lwip *a,int reason)
{
    struct tcp_pcb *pcb;
    if(a==NULL || a->dead || a->finalized)return;
    pcb=a->pcb;
    /* Disable callbacks before abort so no error callback can re-enter. */
    if(pcb!=NULL) {tcp_arg(pcb,NULL);tcp_recv(pcb,NULL);tcp_sent(pcb,NULL);tcp_err(pcb,NULL);tcp_poll(pcb,NULL,0);tcp_abort(pcb);}
    mark_dead(a,reason);
}
static void on_error(void *ctx,err_t err)
{
    /* lwIP already destroyed the PCB; DMA references may still exist. */
    ENF_FrameV2Lwip *a=(ENF_FrameV2Lwip*)ctx;
    if(a!=NULL && !a->finalized)mark_dead(a,(int)err);
}
ENF_FrameV2TxResult ENF_FrameV2LwipPoll(ENF_FrameV2Lwip *a,uint32_t max_calls)
{
    ENF_FrameV2TxResult r;err_t e;
    if(a==NULL || a->dead || a->finalized || a->pcb==NULL || max_calls==0u)return ENF_V2_TX_INVALID;
    reap(a);
    if(a->internal_fault) {ENF_FrameV2LwipAbort(a,ERR_ABRT);return ENF_V2_TX_FAULT;}
    if(a->session.state!=ENF_V2_SESSION_RESPONSE && a->session.state!=ENF_V2_SESSION_STREAM)return ENF_V2_TX_OK;
    r=ENF_FrameV2SessionPump(&a->session,send_span,a,max_calls);
    if(r==ENF_V2_TX_FAULT || r==ENF_V2_TX_INVALID) {ENF_FrameV2LwipAbort(a,ERR_ABRT);return ENF_V2_TX_FAULT;}
    e=tcp_output(a->pcb);
    if(e!=ERR_OK && e!=ERR_MEM) {ENF_FrameV2LwipAbort(a,(int)e);return ENF_V2_TX_FAULT;}
    return r;
}
ENF_FrameV2TxResult ENF_FrameV2LwipEnqueue(ENF_FrameV2Lwip *a,const ENF_FrameV2Header *frame,const uint8_t *const planes[32],void *owner)
{
    if(a==NULL || a->dead || a->finalized || a->internal_fault)return ENF_V2_TX_INVALID;
    reap(a);
    if((unsigned)a->count+(unsigned)a->session.tx.count>=ENF_V2_TX_SLOTS)return ENF_V2_TX_FULL;
    return ENF_FrameV2SessionEnqueue(&a->session,frame,planes,owner);
}
static err_t on_sent(void *ctx,struct tcp_pcb *pcb,u16_t len)
{
    ENF_FrameV2Lwip *a=(ENF_FrameV2Lwip*)ctx;
    if(a==NULL || a->dead || a->pcb!=pcb)return ERR_ABRT;
    if(ENF_FrameV2SessionAcknowledge(&a->session,len)!=ENF_V2_TX_OK || a->internal_fault) {
        ENF_FrameV2LwipAbort(a,ERR_ABRT);return ERR_ABRT;
    }
    if(ENF_FrameV2LwipPoll(a,16u)==ENF_V2_TX_FAULT)return ERR_ABRT;
    return ERR_OK;
}
static err_t on_poll(void *ctx,struct tcp_pcb *pcb)
{
    ENF_FrameV2Lwip *a=(ENF_FrameV2Lwip*)ctx;
    if(a==NULL || a->dead || a->pcb!=pcb)return ERR_ABRT;
    return ENF_FrameV2LwipPoll(a,16u)==ENF_V2_TX_FAULT ? ERR_ABRT : ERR_OK;
}
static err_t on_receive(void *ctx,struct tcp_pcb *pcb,struct pbuf *p,err_t err)
{
    ENF_FrameV2Lwip *a=(ENF_FrameV2Lwip*)ctx;uint8_t input[ENF_V2_REQUEST_SIZE];u16_t n;
    if(a==NULL || a->dead || a->pcb!=pcb) {if(p)pbuf_free(p);return ERR_ABRT;}
    if(err!=ERR_OK || p==NULL) {if(p)pbuf_free(p);ENF_FrameV2LwipAbort(a,err==ERR_OK?ERR_CLSD:err);return ERR_ABRT;}
    n=p->tot_len;
    if(n>sizeof(input) || pbuf_copy_partial(p,input,n,0)!=n || ENF_FrameV2SessionReceive(&a->session,input,n)!=(int)n) {
        pbuf_free(p);ENF_FrameV2LwipAbort(a,ERR_VAL);return ERR_ABRT;
    }
    tcp_recved(pcb,n);pbuf_free(p);
    if(a->session.state==ENF_V2_SESSION_ACCEPT) {
        uint64_t stream=0,seq=0,first=0,epoch=0;
        if(!a->hooks.accept(a->ctx,&a->session.request,&stream,&seq,&first,&epoch) ||
           ENF_FrameV2SessionAccept(&a->session,stream,seq,first,epoch)!=ENF_V2_TX_OK) {
            ENF_FrameV2LwipAbort(a,ERR_VAL);return ERR_ABRT;
        }
    }
    return ENF_FrameV2LwipPoll(a,16u)==ENF_V2_TX_FAULT ? ERR_ABRT : ERR_OK;
}
int ENF_FrameV2LwipAttach(ENF_FrameV2Lwip *a,struct tcp_pcb *pcb,const ENF_FrameV2LwipHooks *hooks,void *ctx)
{
    if(a==NULL || pcb==NULL || hooks==NULL || hooks->accept==NULL || hooks->can_release==NULL || hooks->release==NULL)return 0;
    memset(a,0,sizeof(*a));a->pcb=pcb;a->hooks=*hooks;a->ctx=ctx;
    ENF_FrameV2SessionInit(&a->session,tx_release,a);
    tcp_arg(pcb,a);tcp_recv(pcb,on_receive);tcp_sent(pcb,on_sent);tcp_err(pcb,on_error);tcp_poll(pcb,on_poll,2u);
    return 1;
}
int ENF_FrameV2LwipFinalize(ENF_FrameV2Lwip *a,uint8_t quiesced)
{
    if(a==NULL || !a->dead || a->finalized || quiesced!=1u || a->internal_fault)return 0;
    /* The caller proves no stack or DMA access to response/header/plane bytes. */
    if(ENF_FrameV2SessionCancel(&a->session,1u)!=ENF_V2_TX_OK)return 0;
    while(a->count!=0u) {
        ENF_FrameV2LwipDeferred *d=&a->deferred[a->head];void *owner=d->owner;uint8_t reason=d->reason;
        a->head=(uint8_t)((a->head+1u)%ENF_V2_TX_SLOTS);a->count--;
        a->hooks.release(a->ctx,owner,reason);
    }
    a->finalized=1u;return 1;
}
