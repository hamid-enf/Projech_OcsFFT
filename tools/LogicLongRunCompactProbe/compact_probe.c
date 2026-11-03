/* Actual firmware RLE compactor/framer, synthetic inputs and independent expansion. */
#include "enf.h"
#include <stdio.h>
#include <stdint.h>
#include <stdlib.h>
#include <string.h>

static unsigned passed, failed;
static void check(int ok, const char *name) { printf("[%s] %s\n",ok?"PASS":"FAIL",name); if(ok)passed++;else failed++; }
static uint32_t rng_state=0x13579bdfu;
static uint32_t rand32(void) { rng_state ^= rng_state << 13; rng_state ^= rng_state >> 17; rng_state ^= rng_state << 5; return rng_state; }
static uint16_t sample(uint32_t i) {
    uint16_t value = (i < 65535u) ? 1u : (i < 65536u) ? 2u :
        (i < 131073u) ? 3u : (i < 199999u) ? 4u : 5u;
    return (uint16_t)(value | ((i & 1u) ? 0x1000u : 0u)); /* disabled lane toggles */
}
static int write32(FILE *f, uint32_t n) {
    uint8_t b[4] = { (uint8_t)n, (uint8_t)(n>>8), (uint8_t)(n>>16), (uint8_t)(n>>24) };
    return fwrite(b,1,4,f)==4u;
}
int main(int argc, char **argv) {
    enum { N = 200000 }; uint16_t *words=(uint16_t*)malloc(N*sizeof(*words));
    uint16_t ix[4], val[4]; uint32_t n, covered, flag; FILE *wire;
    int canonical=1, accurate=1, nonzero=1; uint32_t start=0u, blocks=0u, i;
    if (argc!=2 || !words) return 2;
    for(i=0;i<N;i++) words[i]=sample(i);
    n=ENF_LogicCompactMasked(words,N,0x00ffu,ix,val,3u,&covered,&flag);
    check(n==2u && covered==65536u && ix[0]==0u && ix[1]==65535u && val[1]==2u && flag==1u,
        "transition at 65536 cuts after the last representable offset");
    {
        uint16_t *quiet=(uint16_t*)malloc(140000u*sizeof(*quiet));
        if(!quiet) return 2;
        for(i=0;i<140000u;i++) quiet[i]=(uint16_t)(7u | ((i&1u)?0x1000u:0u));
        n=ENF_LogicCompactMasked(quiet,140000u,0x00ffu,ix,val,3u,&covered,&flag);
        check(n==1u && covered==140000u && ix[0]==0u && val[0]==7u,
            "long quiet masked span remains representable without a fabricated transition");
        free(quiet);
    }
    {
        uint16_t *late=(uint16_t*)calloc(131100u,sizeof(*late));
        if(!late) return 2;
        for(i=131073u;i<131100u;i++) late[i]=1u;
        n=ENF_LogicCompactMasked(late,131100u,0xffffu,ix,val,4u,&covered,&flag);
        check(n==1u && covered==131073u && ix[0]==0u,
            "transition at 131073 is not wrapped to a plausible offset 1");
        free(late);
    }
    {
        uint16_t *late=(uint16_t*)calloc(70000u,sizeof(*late));
        if(!late) return 2;
        late[65536]=1u;
        flag=123u;
        n=ENF_LogicCompactMasked(late,70000u,0xffffu,ix,val,4u,NULL,&flag);
        check(n==0u && flag==0u, "unreportable prefix cut fails instead of returning a misleading pair count");
        covered=999u;
        n=ENF_LogicCompactMasked(NULL,70000u,0xffffu,ix,val,4u,&covered,&flag);
        check(n==0u && covered==0u, "null input covers zero samples");
        free(late);
    }
    wire=fopen(argv[1],"wb"); if(!wire)return 2;
    while(start<N && blocks<16u) {
        uint8_t block[64]; uint16_t len; uint32_t p=0u;
        covered=0u;flag=0u;
        n=ENF_LogicCompactMasked(words+start,N-start,0x00ffu,ix,val,3u,&covered,&flag);
        if(!n || !covered || covered>N-start) {nonzero=0;break;}
        for(i=0;i<n;i++) if((i==0u && ix[i]!=0u) || (i>0u && ix[i]<=ix[i-1u]) || ix[i]>=covered) canonical=0;
        for(i=0;i<covered;i++) {
            while(p+1u<n && ix[p+1u]<=i) p++;
            if(val[p]!=(uint16_t)(words[start+i]&0xffu)) { accurate=0; break; }
        }
        len=ENF_LogicBlock((uint16_t)blocks,ENF_LOGIC_FLAG_RLE,start,covered,1000000u,ix,val,(uint16_t)n,block,sizeof(block));
        if(!len || !write32(wire,len) || fwrite(block,1,len,wire)!=len) {fclose(wire);free(words);return 2;}
        start+=covered;blocks++;
    }
    if(fclose(wire)!=0) return 2;
    check(nonzero && start==N && blocks>=2u, "continuation covers all 200000 samples without a zero-progress block");
    check(canonical, "each firmware block has strictly ordered representable offsets");
    check(accurate, "firmware blocks independently expand to every masked sample");
    {
        uint16_t fast[5]={0u,1u,2u,3u,4u};
        n=ENF_LogicCompactMasked(fast,5u,0xffffu,ix,val,2u,&covered,&flag);
        check(n==2u && covered==2u && ix[1]==1u, "pair-cap cut reports exact prefix length");
        n=ENF_LogicCompactMasked(fast,5u,0xffffu,ix,val,2u,NULL,&flag);
        check(n==0u && flag==0u, "pair-cap cut without a coverage output fails explicitly");
    }
    {
        int random_ok=1; uint32_t trial;
        for(trial=0u;trial<160u && random_ok;trial++) {
            uint32_t length=65536u + rand32() % (N-65535u);
            uint32_t next=1u + rand32()%90000u, pos=0u, loops=0u, cap=1u + rand32()%4u;
            uint16_t active=(uint16_t)(rand32()&15u);
            for(i=0u;i<length;i++) {
                if(i==next) { active=(uint16_t)(active^1u); next+=1u+rand32()%90000u; }
                words[i]=(uint16_t)(active|((i&1u)?0x1000u:0u));
            }
            while(pos<length && loops++<100u) {
                uint32_t p=0u; n=ENF_LogicCompactMasked(words+pos,length-pos,0x000fu,ix,val,cap,&covered,&flag);
                if(n==0u || n>cap || covered==0u || covered>length-pos || ix[0]!=0u) {random_ok=0;break;}
                for(i=1u;i<n;i++) if(ix[i]<=ix[i-1u] || ix[i]>=covered) random_ok=0;
                for(i=0u;i<covered && random_ok;i++) {
                    while(p+1u<n && ix[p+1u]<=i) p++;
                    if(val[p]!=(uint16_t)(words[pos+i]&15u)) random_ok=0;
                }
                pos+=covered;
            }
            if(pos!=length)random_ok=0;
        }
        check(random_ok && trial==160u, "160 seeded long-run streams match an independent sample oracle");
    }
    free(words);
    printf("FIRMWARE LONG-RUN COMPACT: %u passed / %u failed (synthetic host C, no hardware)\n",passed,failed);
    return failed?1:0;
}
