#include "../enf_frame_v2_tx.h"
#include <stdio.h>
#include <string.h>

static int pass, fail;
static void check(const char *name, int ok) { printf("%s %s\n",ok?"PASS":"FAIL",name); if(ok)pass++;else fail++; }
typedef struct { uint8_t bytes[2048]; size_t count; unsigned max, blocked, error, corrupt; } Sink;
typedef struct { unsigned acked, cancelled; void *last; } Releases;
static int writer(void *ctx, const uint8_t *p, uint32_t n, uint32_t *accepted)
{
    Sink *s=(Sink*)ctx; uint32_t take=n<s->max?n:s->max;
    if(s->error) return -1;
    if(s->blocked) { *accepted=0; return 0; }
    if(s->corrupt) { *accepted=n+1; return 0; }
    if(s->count+take>sizeof(s->bytes)) return -1;
    memcpy(s->bytes+s->count,p,take); s->count+=take; *accepted=take; return 0;
}
static void release(void *ctx, void *owner, uint8_t reason)
{
    Releases *r=(Releases*)ctx; r->last=owner;
    if(reason==ENF_V2_TX_DONE_ACKED) r->acked++; else if(reason==ENF_V2_TX_DONE_CANCELLED) r->cancelled++;
}
int main(int argc,char **argv)
{
    ENF_FrameV2Tx tx; ENF_FrameV2Header h={0}; Sink sink={0}; Releases releases={0};
    uint8_t a[4]={1,2,3,4}, b[4]={5,6,7,8}; const uint8_t *planes[32]={0}; FILE *fp;
    planes[0]=a; planes[1]=b; sink.max=5;
    h.stream_id=1; h.sequence=0; h.first_sample=0; h.count=4; h.channel_mask=3;
    h.bytes_per_sample=1; h.rate_num=3000000; h.rate_den=1;
    check("initialize explicit negotiated stream",ENF_FrameV2TxInitNegotiated(&tx,release,&releases,1,0,0,3,1,3000000,1,0)==ENF_V2_TX_OK);
    h.rate_num=1; h.rate_epoch=1;
    check("reject first frame rate different from negotiation",ENF_FrameV2TxEnqueue(&tx,&h,planes,1024,(void*)1)==ENF_V2_TX_INVALID && tx.count==0);
    h.rate_num=3000000; h.rate_epoch=0;
    check("enqueue raw borrowed planes",ENF_FrameV2TxEnqueue(&tx,&h,planes,1024,(void*)1)==ENF_V2_TX_OK && tx.count==1);
    check("ownership stays with tx before ack",releases.acked==0 && tx.slots[0].spans.planes[0].bytes==a);
    h.sequence=1; h.first_sample=5;
    check("reject unreported source gap",ENF_FrameV2TxEnqueue(&tx,&h,planes,1024,(void*)2)==ENF_V2_TX_INVALID && tx.next_sample==4);
    h.first_sample=4; h.count=2; h.flags=ENF_V2_GAP;
    check("enqueue exact gap",ENF_FrameV2TxEnqueue(&tx,&h,NULL,1024,(void*)2)==ENF_V2_TX_OK && tx.next_sample==6);
    h.sequence=2; h.first_sample=6; h.count=2; h.flags=0;
    check("enqueue frame after gap",ENF_FrameV2TxEnqueue(&tx,&h,planes,1024,(void*)3)==ENF_V2_TX_OK);
    sink.blocked=1; check("backpressure does not submit bytes",ENF_FrameV2TxPump(&tx,writer,&sink,10)==ENF_V2_TX_BLOCKED && tx.outstanding==0 && sink.count==0);
    sink.blocked=0;
    while(tx.slots[(tx.head+tx.count-1u)%ENF_V2_TX_SLOTS].submitted<76u)
        if(ENF_FrameV2TxPump(&tx,writer,&sink,5)!=ENF_V2_TX_OK) return 2;
    check("fragmented pump submits whole byte stream",sink.count==228 && tx.outstanding==228 && tx.count==3);
    if(argc==2) { fp=fopen(argv[1],"wb"); if(!fp || fwrite(sink.bytes,1,sink.count,fp)!=sink.count || fclose(fp)!=0) return 2; }
    check("reject excessive ACK without mutation",ENF_FrameV2TxAcknowledge(&tx,229)==ENF_V2_TX_INVALID && tx.outstanding==228 && releases.acked==0);
    check("partial ACK retains first owner",ENF_FrameV2TxAcknowledge(&tx,79)==ENF_V2_TX_OK && releases.acked==0 && tx.count==3);
    check("boundary ACK releases first owner",ENF_FrameV2TxAcknowledge(&tx,1)==ENF_V2_TX_OK && releases.acked==1 && releases.last==(void*)1 && tx.count==2);
    check("cross-frame ACK releases next owner",ENF_FrameV2TxAcknowledge(&tx,75)==ENF_V2_TX_OK && releases.acked==2 && releases.last==(void*)2 && tx.count==1);
    check("last ACK releases last owner",ENF_FrameV2TxAcknowledge(&tx,73)==ENF_V2_TX_OK && releases.acked==3 && releases.last==(void*)3 && tx.count==0 && tx.outstanding==0);
    h.sequence=3; h.first_sample=8; h.count=1; h.rate_num=1;
    check("reject undeclared rate change",ENF_FrameV2TxEnqueue(&tx,&h,planes,1024,(void*)4)==ENF_V2_TX_INVALID);
    h.rate_epoch=1; check("accept rate epoch change",ENF_FrameV2TxEnqueue(&tx,&h,planes,1024,(void*)4)==ENF_V2_TX_OK);
    sink.error=1; check("transport error latches fault",ENF_FrameV2TxPump(&tx,writer,&sink,1)==ENF_V2_TX_FAULT && tx.faulted && releases.cancelled==0);
    check("cannot cancel while stack may retain pointers",ENF_FrameV2TxCancel(&tx,0)==ENF_V2_TX_INVALID && tx.count==1 && releases.cancelled==0);
    check("quiesced cancellation returns ownership and retires session",ENF_FrameV2TxCancel(&tx,1)==ENF_V2_TX_OK && releases.cancelled==1 && tx.count==0 && tx.faulted);
    check("cancelled session cannot silently resume",ENF_FrameV2TxEnqueue(&tx,&h,planes,1024,(void*)5)==ENF_V2_TX_FAULT);
    memset(&releases,0,sizeof(releases)); ENF_FrameV2TxInit(&tx,release,&releases,1,0,0,3,1);
    h.sequence=0;h.first_sample=0;h.count=1;h.rate_num=3000000;h.rate_epoch=0;h.flags=ENF_V2_GAP;
    for(unsigned i=0;i<ENF_V2_TX_SLOTS;i++) {h.sequence=i;h.first_sample=i;if(ENF_FrameV2TxEnqueue(&tx,&h,NULL,72,(void*)(size_t)(i+1))!=ENF_V2_TX_OK)return 2;}
    h.sequence=ENF_V2_TX_SLOTS;h.first_sample=ENF_V2_TX_SLOTS;
    check("bounded full queue does not advance source position",ENF_FrameV2TxEnqueue(&tx,&h,NULL,72,(void*)99)==ENF_V2_TX_FULL && tx.next_sample==ENF_V2_TX_SLOTS);
    check("cancel returns every queued buffer",ENF_FrameV2TxCancel(&tx,1)==ENF_V2_TX_OK && releases.cancelled==ENF_V2_TX_SLOTS);
    printf("RESULT %d passed / %d failed (fake transport; no board)\n",pass,fail);
    return fail ? 1 : 0;
}
