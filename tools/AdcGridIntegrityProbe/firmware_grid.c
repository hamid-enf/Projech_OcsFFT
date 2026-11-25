/* Actual portable ENF sender -> fixture. Mock engine/network; not a board. */
#include "enf_internal.h"
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#define MAX_PACKETS 32u
#define SAMPLES 640u
static ENF_Device device;
static uint8_t packets[MAX_PACKETS][ENF_MTU_PAYLOAD];
static uint16_t lengths[MAX_PACKETS];
static unsigned used;
const ENF_PwmBoardEntry ENF_PWM_BOARD[ENF_PWM_OUTPUT_COUNT] = {{0,0,0,0}};
static uint64_t now_us(void *ctx) { (void)ctx; return 1000000u; }
static uint32_t status(void *ctx,uint32_t pos,uint32_t *lost) { (void)ctx;(void)pos;*lost=0;return 0; }
static int16_t sample(uint8_t ch,uint32_t n,uint8_t bits)
{
    if(bits==8u)return (int16_t)((int)((n*7u+(uint32_t)ch*13u)%256u)-128);
    return (int16_t)((int)((n*71u+(uint32_t)ch*211u)%65536u)-32768);
}
static int send_packet(void *ctx,const uint8_t *data,uint16_t len)
{
    (void)ctx;
    if(used>=MAX_PACKETS || len>ENF_MTU_PAYLOAD)return -1;
    memcpy(packets[used],data,len);lengths[used++]=len;return 0;
}
static const ENF_Port port={.stream_send=send_packet,.now_us=now_us,.engine_status=status,.engine_sample=sample};
static int put32(FILE *f,uint32_t n)
{ uint8_t b[4]={(uint8_t)n,(uint8_t)(n>>8),(uint8_t)(n>>16),(uint8_t)(n>>24)};return fwrite(b,1,4,f)==4u; }
int main(int argc,char **argv)
{
    FILE *f;unsigned bits,mode,mask,i,cases=0;
    if(argc!=2 || (f=fopen(argv[1],"wb"))==NULL)return 2;
    for(bits=8;bits<=16;bits+=8)
    for(mode=0;mode<=5;mode++)
    for(mask=3;mask<=7;mask+=2) {
        ENF_Init(&device,&port,"grid-probe");used=0;
        device.sid=1;device.cfg.resolution=(uint8_t)bits;device.cfg.channels=(uint8_t)mask;
        device.cfg.transfer=(uint8_t)mode;device.cfg.k=(uint16_t)(mode==0?1:4);
        device.cfg.rate=1000000u;device.t0_us=1000000u;device.packed_raw=0;
        ENF_StreamDataBatch(&device,0,SAMPLES,1);
        if(used==0 || device.sent!=SAMPLES || device.dropped!=0 || device.pack_pos!=SAMPLES) {fclose(f);return 1;}
        if(fputc((int)bits,f)==EOF || fputc((int)mode,f)==EOF || fputc((int)mask,f)==EOF
            || !put32(f,SAMPLES) || !put32(f,used)) {fclose(f);return 2;}
        for(i=0;i<used;i++)if(!put32(f,lengths[i]) || fwrite(packets[i],1,lengths[i],f)!=lengths[i]) {fclose(f);return 2;}
        cases++;
    }
    if(fclose(f)!=0)return 2;
    printf("PORTABLE FIRMWARE LEGACY GRID: %u sessions emitted (mock engine/TX)\n",cases);
    return 0;
}
