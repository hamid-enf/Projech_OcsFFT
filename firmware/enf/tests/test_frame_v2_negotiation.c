#include "../enf_frame_v2_negotiation.h"
#include <stdio.h>
#include <string.h>
static int passed,failed;
static void check(const char *s,int b) {printf("%s %s\n",b?"PASS":"FAIL",s);if(b)passed++;else failed++;}
int main(int argc,char **argv)
{
    static const uint8_t request[40]={ 'E','N','2','N',2,1,40,1,3,0,0,0,0,4,0,0,0xc0,0xc6,0x2d,0,0,0,0,0,1 };
    uint8_t input[40],response[72],prev[72]; ENF_FrameV2Request r={0}; FILE *f;
    memcpy(input,request,sizeof(input));
    check("parse known request",ENF_FrameV2ReadRequest(input,sizeof(input),&r) && r.channel_mask==3 && r.max_frame_bytes==1024 && r.rate_num==3000000 && r.rate_den==1);
    check("encode response",ENF_FrameV2WriteResponse(response,sizeof(response),&r,1,0,0,0));
    if(argc>1) { f=fopen(argv[1],"wb"); if(f==NULL || fwrite(response,1,sizeof(response),f)!=sizeof(response) || fclose(f)!=0) return 2; }
    memcpy(prev,response,sizeof(prev));
    check("failure leaves output unchanged",!ENF_FrameV2WriteResponse(response,sizeof(response),&r,0,0,0,0) && memcmp(prev,response,sizeof(prev))==0);
    input[32]=1; check("reject request reserved bits",!ENF_FrameV2ReadRequest(input,sizeof(input),&r)); input[32]=0;
    input[5]=2; check("reject response instead of request",!ENF_FrameV2ReadRequest(input,sizeof(input),&r));input[5]=1;
    input[12]=72;input[13]=0;check("reject too-small frame",!ENF_FrameV2ReadRequest(input,sizeof(input),&r));
    printf("RESULT %d passed / %d failed\n",passed,failed); return failed?1:0;
}
