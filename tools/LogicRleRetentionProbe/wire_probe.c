/* Real STM32 queue + actual ENF_LogicStreamPoll/ENF_EmitLogicStream, with
 * synthetic time and send callback. Tests wire order, not a network/board. */
#define RLE_WIRE_INTEGRATION
#define main queue_probe_main
#include "port_rle_probe.c"
#undef main

static uint8_t datagrams[8][ENF_MTU_PAYLOAD];
static uint16_t lengths[8];
static unsigned packets, attempts;
static int fail_send;
static uint64_t fake_now(void *ctx) { (void)ctx; return 100000u; }
static int fake_send(void *ctx, const uint8_t *buf, uint16_t len)
{
    (void)ctx; attempts++;
    if (fail_send) { fail_send = 0; return -1; }
    if (packets >= 8u || len > ENF_MTU_PAYLOAD) abort();
    memcpy(datagrams[packets], buf, len); lengths[packets++] = len;
    return 0;
}
static uint16_t read16(const uint8_t *p) { return (uint16_t)(p[0] | ((uint16_t)p[1] << 8)); }
static uint32_t read32(const uint8_t *p)
{ return (uint32_t)p[0] | ((uint32_t)p[1] << 8) | ((uint32_t)p[2] << 16) | ((uint32_t)p[3] << 24); }
static int header(unsigned i, uint16_t seq, uint32_t lost, uint32_t firstidx, uint32_t count, uint16_t pairs)
{
    const uint8_t *p = datagrams[i];
    return lengths[i] == (uint16_t)(39u + 4u * pairs) && memcmp(p, "ENFS", 4u) == 0
        && p[12] == ENF_CH_EVENT && read16(p+13) == (uint16_t)(24u + 4u * pairs)
        && p[15] == ENF_EV_LOGIC_STREAM
        && read16(p+16) == seq && read32(p+18) == lost
        && p[24] == ENF_LOGIC_FLAG_RLE && read32(p+25) == firstidx
        && read32(p+29) == count && read16(p+37) == pairs;
}
int main(void)
{
    ENF_Port port; ENF_Device dev;
    uint16_t pre[] = { 0u,0u,1u,1u }, post[] = {1u,1u,1u};
    memset(&port,0,sizeof(port)); memset(&dev,0,sizeof(dev));
    port.now_us = fake_now; port.stream_send = fake_send;
    port.logic_stream_peek_rle = port_logic_stream_peek_rle;
    port.logic_stream_commit_rle = port_logic_stream_commit_rle;
    dev.port=&port; dev.logic_armed=1u; dev.logic_push_mode=1u; dev.logic.rate_hz=1000000u;
    clear_q(0u); la_rle_push_words(pre,4u); overrun(); la_rle_push_words(post,3u);
    fail_send=1; ENF_LogicStreamPoll(&dev,1u);
    check("wire TX failure retains queue, sequence and index", attempts == 1u && packets == 0u
          && dev.logic_written == 0u && dev.logic_push_seq == 0u && dev.ctl_dseq == 0u);
    ENF_LogicStreamPoll(&dev,1u);
    check("wire retry emits prefix and suffix in distinct packets", packets == 2u && attempts == 3u);
    if (packets == 2u) {
        check("first event has retained prefix, no premature gap and first index zero",
              header(0u,0u,0u,0u,4u,2u) && read16(datagrams[0]+39)==0u
              && read16(datagrams[0]+41)==0u && read16(datagrams[0]+43)==2u && read16(datagrams[0]+45)==1u);
        check("second event places raw-loss estimate before the suffix",
              header(1u,1u,200u,204u,3u,1u) && read16(datagrams[1]+39)==0u && read16(datagrams[1]+41)==1u);
    } else { check("first event has retained prefix, no premature gap and first index zero",0);
             check("second event places raw-loss estimate before the suffix",0); }
    check("wire counters advance only after successful sends", dev.logic_written==207u && dev.logic_push_seq==2u
          && dev.logic_block_seq==2u && dev.ctl_dseq==2u);
    ENF_LogicStreamPoll(&dev,1u);
    check("empty queue never retransmits acknowledged gap or samples", packets==2u);
    printf("LOGIC RLE WIRE: %u passed / %u failed (synthetic send, not board)\n",checks-failures,failures);
    return failures ? 1 : 0;
}
