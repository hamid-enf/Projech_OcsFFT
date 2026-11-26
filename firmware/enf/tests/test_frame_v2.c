#include "../enf_frame_v2.h"
#include <stdio.h>
#include <stdlib.h>
#include <string.h>

static int passed, failed;
static void check(const char *name, int v)
{ printf("%s %s\n", v ? "PASS" : "FAIL",name); if(v) passed++; else failed++; }
int main(int argc, char **argv)
{
    ENF_FrameV2Header h = { 0 }; uint8_t b[72]; FILE *out;
    uint8_t p0[8]={0}, p2[8]={0}, p31[8]={0}; const uint8_t *planes[32]={0};
    ENF_FrameV2Spans spans, untouched;
    h.stream_id=0x1020304050607080ull; h.sequence=7; h.first_sample=1234567890123ull;
    h.rate_num=3000000; h.rate_den=1; h.rate_epoch=2; h.count=4;
    h.channel_mask=0x80000005u; h.bytes_per_sample=2;
    memset(b,0xcc,sizeof(b));
    check("encode valid raw header",ENF_FrameV2WriteHeader(b,sizeof(b),&h,1024));
    check("magic and little endian",b[0]=='E' && b[3]=='2' && b[4]==2 && b[7]==72 && b[8]==0x80 && b[15]==0x10);
    check("sparse three-channel payload size",b[64]==24 && b[65]==0 && b[66]==0 && b[67]==0);
    planes[0]=p0; planes[2]=p2; planes[31]=p31;
    check("scatter/gather preserves source pointers and sparse order",
          ENF_FrameV2BuildSpans(&spans,&h,planes,1024) && spans.plane_count==3 &&
          spans.planes[0].bytes==p0 && spans.planes[1].bytes==p2 && spans.planes[2].bytes==p31 &&
          spans.planes[0].length==8 && memcmp(spans.header,b,72)==0);
    memset(&untouched,0xa5,sizeof(untouched)); spans=untouched; planes[2]=NULL;
    check("scatter/gather rejects missing plane without touching output",
          !ENF_FrameV2BuildSpans(&spans,&h,planes,1024) && memcmp(&spans,&untouched,sizeof(spans))==0);
    planes[2]=p2;
    if (argc == 2) {
        out=fopen(argv[1],"wb"); if (!out) return 2;
        if (fwrite(b,1,sizeof(b),out)!=sizeof(b)) return 2;
        for (int i=1;i<=24;i++) if (fputc(i,out)==EOF) return 2;
        if (fclose(out)!=0) return 2;
    }
    memset(b,0xcc,sizeof(b)); h.first_sample=UINT64_MAX-3;
    check("reject index overflow",!ENF_FrameV2WriteHeader(b,sizeof(b),&h,1024) && b[0]==0xcc && b[71]==0xcc);
    h.first_sample=0; h.flags=2; check("reject unknown flag",!ENF_FrameV2WriteHeader(b,sizeof(b),&h,1024));
    h.flags=0; h.bytes_per_sample=4; check("reject encoding",!ENF_FrameV2WriteHeader(b,sizeof(b),&h,1024));
    h.bytes_per_sample=2; h.count=UINT32_MAX; h.channel_mask=UINT32_MAX;
    check("reject unrepresentable payload",!ENF_FrameV2WriteHeader(b,sizeof(b),&h,(size_t)-1));
    h.count=4; h.channel_mask=3; check("reject max-frame overflow",!ENF_FrameV2WriteHeader(b,sizeof(b),&h,87));
    h.flags=ENF_V2_GAP; check("gap fits header only",ENF_FrameV2WriteHeader(b,sizeof(b),&h,72) && b[64]==0);
    check("gap scatter/gather has no planes",ENF_FrameV2BuildSpans(&spans,&h,NULL,72) && spans.plane_count==0 && spans.header[64]==0);
    h.rate_den=0; check("reject zero denominator",!ENF_FrameV2WriteHeader(b,sizeof(b),&h,72));
    check("reject null output",!ENF_FrameV2WriteHeader(NULL,0,&h,72));
    printf("RESULT %d passed / %d failed\n",passed,failed);
    return failed ? 1 : 0;
}
