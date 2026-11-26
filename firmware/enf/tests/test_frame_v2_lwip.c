#include "../enf_frame_v2_lwip.h"
#include "lwip/pbuf.h"
#include <string.h>
#include <stdio.h>
static int passed,failed;
static void check(const char *name,int ok){printf("%s %s\n",ok?"PASS":"FAIL",name);if(ok)passed++;else failed++;}
void tcp_arg(struct tcp_pcb*p,void*a){p->arg=a;}
void tcp_recv(struct tcp_pcb*p,tcp_recv_fn f){p->recv=f;}
void tcp_sent(struct tcp_pcb*p,tcp_sent_fn f){p->sent=f;}
void tcp_err(struct tcp_pcb*p,tcp_err_fn f){p->err=f;}
void tcp_poll(struct tcp_pcb*p,tcp_poll_fn f,uint8_t interval){(void)interval;p->poll=f;}
u16_t tcp_sndbuf(struct tcp_pcb*p){return p->sndbuf;}
err_t tcp_write(struct tcp_pcb*p,const void*d,u16_t n,uint8_t flags){
 if(flags)p->bad_flags++;
 if((unsigned)n>sizeof(p->wire)-p->wire_len)return ERR_MEM;
 p->last_pointer=d;memcpy(p->wire+p->wire_len,d,n);p->wire_len+=n;p->writes++;return ERR_OK;
}
err_t tcp_output(struct tcp_pcb*p){(void)p;return ERR_OK;}
void tcp_recved(struct tcp_pcb*p,u16_t n){p->recved+=n;}
void tcp_abort(struct tcp_pcb*p){p->aborted++;}
u16_t pbuf_copy_partial(const struct pbuf*p,void*out,u16_t len,u16_t offset)
{
 uint8_t *d=(uint8_t*)out;u16_t copied=0;
 while(p && len){u16_t n;if(offset>=p->len){offset=(u16_t)(offset-p->len);p=p->next;continue;}
 n=(u16_t)(p->len-offset);if(n>len)n=len;memcpy(d+copied,(uint8_t*)p->payload+offset,n);copied=(u16_t)(copied+n);len=(u16_t)(len-n);offset=0;p=p->next;}
 return copied;
}
uint8_t pbuf_free(struct pbuf*p){(void)p;return 1;}
typedef struct {unsigned accepted,released,cancelled,closed;int safe;const uint8_t *last_header;} App;
static int accept(void*ctx,const ENF_FrameV2Request*r,uint64_t*stream,uint64_t*seq,uint64_t*first,uint64_t*epoch)
{App*a=(App*)ctx;if(r->channel_mask!=3 || r->bytes_per_sample!=1 || r->rate_num!=3000000)return 0;a->accepted++;*stream=1;*seq=*first=*epoch=0;return 1;}
static int safe(void*ctx,void*owner,const uint8_t *header){App*a=(App*)ctx;(void)owner;a->last_header=header;return a->safe;}
static void release(void*ctx,void*owner,uint8_t reason){App*a=(App*)ctx;(void)owner;if(reason==ENF_V2_TX_DONE_ACKED)a->released++;else a->cancelled++;}
static void closed(void*ctx,int reason){App*a=(App*)ctx;(void)reason;a->closed++;}
static const uint8_t req[40]={'E','N','2','N',2,1,40,1,3,0,0,0,0,4,0,0,0xc0,0xc6,0x2d,0,0,0,0,0,1,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0};
static err_t receive(struct tcp_pcb*p,const uint8_t*data,u16_t n){struct pbuf b={NULL,(void*)data,n,n};return p->recv(p->arg,p,&b,ERR_OK);}
int main(int argc,char **argv)
{
 ENF_FrameV2Lwip a;struct tcp_pcb pcb={0};App app={0};ENF_FrameV2LwipHooks hooks={accept,safe,release,closed};
 ENF_FrameV2Header h={0};uint8_t data0[4]={1,2,3,4},data1[4]={5,6,7,8};const uint8_t*planes[32]={0};
 planes[0]=data0;planes[1]=data1;pcb.sndbuf=65535;
 h.stream_id=1;h.count=4;h.channel_mask=3;h.bytes_per_sample=1;h.rate_num=3000000;h.rate_den=1;
 check("attach established pcb",ENF_FrameV2LwipAttach(&a,&pcb,&hooks,&app) && pcb.recv && pcb.sent && pcb.poll && pcb.err);
 check("fragmented request waits for owner capability validation",receive(&pcb,req,13)==ERR_OK && app.accepted==0 && pcb.recved==13 &&
    receive(&pcb,req+13,27)==ERR_OK && app.accepted==1 && a.session.state==ENF_V2_SESSION_STREAM && pcb.wire_len==72);
 check("enqueue and send zero-copy frame",ENF_FrameV2LwipEnqueue(&a,&h,planes,(void*)1)==ENF_V2_TX_OK &&
    ENF_FrameV2LwipPoll(&a,16)==ENF_V2_TX_OK && pcb.wire_len==152 && pcb.bad_flags==0 && pcb.last_pointer==data1);
 if(argc==2) {FILE *fp=fopen(argv[1],"wb");if(!fp || fwrite(pcb.wire,1,pcb.wire_len,fp)!=pcb.wire_len || fclose(fp)!=0)return 2;}
 check("acknowledgement does not imply DMA completion",pcb.sent(pcb.arg,&pcb,152)==ERR_OK && app.released==0 && a.count==1 && a.session.tx.count==0
    && app.last_header==a.session.tx.slots[0].spans.header);
 for(unsigned i=1;i<ENF_V2_TX_SLOTS;i++){h.sequence=i;h.first_sample=i*4u;if(ENF_FrameV2LwipEnqueue(&a,&h,planes,(void*)(size_t)(i+1))!=ENF_V2_TX_OK)return 2;}
 h.sequence=ENF_V2_TX_SLOTS;h.first_sample=ENF_V2_TX_SLOTS*4u;
 check("unreleased DMA owners and header slots impose bounded backpressure",ENF_FrameV2LwipEnqueue(&a,&h,planes,(void*)9)==ENF_V2_TX_FULL && a.session.tx.next_sequence==ENF_V2_TX_SLOTS &&
    memcmp(a.session.tx.slots[0].spans.header,pcb.wire+72,72)==0);
 check("ACKed owners remain retained until proof",ENF_FrameV2LwipPoll(&a,100)==ENF_V2_TX_OK && pcb.sent(pcb.arg,&pcb,7*80)==ERR_OK && a.count==8 && app.released==0);
 app.safe=1;check("board-proven DMA completion releases ACKed owners",ENF_FrameV2LwipPoll(&a,1)==ENF_V2_TX_OK && a.count==0 && app.released==8);
 check("reuse capacity only after proof",ENF_FrameV2LwipEnqueue(&a,&h,planes,(void*)9)==ENF_V2_TX_OK && ENF_FrameV2LwipPoll(&a,100)==ENF_V2_TX_OK);
 ENF_FrameV2LwipAbort(&a,ERR_ABRT);
 check("abort does not release borrowed data",pcb.aborted==1 && a.dead && app.closed==1 && app.cancelled==0);
 check("finalize refuses without transport plus DMA quiescence",!ENF_FrameV2LwipFinalize(&a,0) && app.cancelled==0);
 check("quiesced finalize releases cancelled owners exactly once",ENF_FrameV2LwipFinalize(&a,1) && app.cancelled==1 && !ENF_FrameV2LwipFinalize(&a,1));
 memset(&pcb,0,sizeof(pcb));memset(&app,0,sizeof(app));pcb.sndbuf=65535;ENF_FrameV2LwipAttach(&a,&pcb,&hooks,&app);
 {uint8_t bad[40];memcpy(bad,req,40);bad[39]=1;check("invalid request aborts and never starts source",receive(&pcb,bad,40)==ERR_ABRT && a.dead && app.accepted==0 && app.closed==1);}
 check("dead rejected connection still requires quiescence",!ENF_FrameV2LwipFinalize(&a,0) && ENF_FrameV2LwipFinalize(&a,1));
 memset(&pcb,0,sizeof(pcb));memset(&app,0,sizeof(app));pcb.sndbuf=0;ENF_FrameV2LwipAttach(&a,&pcb,&hooks,&app);
 check("zero send space is backpressure, not data loss",receive(&pcb,req,40)==ERR_OK && a.session.state==ENF_V2_SESSION_RESPONSE && pcb.wire_len==0 && !a.dead);
 pcb.sndbuf=65535;check("poll retries a blocked response",pcb.poll(pcb.arg,&pcb)==ERR_OK && a.session.state==ENF_V2_SESSION_STREAM && pcb.wire_len==72);
 check("excess ACK aborts without releasing memory",pcb.sent(pcb.arg,&pcb,73)==ERR_ABRT && a.dead && app.closed==1 && app.released==0);
 ENF_FrameV2LwipFinalize(&a,1);
 memset(&pcb,0,sizeof(pcb));memset(&app,0,sizeof(app));pcb.sndbuf=65535;ENF_FrameV2LwipAttach(&a,&pcb,&hooks,&app);
 {struct pbuf b={NULL,(void*)(req+10),30,30};struct pbuf first={&b,(void*)req,10,40};
  check("chained pbuf request is copied and validated",pcb.recv(pcb.arg,&pcb,&first,ERR_OK)==ERR_OK && app.accepted==1 && pcb.recved==40);}
 h.sequence=0;h.first_sample=0;ENF_FrameV2LwipEnqueue(&a,&h,planes,(void*)1);ENF_FrameV2LwipPoll(&a,16);
 {tcp_err_fn cb=pcb.err;void *ctx=pcb.arg;cb(ctx,ERR_ABRT);}
 check("lwIP asynchronous error retains owner until quiescence",a.dead && app.closed==1 && app.cancelled==0 && !ENF_FrameV2LwipFinalize(&a,0));
 check("global quiescence recovers owner after asynchronous error",ENF_FrameV2LwipFinalize(&a,1) && app.cancelled==1);
 printf("RESULT %d passed / %d failed (fake lwIP, no board or DMA)\n",passed,failed);return failed?1:0;
}
