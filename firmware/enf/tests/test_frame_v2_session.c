#include "../enf_frame_v2_session.h"
#include <stdio.h>
#include <string.h>

static int pass,fail;
static void check(const char *name,int ok){printf("%s %s\n",ok?"PASS":"FAIL",name);if(ok)pass++;else fail++;}
typedef struct {uint8_t bytes[1024];size_t count;uint32_t max;int blocked,error;} Sink;
typedef struct {unsigned acked,cancelled;} Releases;
static int write_bytes(void *ctx,const uint8_t *p,uint32_t n,uint32_t *accepted)
{
    Sink *s=(Sink*)ctx;uint32_t take=n<s->max?n:s->max;
    if(s->error)return -1;
    if(s->blocked){*accepted=0;return 0;}
    if(s->count+take>sizeof(s->bytes))return -1;
    memcpy(s->bytes+s->count,p,take);s->count+=take;*accepted=take;return 0;
}
static void release(void *ctx,void *owner,uint8_t why)
{Releases *r=(Releases*)ctx;(void)owner;if(why==ENF_V2_TX_DONE_ACKED)r->acked++;else r->cancelled++;}
int main(int argc,char **argv)
{
    static const uint8_t req[40]={'E','N','2','N',2,1,40,1,3,0,0,0,0,4,0,0,0xc0,0xc6,0x2d,0,0,0,0,0,1,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0};
    ENF_FrameV2Session s;Releases r={0};Sink sink={0};ENF_FrameV2Header h={0};
    uint8_t a[4]={1,2,3,4},b[4]={5,6,7,8};const uint8_t *planes[32]={0};FILE *file;
    planes[0]=a;planes[1]=b;sink.max=9;
    h.stream_id=1;h.count=4;h.channel_mask=3;h.bytes_per_sample=1;h.rate_num=3000000;h.rate_den=1;
    ENF_FrameV2SessionInit(&s,release,&r);
    check("fragmented request requires complete validated handshake",ENF_FrameV2SessionReceive(&s,req,17)==17 && s.state==ENF_V2_SESSION_REQUEST &&
        ENF_FrameV2SessionReceive(&s,req+17,23)==23 && s.state==ENF_V2_SESSION_ACCEPT && s.request.max_frame_bytes==1024);
    check("frames cannot be enqueued before explicit owner acceptance",ENF_FrameV2SessionEnqueue(&s,&h,planes,(void*)1)==ENF_V2_TX_INVALID);
    check("accept requires real nonzero stream identity",ENF_FrameV2SessionAccept(&s,0,0,0,0)==ENF_V2_TX_INVALID && s.state==ENF_V2_SESSION_ACCEPT);
    check("owner accepts negotiated session",ENF_FrameV2SessionAccept(&s,1,0,0,0)==ENF_V2_TX_OK && s.state==ENF_V2_SESSION_RESPONSE);
    sink.blocked=1;check("response respects backpressure",ENF_FrameV2SessionPump(&s,write_bytes,&sink,3)==ENF_V2_TX_BLOCKED && s.response_submitted==0);
    sink.blocked=0;check("partial response and partial ack",ENF_FrameV2SessionPump(&s,write_bytes,&sink,1)==ENF_V2_TX_OK && s.response_submitted==9 && ENF_FrameV2SessionAcknowledge(&s,4)==ENF_V2_TX_OK);
    check("cannot send frame before response is queued",ENF_FrameV2SessionEnqueue(&s,&h,planes,(void*)1)==ENF_V2_TX_INVALID);
    check("reject ack beyond queued response",ENF_FrameV2SessionAcknowledge(&s,6)==ENF_V2_TX_INVALID && s.response_acked==4);
    check("queue full response in bounded fragments",ENF_FrameV2SessionPump(&s,write_bytes,&sink,20)==ENF_V2_TX_OK && s.state==ENF_V2_SESSION_STREAM && sink.count==72);
    h.count=500;
    check("oversized frame rejected against negotiated limit",ENF_FrameV2SessionEnqueue(&s,&h,planes,(void*)1)==ENF_V2_TX_INVALID && s.tx.count==0);
    h.count=4;
    check("queue raw frame within negotiated limit",ENF_FrameV2SessionEnqueue(&s,&h,planes,(void*)1)==ENF_V2_TX_OK && r.acked==0);
    check("send complete frame after response",ENF_FrameV2SessionPump(&s,write_bytes,&sink,100)==ENF_V2_TX_OK && sink.count==152);
    if(argc==2){file=fopen(argv[1],"wb");if(!file || fwrite(sink.bytes,1,sink.count,file)!=sink.count || fclose(file)!=0)return 2;}
    check("reject excess ack atomically",ENF_FrameV2SessionAcknowledge(&s,149)==ENF_V2_TX_INVALID && s.response_acked==4 && r.acked==0);
    check("ack crossing response boundary retains frame",ENF_FrameV2SessionAcknowledge(&s,147)==ENF_V2_TX_OK && s.response_acked==72 && r.acked==0);
    check("final data ack releases owner",ENF_FrameV2SessionAcknowledge(&s,1)==ENF_V2_TX_OK && r.acked==1);
    h.sequence=1;h.first_sample=4;
    check("queue for cancellation",ENF_FrameV2SessionEnqueue(&s,&h,planes,(void*)2)==ENF_V2_TX_OK);
    check("cannot cancel before transport and DMA quiesce",ENF_FrameV2SessionCancel(&s,0)==ENF_V2_TX_INVALID && r.cancelled==0);
    check("quiesced cancel releases buffer",ENF_FrameV2SessionCancel(&s,1)==ENF_V2_TX_OK && r.cancelled==1 && s.state==ENF_V2_SESSION_CLOSED);
    ENF_FrameV2SessionInit(&s,release,&r);check("trailing handshake input faults closed",ENF_FrameV2SessionReceive(&s,req,41)==-1 && s.state==ENF_V2_SESSION_FAULT);
    ENF_FrameV2SessionInit(&s,release,&r);{uint8_t bad[40];memcpy(bad,req,40);bad[39]=1;check("invalid request faults closed",ENF_FrameV2SessionReceive(&s,bad,40)==-1 && s.state==ENF_V2_SESSION_FAULT);}
    ENF_FrameV2SessionInit(&s,release,&r);ENF_FrameV2SessionReceive(&s,req,40);ENF_FrameV2SessionAccept(&s,1,0,0,0);
    sink.error=1;check("transport failure faults closed",ENF_FrameV2SessionPump(&s,write_bytes,&sink,1)==ENF_V2_TX_FAULT && s.state==ENF_V2_SESSION_FAULT);
    printf("RESULT %d passed / %d failed (fake transport; no board)\n",pass,fail);return fail?1:0;
}
