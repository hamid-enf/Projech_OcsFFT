/* Actual portable control + actual STM32 port + fake HAL/TX in one process.
 * This is NOT a real ADC, timer, cache, DMA, physical UDP or board. */
#include "../../firmware/enf/enf_stm32_port.c"
#include <stdio.h>

static ENF_Device dev;
static ENF_Port adapted;
static uint8_t packet[8][ENF_MTU_PAYLOAD];
static uint16_t length[8];
static unsigned nout, checks, failures, injected_adc_call, adc_calls;

int ENF_FftEngineTick(ENF_Device *d) { (void)d; return 0; }
HAL_StatusTypeDef __real_HAL_ADC_Stop_DMA(ADC_HandleTypeDef *adc);
HAL_StatusTypeDef __wrap_HAL_ADC_Stop_DMA(ADC_HandleTypeDef *adc)
{
    HAL_StatusTypeDef st = __real_HAL_ADC_Stop_DMA(adc);
    adc_calls++;
    return adc_calls == injected_adc_call ? HAL_BUSY : st;
}
static int capture(void *ctx, const uint8_t *p, uint16_t n)
{
    (void)ctx;
    if (nout >= 8u || n > ENF_MTU_PAYLOAD) return -1;
    memcpy(packet[nout], p, n); length[nout++] = n; return 0;
}
static uint64_t now(void *ctx) { (void)ctx; return 0u; }
static uint16_t r16(const uint8_t *p) { return (uint16_t)(p[0] | ((uint16_t)p[1] << 8)); }
static uint32_t r32(const uint8_t *p) { return (uint32_t)r16(p) | ((uint32_t)r16(p+2u) << 16); }
static void check(const char *name, int ok)
{ checks++; if (!ok) { failures++; fprintf(stderr, "FAIL %s\n", name); } }
static uint16_t sample_code(unsigned ch, unsigned n)
{ return (uint16_t)((ch * 137u + n * 29u) & 0xFFFu); }
static void setup(uint8_t staged, uint8_t shared)
{
    unsigned ch, n;
    memset(enf_eng, 0, sizeof(enf_eng)); memset(stub_adc_ring, 0, sizeof(stub_adc_ring));
    memset(adc_stage, 0, sizeof(adc_stage)); memset(packet, 0, sizeof(packet));
    adc_stage_on = staged; adc_shared_tim6 = shared;
    TIM6->CR1 = TIM_CR1_CEN; TIM8->CR1 = shared ? 0u : TIM_CR1_CEN;
    TIM3->CR1 = shared ? 0u : TIM_CR1_CEN;
    for (ch = 0; ch < 3u; ch++) {
        enf_eng[ch].running = 1u; enf_eng[ch].w = 100u; enf_eng[ch].prev_pos = 100u;
        enf_eng[ch].hdma.Instance = enf_hw[ch].stream;
        enf_eng[ch].hdma.Instance->NDTR = ENF_ADC_RING - 123u;
        enf_eng[ch].hadc.Instance = enf_hw[ch].adc;
        enf_eng[ch].hadc.DMA_Handle = &enf_eng[ch].hdma;
        enf_eng[ch].htim.Instance = enf_hw[ch].tim;
        for (n = 100u; n < 123u; n++) stub_adc_ring[ch][n] = sample_code(ch, n);
    }
    adapted = *ENF_STM32_Port(); adapted.stream_send = capture; adapted.now_us = now;
    ENF_Init(&dev, &adapted, "combined-fake");
    dev.cfg.channels = 7u; dev.cfg.resolution = 12u; dev.cfg.rate = 1000000u;
    dev.cfg.k = 1u; dev.cfg.transfer = ENF_TM_RAW;
    dev.sid = 9u; dev.streaming = 1u; dev.has_config = 1u;
    dev.produced = dev.pack_pos = dev.sent = 100u;
    nout = injected_adc_call = adc_calls = 0u;
}
static int exact_data(void)
{
    unsigned ch, n, off = 20u;
    if (nout < 3u || packet[0][5] != 9u || length[0] != 20u + 3u * (3u + 46u)) return 0;
    for (ch = 0; ch < 3u; ch++) {
        if (packet[0][off] != ch || r16(packet[0] + off + 1u) != 46u) return 0;
        for (n = 100u; n < 123u; n++) {
            int16_t expected = (int16_t)((sample_code(ch, n) << 4u) ^ 0x8000u);
            if ((int16_t)r16(packet[0] + off + 3u + 2u * (n - 100u)) != expected) return 0;
        }
        off += 49u;
    }
    return 1;
}
static void success(uint8_t staged, uint8_t shared, uint8_t maxperf)
{
    uint8_t en = 1u;
    uint8_t cmd = maxperf ? ENF_CMD_LOGIC_MAXPERF : ENF_CMD_STOP;
    setup(staged, shared);
    ENF_CtlDispatch(&dev, cmd, 33u, maxperf ? &en : NULL, maxperf ? 1u : 0u);
#ifdef ENF_HAS_ENGINE_FREEZE64
    check("STM32 vtable exposes the optional freeze contract", adapted.engine_freeze64 != NULL);
#else
    check("STM32 vtable exposes the optional freeze contract", 0);
#endif
    check("actual port and portable STOP preserve three-channel observed samples", exact_data()
          && dev.produced == 123u && dev.sent == 123u && dev.pack_pos == 123u && dev.dropped == 0u);
    check("combined path submits response then EOS after observed data", nout == 3u
          && packet[1][12] == ENF_CH_CTL_RESPONSE && packet[1][15] == (uint8_t)(cmd | 0x80u)
          && packet[1][17] == ENF_ST_OK && packet[2][5] == 9u && packet[2][12] == ENF_CH_END_OF_SESSION
          && !dev.eos_pending);
    check("combined port stops all three DMA engines", adc_calls == 3u
          && !enf_eng[0].running && !enf_eng[1].running && !enf_eng[2].running);
    if (!maxperf) check("combined STOP response has frozen totals", nout == 3u
          && r32(packet[1]+18u) == 123u && r32(packet[1]+22u) == 123u && r32(packet[1]+26u) == 0u);
    else check("combined MAXPERF is enabled after ADC stop", dev.logic.maxperf == 1u);
}
static void failure(void)
{
    setup(1u, 0u); injected_adc_call = 2u;
    ENF_CtlDispatch(&dev, ENF_CMD_STOP, 34u, NULL, 0u);
    check("actual port failure produces BUSY and no sample or EOS", nout == 1u && adc_calls == 3u
          && packet[0][12] == ENF_CH_CTL_RESPONSE && packet[0][17] == ENF_ST_BUSY
#ifdef ENF_HAS_ENGINE_FREEZE64
          && dev.engine_freeze_fault
#endif
          && !dev.streaming && dev.produced == 100u && dev.sent == 100u);
}
int main(void)
{
    uint8_t staged, shared;
    for (staged = 0; staged <= 1u; staged++) for (shared = 0; shared <= 1u; shared++) {
        success(staged, shared, 0u); success(staged, shared, 1u);
    }
    failure();
    printf("STOP PORT+CONTROL: %u passed / %u failed; fake HAL and TX only\n", checks-failures, failures);
    return failures ? 1 : 0;
}
